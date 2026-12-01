using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Shell.Services;

public static class BypassTester
{
	public enum Strategy
	{
		Baseline,
		TlsFrag3x,
		TlsFrag8x,
		DohCloudflare,
		DohQuad9,
		DohNextDns
	}

	public sealed record Result(int StrategyId, string StrategyLabel, string TargetUrl, bool Success, long ConnectMs, long FirstByteMs, long TotalMs, long BytesReceived, double Kbps, int HttpStatusCode, string? ErrorMessage);

	private const long ProbeRangeBytes = 262144L;

	private const string CdnUrl = "https://cdn.miamigraphicsstorage.uk/releases/MiamiGraphicsRenderer_1.0.0.zip";

	public static async Task<Result> RunAsync(Strategy strategy, CancellationToken ct = default(CancellationToken))
	{
		var (label, url, handler) = strategy switch
		{
			Strategy.Baseline => (Loc.T("bypass.baseline"), "https://cdn.miamigraphicsstorage.uk/releases/MiamiGraphicsRenderer_1.0.0.zip", (HttpMessageHandler)new SocketsHttpHandler()), 
			Strategy.TlsFrag3x => ("TLS fragmentation 3×", "https://cdn.miamigraphicsstorage.uk/releases/MiamiGraphicsRenderer_1.0.0.zip", new FragmentingHttpHandler(3, 0)), 
			Strategy.TlsFrag8x => ("TLS fragmentation 8×", "https://cdn.miamigraphicsstorage.uk/releases/MiamiGraphicsRenderer_1.0.0.zip", new FragmentingHttpHandler(8, 0)), 
			Strategy.DohCloudflare => ("DoH Cloudflare (1.1.1.1)", "https://cdn.miamigraphicsstorage.uk/releases/MiamiGraphicsRenderer_1.0.0.zip", new DohResolvingHttpHandler(new string[1] { "https://cloudflare-dns.com/dns-query?name={0}&type=A" })), 
			Strategy.DohQuad9 => ("DoH Quad9 (9.9.9.9)", "https://cdn.miamigraphicsstorage.uk/releases/MiamiGraphicsRenderer_1.0.0.zip", new DohResolvingHttpHandler(new string[1] { "https://dns.quad9.net:5053/dns-query?name={0}&type=A" })), 
			Strategy.DohNextDns => ("DoH NextDNS", "https://cdn.miamigraphicsstorage.uk/releases/MiamiGraphicsRenderer_1.0.0.zip", new DohResolvingHttpHandler(new string[1] { "https://anycast.dns.nextdns.io/dns-query?name={0}&type=A" })), 
			_ => throw new ArgumentOutOfRangeException("strategy"), 
		};
		using HttpClient http = new HttpClient(handler, disposeHandler: true)
		{
			Timeout = TimeSpan.FromSeconds(20.0)
		};
		Stopwatch total = Stopwatch.StartNew();
		long connectMs = 0L;
		long firstByteMs = 0L;
		long bytesReceived = 0L;
		int statusCode = 0;
		try
		{
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
			req.Headers.Range = new RangeHeaderValue(0L, 262143L);
			req.Headers.TryAddWithoutValidation("X-Test-Probe", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString());
			Stopwatch connectSw = Stopwatch.StartNew();
			using HttpResponseMessage resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false);
			connectMs = connectSw.ElapsedMilliseconds;
			statusCode = (int)resp.StatusCode;
			HttpStatusCode statusCode2 = resp.StatusCode;
			if ((statusCode2 != HttpStatusCode.OK && statusCode2 != HttpStatusCode.PartialContent) || 1 == 0)
			{
				total.Stop();
				return new Result((int)strategy, label, url, Success: false, connectMs, connectMs, total.ElapsedMilliseconds, 0L, 0.0, statusCode, $"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}");
			}
			firstByteMs = connectMs;
			Stopwatch bodySw = Stopwatch.StartNew();
			Result result;
			await using (Stream stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(continueOnCapturedContext: false))
			{
				byte[] buf = new byte[16384];
				int num;
				while ((num = await stream.ReadAsync(buf, ct).ConfigureAwait(continueOnCapturedContext: false)) > 0)
				{
					bytesReceived += num;
					if (bytesReceived >= 262144)
					{
						break;
					}
				}
				bodySw.Stop();
				total.Stop();
				double num2 = (double)Math.Max(bodySw.ElapsedMilliseconds, 1L) / 1000.0;
				double value = (double)bytesReceived / 1024.0 / num2;
				result = new Result((int)strategy, label, url, Success: true, connectMs, firstByteMs, total.ElapsedMilliseconds, bytesReceived, Math.Round(value, 1), statusCode, null);
			}
			return result;
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			total.Stop();
			return new Result((int)strategy, label, url, Success: false, connectMs, firstByteMs, total.ElapsedMilliseconds, bytesReceived, 0.0, statusCode, Loc.T("error.cancelledCap"));
		}
		catch (TaskCanceledException ex2)
		{
			total.Stop();
			return new Result((int)strategy, label, url, Success: false, connectMs, firstByteMs, total.ElapsedMilliseconds, bytesReceived, 0.0, statusCode, Loc.T("error.timeout20s", ("reason", ex2.Message)));
		}
		catch (Exception ex3)
		{
			total.Stop();
			return new Result((int)strategy, label, url, Success: false, connectMs, firstByteMs, total.ElapsedMilliseconds, bytesReceived, 0.0, statusCode, ex3.GetType().Name + ": " + ex3.Message);
		}
	}
}
