using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Shell.Services;

public static class NetworkDoctor
{
	public sealed record NodeResult(string Id, string Label, string Host, string Role, bool Ok, int HttpStatus, string? Ip, long DnsMs, long ConnectMs, long TtfbMs, long TotalMs, bool RangeOk, long Bytes, double KbPerSec, int StreamsAccepted, int StreamsRefused, long ColdHeadTtfbMs, long ColdMidTtfbMs, bool ColdOk, string? Error);

	public sealed record HubResult(bool Ok, string? NodeGiven, string? UrlGiven, long Ms, string? Status, string? Error);

	public sealed record Report(string StartedAtUtc, long TotalMs, List<NodeResult> Nodes, HubResult? Hub, Dictionary<string, string> Env, List<string> Problems, string Verdict, string? BestHost, string? ColdProbeUrl);

	private sealed record Node(string Id, string LabelKey, string Host, string Role);

	private sealed record RangeProbe(bool Ok, int Status, long TtfbMs, long TotalMs, long Bytes, bool RangeOk, long TotalBytesKnown, string? Error);

	private const string HotProbePath = "gta_versions/1.0.3751.0/guns.rpf";

	private const long HotProbeBytes = 2097152L;

	private const int RequestTimeoutSec = 25;

	private const int ConcurrencyProbe = 8;

	private const double StorageSlowKbPerSec = 256.0;

	private static readonly Node[] Nodes = new Node[7]
	{
		new Node("r2", "net.nodeR2Direct", "pub-f3641b214c164277964c1e92c826b19b.r2.dev", "r2"),
		new Node("cdn", "net.nodeCdn", "cdn.miamigraphicsstorage.uk", "cf"),
		new Node("rf", "net.nodeRfStorage", MirrorSelector.FirstVdsHost, "ru"),
		new Node("rg", "net.nodeRegRuStorage", MirrorSelector.RegRuHost, "ru"),
		new Node("msk", "net.nodeMsk", "msk.miamigraphicsstorage.uk", "ru"),
		new Node("hnt", "net.nodeHnt", "hnt.miamigraphicsstorage.uk", "eu"),
		new Node("spb1", "net.nodeSpb1", "spb1.miamigraphicsstorage.uk", "ru")
	};

	private static string RegionStorageHostSafe()
	{
		try
		{
			return MirrorSelector.RegionStorageHost;
		}
		catch
		{
			return string.Empty;
		}
	}

	private static string LabelFor(Node n)
	{
		string text = RegionStorageHostSafe();
		string text2 = Loc.T(n.LabelKey);
		if (text.Length <= 0 || !string.Equals(n.Host, text, StringComparison.OrdinalIgnoreCase))
		{
			return text2;
		}
		return Loc.T("net.labelPrimarySource", ("label", text2));
	}

	public static async Task<Report> RunAsync(string? coldProbeUrl = null, CancellationToken ct = default(CancellationToken))
	{
		Stopwatch sw = Stopwatch.StartNew();
		string startedAt = DateTimeOffset.UtcNow.ToString("O");
		string coldPath = ExtractPath(coldProbeUrl);
		Task<NodeResult>[] tasks = Nodes.Select((Node n) => ProbeNodeAsync(n, coldPath, ct)).ToArray();
		Task<HubResult> hubTask = ProbeHubAsync(coldPath, ct);
		List<NodeResult> nodes = (await Task.WhenAll(tasks).ConfigureAwait(continueOnCapturedContext: false)).ToList();
		HubResult hub = await hubTask.ConfigureAwait(continueOnCapturedContext: false);
		Dictionary<string, string> env = CollectEnv();
		var (problems, verdict, bestHost) = Judge(nodes, hub, coldPath != null);
		sw.Stop();
		return new Report(startedAt, sw.ElapsedMilliseconds, nodes, hub, env, problems, verdict, bestHost, coldProbeUrl);
	}

