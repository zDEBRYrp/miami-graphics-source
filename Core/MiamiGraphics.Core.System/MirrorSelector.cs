using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.System;

public static class MirrorSelector
{
	private static readonly Uri Cdn = new Uri("https://cdn.miamigraphicsstorage.uk");

	private static readonly Uri Ru = new Uri("https://ru.miamigraphicsstorage.uk");

	private static readonly Uri Apex = new Uri("https://miamigraphicsstorage.uk");

	private static readonly Uri Fallback = Apex;

	private static readonly Uri Rf = new Uri("https://rf.miamigraphicsstorage.uk");

	private static readonly Uri Rg = new Uri("https://miamigraphicsrusweb.s3.regru.cloud");

	internal static bool RegRuEnabled = false;

	private static readonly Uri[] ProbeCandidates = new Uri[5] { Ru, Cdn, Apex, Rf, Rg };

	private static readonly Uri[] ElectionCandidates = new Uri[3] { Ru, Cdn, Apex };

	private const string ProbePath = "gta_versions/1.0.3751.0/guns.rpf";

	private const long ProbeBytes = 786432L;

	private const int ProbeTimeoutMs = 4000;

	private const double ProbeSilent = -1.0;

	private const double ProbeAlive = 0.0;

	private const double StorageMinMbPerSecond = 0.25;

	private const double StorageShareOfBest = 0.6;

	private const double StorageFloorMbPerSecond = 0.03;

	private const double SlowChannelMbPerSecond = 0.5;

	private const double ZapretCfMinMbPerSecond = 0.25;

	private const int ProbeAliveMaxMs = 2000;

	private static readonly TimeSpan StoragePenalty = TimeSpan.FromMinutes(10.0);

