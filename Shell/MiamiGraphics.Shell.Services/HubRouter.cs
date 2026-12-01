using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Shell.Services;

public static class HubRouter
{
	private sealed record RouteResp(string? Status, string? Node, string? Url, int Position, int Eta, int RetryAfter);

	private sealed record CfgResp(string[]? Hubs, bool RuEnabled, int? RuAutoShareFv);

	private static readonly string[] Fallback = new string[2] { "https://ru.miamigraphicsstorage.uk", "https://hnt.miamigraphicsstorage.uk" };

	private static volatile string[] _hubs = Fallback;

	private static long _cfgAtTicks;

	private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions(JsonSerializerDefaults.Web);

	public const string StorageNode = "rf";

	private const long SpeedReportMinBytes = 8388608L;

	public static IReadOnlyList<string> CurrentHubs => _hubs;

	public static Task RefreshHubsAsync(CancellationToken ct)
	{
		return RefreshConfigAsync(ct);
	}

	private static async Task RefreshConfigAsync(CancellationToken ct)
	{
		if (DateTime.UtcNow.Ticks - Interlocked.Read(in _cfgAtTicks) < TimeSpan.FromMinutes(5.0).Ticks)
		{
			return;
		}
		string[] hubs = _hubs;
		foreach (string text in hubs)
		{
			try
			{
				using HttpClient h = HttpClientFactory.CreateFragmenting(TimeSpan.FromSeconds(5.0));
				CfgResp cfgResp = JsonSerializer.Deserialize<CfgResp>(await h.GetStringAsync(text + "/route/config", ct).ConfigureAwait(continueOnCapturedContext: false), JsonOpts);
				string[] array = cfgResp?.Hubs;
				if (array != null && array.Length > 0)
				{
					_hubs = cfgResp.Hubs;
				}
				int? num = cfgResp?.RuAutoShareFv;
				if (num.HasValue)
				{
					int valueOrDefault = num.GetValueOrDefault();
					DownloadSourceStore.SaveRuShareFv(valueOrDefault);
				}
				Interlocked.Exchange(ref _cfgAtTicks, DateTime.UtcNow.Ticks);
				break;
			}
			catch
			{
			}
		}
	}

	public static async Task<(string? Url, string? Node, HubLease Lease)> ResolveAsync(string key, Action<int, int>? onQueue, CancellationToken ct)
	{
		string k = key.TrimStart('/');
		string cid = Guid.NewGuid().ToString("N");
		string src = (string.Equals(MirrorSelector.RuStorageHost, MirrorSelector.RegRuHost, StringComparison.OrdinalIgnoreCase) ? "rg" : "fv");
		try
		{
			await RefreshConfigAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch
		{
		}
		int loggedPos = int.MinValue;
		DateTime deadline = DateTime.UtcNow.AddMinutes(5.0);
		while (DateTime.UtcNow < deadline)
		{
			ct.ThrowIfCancellationRequested();
			bool anyHub = false;
			bool queued = false;
			int retry = 3;
			string[] hubs = _hubs;
			foreach (string hub in hubs)
			{
				try
				{
					using (HttpClient h = HttpClientFactory.CreateFragmenting(TimeSpan.FromSeconds(8.0)))
					{
						RouteResp routeResp = JsonSerializer.Deserialize<RouteResp>(await h.GetStringAsync($"{hub}/route?key={Uri.EscapeDataString(k)}&cid={cid}&format=json&src={src}", ct).ConfigureAwait(continueOnCapturedContext: false), JsonOpts);
						anyHub = true;
						if (routeResp?.Status == "grant" && !string.IsNullOrEmpty(routeResp.Url))
						{
							DownloadLog.Write("hub", $"грант: узел {(string.IsNullOrEmpty(routeResp.Node) ? HostOf(routeResp.Url) : routeResp.Node)} ({HostOf(routeResp.Url)}) отдаёт {k}");
							return (Url: routeResp.Url, Node: routeResp.Node, Lease: HubLease.Active(hub, cid));
						}
						if (routeResp?.Status == "queue")
						{
							if (routeResp.Position != loggedPos)
							{
								DownloadLog.Write("hub", $"очередь: позиция {routeResp.Position}, ~{routeResp.Eta} с (ключ {k})");
								loggedPos = routeResp.Position;
							}
							onQueue?.Invoke(routeResp.Position, routeResp.Eta);
							retry = Math.Clamp(routeResp.RetryAfter, 1, 10);
							queued = true;
							break;
						}
					}
					continue;
				}
				catch (OperationCanceledException) when (ct.IsCancellationRequested)
				{
					throw;
				}
				catch
				{
					continue;
				}
			}
			if (!anyHub)
			{
				DownloadLog.Write("hub", "хабы не ответили (ключ " + k + ") - иду по прямой цепочке узлов");
				return (Url: null, Node: null, Lease: HubLease.NoOp);
			}
			if (queued)
			{
				await Task.Delay(TimeSpan.FromSeconds(retry), ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			else
			{
				await Task.Delay(TimeSpan.FromSeconds(2.0), ct).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		DownloadLog.Write("hub", "не дождались гранта за 5 мин (ключ " + k + ") - иду по прямой цепочке узлов");
		return (Url: null, Node: null, Lease: HubLease.NoOp);
	}

	public static void ReportStorageSpeed(string host, long bytes, double seconds)
	{
		if (bytes < 8388608 || seconds <= 0.0 || DownloadSourceStore.RuStorage() != "auto")
		{
			return;
		}
		string src;
		if (string.Equals(host, MirrorSelector.FirstVdsHost, StringComparison.OrdinalIgnoreCase))
		{
			src = "fv";
		}
		else
		{
			if (!string.Equals(host, MirrorSelector.RegRuHost, StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			src = "rg";
		}
		string hub = _hubs.FirstOrDefault();
		if (hub == null)
		{
			return;
		}
		long ms = (long)Math.Max(1.0, seconds * 1000.0);
		Task.Run(async () =>
		{
			try
			{
				using HttpClient h = HttpClientFactory.CreateFragmenting(TimeSpan.FromSeconds(5.0));
				await h.GetAsync($"{hub}/route/speed?src={src}&bytes={bytes}&ms={ms}").ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
		});
	}

	private static string HostOf(string url)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
		{
			return url;
		}
		return result.Host;
	}
}