	private static string? ExtractPath(string? url)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
		{
			return null;
		}
		return result.AbsolutePath.TrimStart('/');
	}

	private static async Task<NodeResult> ProbeNodeAsync(Node n, string? coldPath, CancellationToken ct)
	{
		string label = LabelFor(n);
		long dnsMs;
		string ip;
		try
		{
			Stopwatch t = Stopwatch.StartNew();
			IPAddress[] source = await Dns.GetHostAddressesAsync(n.Host, ct).ConfigureAwait(continueOnCapturedContext: false);
			t.Stop();
			dnsMs = t.ElapsedMilliseconds;
			ip = source.FirstOrDefault()?.ToString();
		}
		catch (Exception ex)
		{
			return new NodeResult(n.Id, label, n.Host, n.Role, Ok: false, 0, null, 0L, 0L, 0L, 0L, RangeOk: false, 0L, 0.0, 0, 0, 0L, 0L, ColdOk: false, Loc.T("net.dnsUnresolved", ("reason", Short(ex))));
		}
		long connectMs = 0L;
		try
		{
			Stopwatch t = Stopwatch.StartNew();
			using TcpClient tcp = new TcpClient();
			await tcp.ConnectAsync(n.Host, 443, ct).ConfigureAwait(continueOnCapturedContext: false);
			t.Stop();
			connectMs = t.ElapsedMilliseconds;
		}
		catch (Exception ex2)
		{
			return new NodeResult(n.Id, label, n.Host, n.Role, Ok: false, 0, ip, dnsMs, 0L, 0L, 0L, RangeOk: false, 0L, 0.0, 0, 0, 0L, 0L, ColdOk: false, Loc.T("net.port443Closed", ("reason", Short(ex2))));
		}
		RangeProbe hot = await TimedRangeAsync("https://" + n.Host + "/gta_versions/1.0.3751.0/guns.rpf", 0L, 2097151L, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (!hot.Ok)
		{
			return new NodeResult(n.Id, label, n.Host, n.Role, Ok: false, hot.Status, ip, dnsMs, connectMs, hot.TtfbMs, hot.TotalMs, RangeOk: false, hot.Bytes, 0.0, 0, 0, 0L, 0L, ColdOk: false, hot.Error);
		}
		double kbps = (double)hot.Bytes / 1024.0 / Math.Max((double)hot.TotalMs / 1000.0, 0.001);
		(int, int) tuple = await ProbeConcurrencyAsync(n.Host, ct).ConfigureAwait(continueOnCapturedContext: false);
		int accepted = tuple.Item1;
		int refused = tuple.Item2;
		long coldHead = -1L;
		long coldMid = -1L;
		bool coldOk = false;
		if (coldPath != null)
		{
			RangeProbe head = await TimedRangeAsync("https://" + n.Host + "/" + coldPath, 0L, 262143L, ct).ConfigureAwait(continueOnCapturedContext: false);
			coldHead = (head.Ok ? head.TtfbMs : (-1));
			if (head.Ok && head.TotalBytesKnown > 4194304)
			{
				long num = head.TotalBytesKnown / 2;
				RangeProbe rangeProbe = await TimedRangeAsync("https://" + n.Host + "/" + coldPath, num, num + 262143, ct).ConfigureAwait(continueOnCapturedContext: false);
				coldMid = (rangeProbe.Ok ? rangeProbe.TtfbMs : (-1));
				coldOk = head.Ok && rangeProbe.Ok;
			}
			else
			{
				coldOk = head.Ok;
			}
		}
		return new NodeResult(n.Id, label, n.Host, n.Role, Ok: true, hot.Status, ip, dnsMs, connectMs, hot.TtfbMs, hot.TotalMs, hot.RangeOk, hot.Bytes, kbps, accepted, refused, coldHead, coldMid, coldOk, null);
	}

	private static async Task<(int Accepted, int Refused)> ProbeConcurrencyAsync(string host, CancellationToken ct)
	{
		List<HttpClient> clients = new List<HttpClient>();
		List<HttpResponseMessage> responses = new List<HttpResponseMessage>();
		try
		{
			int[] source = await Task.WhenAll(Enumerable.Range(0, 8).Select(async (int _) =>
			{
				HttpClient httpClient;
				try
				{
					httpClient = HttpClientFactory.CreateFragmenting(TimeSpan.FromSeconds(25.0));
					lock (clients)
					{
						clients.Add(httpClient);
					}
				}
				catch
				{
					return 0;
				}
				try
				{
					using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, "https://" + host + "/gta_versions/1.0.3751.0/guns.rpf");
					req.Headers.Range = new RangeHeaderValue(0L, 4194303L);
					HttpResponseMessage httpResponseMessage = await httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false);
					lock (responses)
					{
						responses.Add(httpResponseMessage);
					}
					return (int)httpResponseMessage.StatusCode;
				}
				catch (OperationCanceledException) when (ct.IsCancellationRequested)
				{
					throw;
				}
				catch
				{
					return 0;
				}
			}).ToArray()).ConfigureAwait(continueOnCapturedContext: false);
			return (Accepted: source.Count((int c) => (c == 200 || c == 206) ? true : false), Refused: source.Count((int c) => (c == 429 || c == 503) ? true : false));
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch
		{
			return (Accepted: 0, Refused: 0);
		}
		finally
		{
			foreach (HttpResponseMessage item in responses)
			{
				try
				{
					item.Dispose();
				}
				catch
				{
				}
			}
			foreach (HttpClient item2 in clients)
			{
				try
				{
					item2.Dispose();
				}
				catch
				{
				}
			}
		}
	}

	private static async Task<RangeProbe> TimedRangeAsync(string url, long from, long to, CancellationToken ct)
	{
		_ = 1;
		try
		{
			using HttpClient http = HttpClientFactory.CreateFragmenting(TimeSpan.FromSeconds(25.0));
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
			req.Headers.Range = new RangeHeaderValue(from, to);
			Stopwatch sw = Stopwatch.StartNew();
			using HttpResponseMessage resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false);
			long ttfb = sw.ElapsedMilliseconds;
			int status = (int)resp.StatusCode;
			int num = status;
			if ((num != 200 && num != 206) || 1 == 0)
			{
				num = status;
				long ttfbMs = ttfb;
				long elapsedMilliseconds = sw.ElapsedMilliseconds;
				int num2 = status;
				bool flag = ((num2 == 429 || num2 == 503) ? true : false);
				return new RangeProbe(Ok: false, num, ttfbMs, elapsedMilliseconds, 0L, RangeOk: false, -1L, flag ? Loc.T("net.nodeRefusedTooManyConnections") : $"HTTP {status}");
			}
			byte[] array = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			sw.Stop();
			long totalBytesKnown = resp.Content.Headers.ContentRange?.Length ?? resp.Content.Headers.ContentLength ?? (-1);
			return new RangeProbe(Ok: true, status, ttfb, Math.Max(sw.ElapsedMilliseconds, 1L), array.LongLength, status == 206, totalBytesKnown, null);
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex2)
		{
			return new RangeProbe(Ok: false, 0, 0L, 0L, 0L, RangeOk: false, -1L, Short(ex2));
		}
	}

	private static async Task<HubResult> ProbeHubAsync(string? coldPath, CancellationToken ct)
	{
		string key = coldPath ?? "gta_versions/1.0.3751.0/guns.rpf";
		try
		{
			await HubRouter.RefreshHubsAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch
		{
		}
		IReadOnlyList<string> hubs = HubRouter.CurrentHubs;
		for (int i = 0; i < hubs.Count; i++)
		{
			string text = hubs[i];
			try
			{
				Stopwatch sw = Stopwatch.StartNew();
				using HttpClient http = HttpClientFactory.CreateFragmenting(TimeSpan.FromSeconds(10.0));
				string json = await http.GetStringAsync(text + "/route?key=" + Uri.EscapeDataString(key) + "&cid=doctor&format=json", ct).ConfigureAwait(continueOnCapturedContext: false);
				sw.Stop();
				using JsonDocument jsonDocument = JsonDocument.Parse(json);
				JsonElement rootElement = jsonDocument.RootElement;
				string status = (rootElement.TryGetProperty("status", out var value) ? value.GetString() : null);
				string nodeGiven = (rootElement.TryGetProperty("node", out var value2) ? value2.GetString() : null);
				string urlGiven = (rootElement.TryGetProperty("url", out var value3) ? value3.GetString() : null);
				return new HubResult(Ok: true, nodeGiven, urlGiven, sw.ElapsedMilliseconds, status, null);
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception ex3)
			{
				if (i == hubs.Count - 1)
				{
					return new HubResult(Ok: false, null, null, 0L, null, Short(ex3));
				}
			}
		}
		return new HubResult(Ok: false, null, null, 0L, null, Loc.T("net.noHubResponded"));
	}

	private static Dictionary<string, string> CollectEnv()
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		try
		{
			dictionary[Loc.T("net.envDbRegion")] = ServerRegionStore.EffectiveRegion().ToString();
		}
		catch
		{
		}
		try
		{
			dictionary[Loc.T("net.envDownloadSource")] = DownloadSourceStore.ToStr(DownloadSourceStore.Effective());
		}
		catch
		{
		}
		try
		{
			string zapretRootPath = ZapretIntegration.DetectZapretRootFromRegistry();
			dictionary["Zapret"] = ((!ZapretIntegration.IsInstalledAt(zapretRootPath)) ? Loc.T("net.zapretNotFound") : ((ZapretIntegration.IsConfiguredForUs(zapretRootPath) ? Loc.T("net.zapretOurDomainSet") : Loc.T("net.zapretOurDomainMissing")) + (ZapretIntegration.IsWinwsRunning() ? Loc.T("net.zapretRunning") : Loc.T("net.zapretNotRunning"))));
		}
		catch
		{
			dictionary["Zapret"] = Loc.T("net.zapretCheckFailed");
		}
		try
		{
			DriveInfo driveInfo = new DriveInfo(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));
			dictionary[Loc.T("net.envFreeDiskSpace")] = Loc.T("misc.sizeGb", ("value", driveInfo.AvailableFreeSpace / 1024 / 1024 / 1024));
		}
		catch
		{
		}
		try
		{
			Uri uri = WebRequest.DefaultWebProxy?.GetProxy(new Uri("https://cdn.miamigraphicsstorage.uk"));
			if (uri != null && !uri.Host.Contains("miamigraphicsstorage", StringComparison.OrdinalIgnoreCase))
			{
				dictionary[Loc.T("net.envSystemProxy")] = uri.Host;
			}
		}
		catch
		{
		}
		return dictionary;
	}

	private static (List<string> Problems, string Verdict, string? Best) Judge(List<NodeResult> nodes, HubResult? hub, bool coldTested)
	{
		List<string> list = new List<string>();
		List<NodeResult> list2 = nodes.Where((NodeResult n) => n.Ok).ToList();
		List<NodeResult> source = nodes.Where((NodeResult n) => n.Role == "cf" || n.Role == "r2").ToList();
		List<NodeResult> source2 = nodes.Where((NodeResult n) => n.Role == "ru").ToList();
		string storageHost = RegionStorageHostSafe();
		NodeResult storage = ((storageHost.Length == 0) ? null : nodes.FirstOrDefault((NodeResult n) => string.Equals(n.Host, storageHost, StringComparison.OrdinalIgnoreCase)));
		foreach (NodeResult item in from n in nodes
			where !n.Ok
			orderby (object)n == storage descending
			select n)
		{
			list.Add(Loc.T("net.problemNoResponse", ("node", item.Label), ("error", item.Error)));
		}
		if ((object)storage != null && storage.Ok && storage.KbPerSec < 256.0)
		{
			list.Insert(0, Loc.T("net.problemStorageSlow", ("node", storage.Label), ("speed", FmtSpeed(storage.KbPerSec))));
		}
		if (list2.Count == 0)
		{
			return (Problems: list, Verdict: Loc.T("net.verdictNoServersRespond"), Best: null);
		}
		int num = Enumerable.Count(source, (NodeResult n) => n.Ok);
		int num2 = Enumerable.Count(source2, (NodeResult n) => n.Ok);
		if (num == 0 && num2 > 0)
		{
			list.Add(Loc.T("net.problemCloudflareBlocked"));
		}
		foreach (NodeResult item2 in list2.Where((NodeResult n) => n.StreamsRefused > 0))
		{
			list.Add(Loc.T("net.problemStreamsRefused", ("node", item2.Label), ("accepted", item2.StreamsAccepted), ("probed", 8), ("usable", Math.Max(1, item2.StreamsAccepted))));
		}
		foreach (NodeResult item3 in list2.Where((NodeResult n) => !n.RangeOk))
		{
			list.Add(Loc.T("net.problemNoRange", ("node", item3.Label)));
		}
		if (coldTested)
		{
			foreach (NodeResult item4 in list2.Where((NodeResult n) => n.ColdHeadTtfbMs >= 0 && n.ColdMidTtfbMs > 0 && n.ColdMidTtfbMs > n.ColdHeadTtfbMs * 5 + 2000))
			{
				list.Add(Loc.T("net.problemColdMidSlow", ("node", item4.Label), ("midMs", item4.ColdMidTtfbMs), ("headMs", item4.ColdHeadTtfbMs)));
			}
			foreach (NodeResult item5 in list2.Where((NodeResult n) => !n.ColdOk))
			{
				list.Add(Loc.T("net.problemModMissingOnNode", ("node", item5.Label)));
			}
		}
		else
		{
			list.Add(Loc.T("net.problemNoModProbeUrl"));
		}
		if (list2.Where((NodeResult n) => n.KbPerSec < 200.0).ToList().Count == list2.Count)
		{
			list.Add(Loc.T("net.problemAllNodesSlow"));
		}
		if ((object)hub != null && !hub.Ok)
		{
			list.Add(Loc.T("net.problemHubDown", ("error", hub.Error)));
		}
		NodeResult nodeResult = (from n in list2
			where n.RangeOk
			orderby n.KbPerSec descending
			select n).FirstOrDefault();
		string text;
		if (list.Count != 0)
		{
			if (num == 0 && num2 > 0)
			{
				text = Loc.T("net.verdictCloudflareThrottled");
			}
			else
			{
				text = ((!(nodeResult != null)) ? Loc.T("net.verdictNoNodeServesProperly") : Loc.T("net.verdictUsableWithProblems", ("node", nodeResult.Label), ("speed", FmtSpeed(nodeResult.KbPerSec))));
			}
		}
		else
		{
			text = Loc.T("net.verdictAllGood", ("node", nodeResult?.Label ?? "-"), ("speed", FmtSpeed(nodeResult?.KbPerSec ?? 0.0)));
		}
		if (storage != null)
		{
			string text2 = text;
			string text3;
			if (storage.Ok)
			{
				text3 = ((storage.KbPerSec < 256.0) ? (" " + Loc.T("net.verdictPrimaryCrawling", ("host", storage.Host), ("speed", FmtSpeed(storage.KbPerSec)))) : (" " + Loc.T("net.verdictPrimaryOk", ("host", storage.Host), ("speed", FmtSpeed(storage.KbPerSec)))));
			}
			else
			{
				text3 = " " + Loc.T("net.verdictPrimaryDown", ("host", storage.Host));
			}
			text = text2 + text3;
		}
		return (Problems: list, Verdict: text, Best: nodeResult?.Host);
	}

	private static string FmtSpeed(double kbps)
	{
		if (!(kbps >= 1024.0))
		{
			return Loc.T("net.speedKbPerSec", ("value", kbps.ToString("F0", CultureInfo.InvariantCulture)));
		}
		return Loc.T("net.speedMbPerSec", ("value", (kbps / 1024.0).ToString("F1", CultureInfo.InvariantCulture)));
	}

	private static string Short(Exception ex)
	{
		string text = ex.Message;
		if (ex.InnerException != null && text.Length < 40)
		{
			text = text + " / " + ex.InnerException.Message;
		}
		if (text.Length <= 160)
		{
			return text;
		}
		return text.Substring(0, 160);
	}
}