	private static readonly HashSet<string> RewritableHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "miamigraphicsstorage.uk", "cdn.miamigraphicsstorage.uk", "ru.miamigraphicsstorage.uk", "rf.miamigraphicsstorage.uk", "miamigraphicsrusweb.s3.regru.cloud", "pub-f3641b214c164277964c1e92c826b19b.r2.dev" };

	public static Func<TimeSpan, HttpClient>? ProbeHttpClientFactory;

	public static Func<bool>? RuStorageProvider;

	public static Func<string>? RuStoragePreference;

	public static string? RuStorageSeed;

	private static volatile int _ruShareFv = 50;

	public const int RuShareMin = 35;

	public const int RuShareMax = 65;

	public static Action<string>? LogSink;

	private static volatile Uri _selected = Cdn;

	private static Task<Uri>? _probe;

	private static Uri? _manual;

	private static volatile bool _zapretForUs;

	private static readonly object _gate = new object();

	private static volatile Dictionary<string, double>? _probeMbps;

	private static readonly ConcurrentDictionary<string, long> _storageDownUntil = new ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase);

	private static long _previewDownUntilTicks;

	public static double? BestProbeMbps
	{
		get
		{
			if ((object)_manual == null)
			{
				Dictionary<string, double> probeMbps = _probeMbps;
				if (probeMbps != null)
				{
					return BestMbps(probeMbps);
				}
			}
			return null;
		}
	}

	public static bool SlowChannel
	{
		get
		{
			double? bestProbeMbps = BestProbeMbps;
			if (bestProbeMbps.HasValue)
			{
				double valueOrDefault = bestProbeMbps.GetValueOrDefault();
				if (valueOrDefault > 0.0)
				{
					return valueOrDefault < 0.5;
				}
			}
			return false;
		}
	}

	public static int RuStorageAutoShareFv
	{
		get
		{
			return _ruShareFv;
		}
		set
		{
			_ruShareFv = ClampRuShare(value);
		}
	}

	public static MirrorChoice? Current => new MirrorChoice("selected", _selected, null, PoorInternetLikely: false);

	public static string FirstVdsHost => Rf.Host;

	public static string RegRuHost => Rg.Host;

	public static IReadOnlyList<string> RuStorageHosts
	{
		get
		{
			string text;
			try
			{
				text = RuStoragePreference?.Invoke() ?? "auto";
			}
			catch
			{
				text = "auto";
			}
			if (RegRuEnabled && !(text == "fv"))
			{
				if (!(text == "rg"))
				{
					string ruStorageSeed = RuStorageSeed;
					if (!string.IsNullOrEmpty(ruStorageSeed))
					{
						uint num = 2166136261u;
						string text2 = ruStorageSeed;
						foreach (char c in text2)
						{
							num ^= c;
							num *= 16777619;
						}
						if (num % 100 < (uint)_ruShareFv)
						{
							return new string[2] { Rf.Host, Rg.Host };
						}
						return new string[2] { Rg.Host, Rf.Host };
					}
					return new string[2] { Rf.Host, Rg.Host };
				}
				return new string[1] { Rg.Host };
			}
			return new string[1] { Rf.Host };
		}
	}

	public static string RuStorageHost
	{
		get
		{
			IReadOnlyList<string> ruStorageHosts = RuStorageHosts;
			foreach (string item in ruStorageHosts)
			{
				if (IsStorageUsable(item))
				{
					return item;
				}
			}
			return ruStorageHosts[0];
		}
	}

	public static bool RegionIsRuStorage => RuStorageProvider?.Invoke() ?? false;

	public static string RegionStorageHost
	{
		get
		{
			if (!RegionIsRuStorage)
			{
				return Cdn.Host;
			}
			return RuStorageHost;
		}
	}

	public static bool RegionStorageUsable => IsStorageUsable(RegionStorageHost);

	public static string PreviewStorageHost => Rf.Host;

	public static bool ProbeFinished => _probeMbps != null;

	public static bool PreviewStorageUsable
	{
		get
		{
			if (DateTime.UtcNow.Ticks < Interlocked.Read(in _previewDownUntilTicks))
			{
				return false;
			}
			if (_manual != null)
			{
				return false;
			}
			Dictionary<string, double> probeMbps = _probeMbps;
			if (probeMbps == null || !probeMbps.TryGetValue(PreviewStorageHost, out var value))
			{
				return false;
			}
			return StorageSpeedOk(value, BestMbps(probeMbps));
		}
	}

	public static Uri FallbackBase => Fallback;

	public static bool StorageSpeedOk(double mbps, double bestMbps)
	{
		if (!(mbps >= 0.25))
		{
			if (mbps >= 0.03 && bestMbps < 5.0 / 12.0)
			{
				return mbps >= bestMbps * 0.6;
			}
			return false;
		}
		return true;
	}

	private static double BestMbps(Dictionary<string, double> m)
	{
		double num = 0.0;
		foreach (double value in m.Values)
		{
			if (value > num)
			{
				num = value;
			}
		}
		return num;
	}

	public static int ClampRuShare(int fv)
	{
		return Math.Clamp(fv, 35, 65);
	}

	private static void Log(string message)
	{
		try
		{
			LogSink?.Invoke(message);
		}
		catch
		{
		}
	}

	public static bool IsRuStorageHost(string? host)
	{
		if (!string.Equals(host, Rf.Host, StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(host, Rg.Host, StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static bool IsStorageUsable(string host)
	{
		if (InStoragePenalty(host))
		{
			return false;
		}
		Uri manual = _manual;
		if (manual != null)
		{
			return string.Equals(host, manual.Host, StringComparison.OrdinalIgnoreCase);
		}
		Dictionary<string, double> probeMbps = _probeMbps;
		if (probeMbps == null)
		{
			return true;
		}
		if (!probeMbps.TryGetValue(host, out var value))
		{
			return true;
		}
		if (value <= -1.0)
		{
			return false;
		}
		if (value == 0.0)
		{
			return true;
		}
		return StorageSpeedOk(value, BestMbps(probeMbps));
	}

	public static void ReportStorageFailure(string? host)
	{
		if (IsRuStorageHost(host))
		{
			_storageDownUntil[host] = (DateTime.UtcNow + StoragePenalty).Ticks;
			Log($"хранилище {host} отвалилось на боевой загрузке - {StoragePenalty.TotalMinutes:F0} мин не ставим первым (отстойник)");
		}
	}

	private static bool InStoragePenalty(string host)
	{
		if (IsRuStorageHost(host) && _storageDownUntil.TryGetValue(host, out var value))
		{
			return DateTime.UtcNow.Ticks < value;
		}
		return false;
	}

	public static void ReportPreviewStorageFailure(string reason)
	{
		long ticks = (DateTime.UtcNow + StoragePenalty).Ticks;
		if (Interlocked.Exchange(ref _previewDownUntilTicks, ticks) <= DateTime.UtcNow.Ticks)
		{
			Log($"хранилище превью {PreviewStorageHost} отказало ({reason}) - {StoragePenalty.TotalMinutes:F0} мин превью идут прежним путём");
		}
	}

	public static void SetManualOverride(string? choice)
	{
		Uri manual;
		switch (choice?.Trim().ToLowerInvariant())
		{
		case "ru":
			manual = Ru;
			break;
		case "cdn":
			manual = Cdn;
			break;
		case "r2":
		case "apex":
		case "direct":
			manual = Apex;
			break;
		case "rf":
			manual = Rf;
			break;
		case "rg":
			manual = Rg;
			break;
		default:
			manual = null;
			break;
		}
		_manual = manual;
		if (_manual != null)
		{
			_selected = _manual;
			lock (_gate)
			{
				_probe = Task.FromResult(_manual);
				return;
			}
		}
		lock (_gate)
		{
			_probe = null;
		}
	}

	public static void SetZapretForUs(bool on)
	{
		if (_zapretForUs == on)
		{
			return;
		}
		_zapretForUs = on;
		if (!(_manual == null))
		{
			return;
		}
		lock (_gate)
		{
			_probe = null;
		}
	}

	public static void Warmup()
	{
		EnsureSelectedAsync();
	}

	public static Task<Uri> EnsureSelectedAsync(CancellationToken ct = default(CancellationToken))
	{
		if (_probe != null)
		{
			return _probe;
		}
		lock (_gate)
		{
			if (_probe == null)
			{
				_probe = ProbeAsync();
			}
		}
		return _probe;
	}

	public static async Task<MirrorChoice> SelectAsync(CancellationToken ct = default(CancellationToken))
	{
		Uri uri;
		try
		{
			uri = await EnsureSelectedAsync(ct).WaitAsync(TimeSpan.FromSeconds(15.0), ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch
		{
			uri = _selected;
		}
		return new MirrorChoice(uri.Host, uri, null, PoorInternetLikely: false);
	}

	public static async Task<string> RewriteUrlAsync(string url, CancellationToken ct = default(CancellationToken))
	{
		if (!ShouldRewrite(url))
		{
			return url;
		}
		Uri mirrorBase;
		try
		{
			mirrorBase = await EnsureSelectedAsync(ct).WaitAsync(TimeSpan.FromSeconds(15.0), ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch
		{
			mirrorBase = _selected;
		}
		return RewriteUrl(url, mirrorBase);
	}

	private static async Task<Uri> ProbeAsync()
	{
		List<Task<(Uri uri, double mbps)>> tasks = new List<Task<(Uri, double)>>();
		Uri[] probeCandidates = ProbeCandidates;
		foreach (Uri c in probeCandidates)
		{
			tasks.Add(ProbeOneAsync(c));
		}
		try
		{
			await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromMilliseconds(12000.0)).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (TimeoutException)
		{
		}
		(Uri, double)[] array = new (Uri, double)[tasks.Count];
		for (int j = 0; j < tasks.Count; j++)
		{
			array[j] = (tasks[j].IsCompletedSuccessfully ? tasks[j].Result : (ProbeCandidates[j], -1.0));
		}
		Dictionary<string, double> dictionary = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
		(Uri, double)[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			(Uri, double) tuple = array2[i];
			dictionary[tuple.Item1.Host] = tuple.Item2;
		}
		_probeMbps = dictionary;
		Uri uri = Elect(array, _zapretForUs);
		array.Count(((Uri uri, double mbps) r) => r.mbps > 0.0 && Array.IndexOf(ElectionCandidates, r.uri) >= 0);
		_selected = uri;
		string regionStorageHost = RegionStorageHost;
		dictionary.TryGetValue(regionStorageHost, out var _);
		Log($"проба зеркал: {string.Join(", ", array.Select(((Uri uri, double mbps) r) => r.uri.Host + " - " + DescribeProbeMbps(r.mbps)))}; выбрано {uri.Host}; хранилище региона {regionStorageHost}: " + (IsStorageUsable(regionStorageHost) ? "пригодно, ставим первым" : "молчит или ползёт - в обход, идём по узлам") + "; превью: " + (PreviewStorageUsable ? ("из " + PreviewStorageHost) : "прежним путём"));
		return uri;
	}

	internal static Uri Elect(IReadOnlyList<(Uri uri, double mbps)> results, bool zapretForUs)
	{
		List<(Uri, double)> list = new List<(Uri, double)>();
		foreach (var result2 in results)
		{
			if (result2.mbps > 0.0 && Array.IndexOf(ElectionCandidates, result2.uri) >= 0)
			{
				list.Add(result2);
			}
		}
		if (list.Count == 0)
		{
			return Cdn;
		}
		list.Sort(((Uri uri, double mbps) a, (Uri uri, double mbps) b) => b.mbps.CompareTo(a.mbps));
		Uri result = list[0].Item1;
		if (zapretForUs)
		{
			(Uri, double) tuple = list.FirstOrDefault(((Uri uri, double mbps) r) => (r.uri == Cdn || r.uri == Apex) && r.mbps >= 0.25);
			if (tuple.Item1 != null)
			{
				(result, _) = tuple;
			}
		}
		return result;
	}

	private static string DescribeProbeMbps(double mbps)
	{
		if (!(mbps <= -1.0))
		{
			if (mbps != 0.0)
			{
				return $"{mbps:F1} МБ/с";
			}
			return "жив, пробного файла нет";
		}
		return "молчит (таймаут/TLS/обрыв)";
	}

	private static async Task<(Uri uri, double mbps)> ProbeOneAsync(Uri c)
	{
		_ = 3;
		try
		{
			TimeSpan timeSpan = TimeSpan.FromMilliseconds(4000.0);
			using HttpClient http = ProbeHttpClientFactory?.Invoke(timeSpan) ?? new HttpClient
			{
				Timeout = timeSpan
			};
			using CancellationTokenSource bodyCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(8000.0));
			string requestUri = $"{c.Scheme}://{c.Host}/{"gta_versions/1.0.3751.0/guns.rpf"}";
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, requestUri);
			req.Headers.Range = new RangeHeaderValue(0L, 786431L);
			Stopwatch sw = Stopwatch.StartNew();
			using HttpResponseMessage resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, bodyCts.Token).ConfigureAwait(continueOnCapturedContext: false);
			if (!resp.IsSuccessStatusCode)
			{
				bool flag = sw.ElapsedMilliseconds > 2000;
				return (uri: c, mbps: flag ? (-1.0) : 0.0);
			}
			long got = 0L;
			try
			{
				await using Stream body = await resp.Content.ReadAsStreamAsync(bodyCts.Token).ConfigureAwait(continueOnCapturedContext: false);
				byte[] buf = new byte[65536];
				int num;
				while ((num = await body.ReadAsync(buf.AsMemory(), bodyCts.Token).ConfigureAwait(continueOnCapturedContext: false)) > 0)
				{
					got += num;
				}
			}
			catch (OperationCanceledException)
			{
			}
			sw.Stop();
			if (got <= 0)
			{
				return (uri: c, mbps: -1.0);
			}
			double item = (double)got / 1024.0 / 1024.0 / Math.Max(sw.Elapsed.TotalSeconds, 0.001);
			return (uri: c, mbps: item);
		}
		catch (Exception)
		{
			return (uri: c, mbps: -1.0);
		}
	}

	public static bool ShouldRewrite(string url)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
		{
			return false;
		}
		return RewritableHosts.Contains(result.Host);
	}

	public static string RewriteUrl(string url, Uri mirrorBase)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
		{
			return url;
		}
		if (!RewritableHosts.Contains(result.Host))
		{
			return url;
		}
		return new UriBuilder(result)
		{
			Scheme = mirrorBase.Scheme,
			Host = mirrorBase.Host,
			Port = (mirrorBase.IsDefaultPort ? (-1) : mirrorBase.Port)
		}.Uri.ToString();
	}
}
