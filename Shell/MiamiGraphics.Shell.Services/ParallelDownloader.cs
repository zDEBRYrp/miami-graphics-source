using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;
using Microsoft.Win32.SafeHandles;

namespace MiamiGraphics.Shell.Services;

public static class ParallelDownloader
{
	private sealed class TooManyStreamsException : IOException
	{
		public TooManyStreamsException(int status)
			: base(Loc.T("net.tooManyStreams", ("status", status)))
		{
		}
	}

	public sealed class MirrorBusyException : IOException
	{
		public string Host { get; }

		public int Status { get; }

		public MirrorBusyException(string host, int status)
			: base(Loc.T("net.mirrorBusy", ("host", host), ("status", status)))
		{
			Host = host;
			Status = status;
		}
	}

	private sealed class RangeIgnoredException : Exception
	{
		public RangeIgnoredException()
			: base(Loc.T("net.rangeIgnored"))
		{
		}
	}

	public sealed class FileNotOnMirrorException : HttpRequestException
	{
		public FileNotOnMirrorException(string host)
			: base(Loc.T("net.fileNotOnMirror", ("host", host)), null, HttpStatusCode.NotFound)
		{
		}
	}

	private const long DefaultThresholdBytes = 8388608L;

	private const int DefaultParallelism = 8;

	private const int BufferSize = 524288;

	private const int ReadStallTimeoutSec = 30;

	private const int HeaderStallTimeoutSec = 30;

	private const int SpeedWindowSec = 30;

	private const long DeadWindowBytes = 1843200L;

	private const long SlowWindowBytes = 5242880L;

	private static readonly TimeSpan MinCandidateBudget = TimeSpan.FromMinutes(8.0);

	private static readonly TimeSpan MaxCandidateBudget = TimeSpan.FromMinutes(120.0);

	private const long BudgetFloorBytesPerSec = 65536L;

	public static Action<string, double>? OnSlowDownload;

	private static TimeSpan BudgetFor(long total)
	{
		if (total <= 0)
		{
			return MinCandidateBudget;
		}
		return TimeSpan.FromSeconds(Math.Clamp((double)total / 65536.0, MinCandidateBudget.TotalSeconds, MaxCandidateBudget.TotalSeconds));
	}

	internal static bool IsMissingOnMirror(string url, int code)
	{
		switch (code)
		{
		case 404:
			return true;
		default:
			return false;
		case 403:
			try
			{
				return MirrorSelector.IsRuStorageHost(new Uri(url).Host);
			}
			catch
			{
				return false;
			}
		}
	}

	private static async Task<HttpResponseMessage> SendWithHeaderTimeoutAsync(HttpClient http, HttpRequestMessage req, CancellationToken ct)
	{
		using CancellationTokenSource hdrCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		hdrCts.CancelAfter(TimeSpan.FromSeconds(30.0));
		try
		{
			return await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, hdrCts.Token).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException) when (hdrCts.IsCancellationRequested && !ct.IsCancellationRequested)
		{
			throw new IOException($"no response headers for {30}s from {req.RequestUri?.Host}");
		}
	}

	public static async Task DownloadAsync(string url, string destPath, Action<long, long>? bytesProgress = null, int parallelism = 8, long thresholdBytes = 8388608L, bool resumable = true, CancellationToken ct = default(CancellationToken))
	{
		long total;
		bool acceptsRange;
		try
		{
			using HttpClient headHttp = HttpClientFactory.CreateFragmenting(TimeSpan.FromSeconds(30.0));
			using HttpRequestMessage headReq = new HttpRequestMessage(HttpMethod.Head, url);
			using HttpResponseMessage httpResponseMessage = await headHttp.SendAsync(headReq, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (IsMissingOnMirror(url, (int)httpResponseMessage.StatusCode))
			{
				DownloadLog.Write("chunk", $"{SafeHost(url)}: файла нет ({(int)httpResponseMessage.StatusCode} на HEAD)");
				throw new FileNotOnMirrorException(SafeHost(url));
			}
			ThrowIfBusy(url, (int)httpResponseMessage.StatusCode, "HEAD");
			httpResponseMessage.EnsureSuccessStatusCode();
			total = httpResponseMessage.Content.Headers.ContentLength ?? (-1);
			acceptsRange = httpResponseMessage.Headers.AcceptRanges.Any((string a) => string.Equals(a, "bytes", StringComparison.OrdinalIgnoreCase));
		}
		catch (Exception ex) when ((ex is FileNotOnMirrorException || ex is MirrorBusyException) ? true : false)
		{
			throw;
		}
		catch (Exception ex2)
		{
			_ = ex2;
			DownloadResumeMap.DiscardFor(destPath);
			await SingleStreamDownloadAsync(url, destPath, bytesProgress, ct).ConfigureAwait(continueOnCapturedContext: false);
			return;
		}
		if (total < thresholdBytes || !acceptsRange)
		{
			DownloadResumeMap.DiscardFor(destPath);
			await SingleStreamDownloadAsync(url, destPath, bytesProgress, ct).ConfigureAwait(continueOnCapturedContext: false);
			return;
		}
		if (!resumable)
		{
			DownloadResumeMap.DiscardFor(destPath);
		}
		Directory.CreateDirectory(Path.GetDirectoryName(destPath));
		int streams = Math.Max(1, parallelism);
		while (true)
		{
			try
			{
				await RunParallelAsync(url, destPath, total, streams, bytesProgress, resumable, ct).ConfigureAwait(continueOnCapturedContext: false);
				break;
			}
			catch (TooManyStreamsException ex3) when (streams > 1)
			{
				streams = ((streams < 4) ? 1 : 2);
				DownloadLog.Write("chunk", $"{SafeHost(url)}: {ex3.Message} - перезапуск на {streams} потоках");
			}
			catch (RangeIgnoredException)
			{
				DownloadLog.Write("chunk", SafeHost(url) + ": сервер вернул 200 вместо 206 (Range не поддержан) - качаю одним потоком");
				DownloadResumeMap.DiscardFor(destPath);
				await SingleStreamDownloadAsync(url, destPath, bytesProgress, ct).ConfigureAwait(continueOnCapturedContext: false);
				break;
			}
		}
	}

	private static async Task RunParallelAsync(string url, string destPath, long total, int parallelism, Action<long, long>? bytesProgress, bool resumable, CancellationToken ct)
	{
		Stopwatch sw = Stopwatch.StartNew();
		CancellationTokenSource groupCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		long received;
		try
		{
			TimeSpan budget = BudgetFor(total);
			groupCts.CancelAfter(budget);
			DownloadResumeMap resume = DownloadResumeMap.OpenOrCreate(destPath, total, resumable, out var resumed);
			received = resume.DoneBytes();
			int slowSignalled = 0;
			int deadChannel = 0;
			if (received > 0)
			{
				bytesProgress?.Invoke(received, total);
			}
			using (SafeFileHandle handle = File.OpenHandle(destPath, resumed ? FileMode.Open : FileMode.Create, FileAccess.Write, FileShare.None, FileOptions.Asynchronous, resumed ? 0 : total))
			{
				RandomAccess.SetLength(handle, total);
				int blockCount = resume.BlockCount;
				int num = Math.Max(1, (int)Math.Ceiling((double)blockCount / (double)parallelism));
				int num2 = Math.Max(1, (int)Math.Ceiling((double)blockCount / (double)num));
				Task[] tasks = new Task[num2];
				Task watchdog = Task.Run(async () =>
				{
					string host = SafeHost(url);
					long windowStart = 0L;
					bool grace = true;
					while (!groupCts.IsCancellationRequested)
					{
						try
						{
							await Task.Delay(TimeSpan.FromSeconds(30.0), groupCts.Token).ConfigureAwait(continueOnCapturedContext: false);
						}
						catch (OperationCanceledException)
						{
							break;
						}
						long num6 = Interlocked.Read(in received);
						long num7 = num6 - windowStart;
						windowStart = num6;
						if (num6 >= total)
						{
							break;
						}
						double num8 = (double)num7 / 1024.0 / 30.0;
						if (num7 < 5242880 && Interlocked.Exchange(ref slowSignalled, 1) == 0)
						{
							DownloadLog.Write("chunk", $"{host}: медленно - {num8:F0} КБ/с за окно {30} с, зову диагностику");
							try
							{
								OnSlowDownload?.Invoke(host, num8);
							}
							catch
							{
							}
						}
						if (grace)
						{
							grace = false;
						}
						else if (num7 < 1843200)
						{
							DownloadLog.Write("chunk", $"{host}: канал мёртв - {num7 / 1024} КБ за {30} с, рву кандидата");
							Interlocked.Exchange(ref deadChannel, 1);
							groupCts.Cancel();
							break;
						}
					}
				}, CancellationToken.None);
				for (int num3 = 0; num3 < num2; num3++)
				{
					int num4 = num3 * num;
					int lastBlock = Math.Min(blockCount - 1, num4 + num - 1);
					tasks[num3] = DownloadBlockRangeAsync(handle, url, resume, total, num4, lastBlock, Progress, groupCts, ct);
				}
				try
				{
					await Task.WhenAll(tasks).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (Exception ex) when (!ct.IsCancellationRequested)
				{
					Task[] array = tasks;
					for (int num5 = 0; num5 < array.Length; num5++)
					{
						Exception ex2 = array[num5].Exception?.Flatten().InnerExceptions.FirstOrDefault((Exception e) => (e is FileNotOnMirrorException || e is MirrorBusyException || e is TooManyStreamsException || e is RangeIgnoredException) ? true : false);
						if (ex2 != null)
						{
							throw ex2;
						}
					}
					if (ex is OperationCanceledException && groupCts.IsCancellationRequested)
					{
						bool flag = Volatile.Read(in deadChannel) == 1;
						string text = (flag ? Loc.T("net.channelThrottledWindow", ("kb", 1800L), ("sec", 30), ("got", Interlocked.Read(in received).ToString("N0"))) : Loc.T("net.serverBudgetExceeded", ("minutes", budget.TotalMinutes.ToString("F0")), ("got", Interlocked.Read(in received).ToString("N0")), ("total", total.ToString("N0"))));
						if (!flag)
						{
							DownloadLog.Write("chunk", SafeHost(url) + ": " + text);
						}
						throw new IOException(text);
					}
					throw;
				}
				finally
				{
					groupCts.Cancel();
					try
					{
						await watchdog.ConfigureAwait(continueOnCapturedContext: false);
					}
					catch
					{
					}
					resume.Flush();
				}
			}
			resume.Discard();
			sw.Stop();
			_ = (double)total / 1024.0 / 1024.0 / Math.Max(sw.Elapsed.TotalSeconds, 0.001);
			bytesProgress?.Invoke(total, total);
		}
		finally
		{
			if (groupCts != null)
			{
				((IDisposable)groupCts).Dispose();
			}
		}
		void Progress(long delta)
		{
			long arg = Interlocked.Add(ref received, delta);
			bytesProgress?.Invoke(arg, total);
		}
	}

	private static string SafeHost(string url)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
		{
			return url;
		}
		return result.Host;
	}

	private static void ThrowIfBusy(string url, int code, string phase)
	{
		if (!HostResponsePolicy.IsBusy(code))
		{
			return;
		}
		DownloadLog.Write("chunk", $"{SafeHost(url)}: узел занят ({code} на {phase}) - беру следующее зеркало");
		throw new MirrorBusyException(SafeHost(url), code);
	}

	private static async Task DownloadBlockRangeAsync(SafeFileHandle handle, string url, DownloadResumeMap resume, long total, int firstBlock, int lastBlock, Action<long> deltaProgress, CancellationTokenSource groupCts, CancellationToken userCt)
	{
		int b = firstBlock;
		while (b <= lastBlock)
		{
			if (resume.IsDone(b))
			{
				b++;
				continue;
			}
			int runStart = b;
			for (; b <= lastBlock && !resume.IsDone(b); b++)
			{
			}
			int runEnd = b - 1;
			long start = (long)runStart * 8388608L;
			long endByte = Math.Min(total - 1, (long)(runEnd + 1) * 8388608L - 1);
			await DownloadChunkAsync(handle, url, start, endByte, deltaProgress, (long offset) =>
			{
				MarkBlocksBelow(resume, runStart, runEnd, total, offset);
			}, groupCts, userCt).ConfigureAwait(continueOnCapturedContext: false);
			MarkBlocksBelow(resume, runStart, runEnd, total, endByte + 1);
		}
	}

	private static void MarkBlocksBelow(DownloadResumeMap resume, int runStart, int runEnd, long total, long offset)
	{
		for (int i = runStart; i <= runEnd; i++)
		{
			long num = Math.Min(total, (long)(i + 1) * 8388608L);
			if (offset >= num)
			{
				resume.MarkDone(i);
				continue;
			}
			break;
		}
	}

	private static async Task DownloadChunkAsync(SafeFileHandle handle, string url, long start, long end, Action<long> deltaProgress, Action<long> offsetProgress, CancellationTokenSource groupCts, CancellationToken userCt)
	{
		Exception last = null;
		long currentOffset = start;
		for (int attempt = 0; attempt < 3; attempt++)
		{
			if (currentOffset > end)
			{
				return;
			}
			try
			{
				await DownloadRangeAttemptAsync(handle, url, currentOffset, end, deltaProgress, groupCts.Token, (long off) =>
				{
					currentOffset = off;
					offsetProgress(off);
				}).ConfigureAwait(continueOnCapturedContext: false);
				return;
			}
			catch (OperationCanceledException) when (userCt.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception ex2) when ((ex2 is TooManyStreamsException || ex2 is MirrorBusyException) ? true : false)
			{
				groupCts.Cancel();
				throw;
			}
			catch (RangeIgnoredException)
			{
				groupCts.Cancel();
				throw;
			}
			catch (FileNotOnMirrorException)
			{
				groupCts.Cancel();
				throw;
			}
			catch (Exception ex5) when ((ex5 is IOException || ex5 is HttpRequestException) ? true : false)
			{
				last = ex5;
			}
			catch (InvalidOperationException)
			{
				groupCts.Cancel();
				throw;
			}
			if (attempt < 2)
			{
				await Task.Delay((int)(Math.Pow(3.0, attempt) * 1000.0 * (0.7 + Random.Shared.NextDouble() * 0.6)), groupCts.Token).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		groupCts.Cancel();
		throw last ?? new IOException($"chunk [{start}-{end}] failed after {3} attempts");
	}

	private static async Task DownloadRangeAttemptAsync(SafeFileHandle handle, string url, long start, long end, Action<long> deltaProgress, CancellationToken ct, Action<long> resumeOffsetCallback)
	{
		using HttpClient http = HttpClientFactory.CreateFragmenting(TimeSpan.FromMinutes(30.0));
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
		req.Headers.Range = new RangeHeaderValue(start, end);
		using HttpResponseMessage resp = await SendWithHeaderTimeoutAsync(http, req, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (resp.StatusCode != HttpStatusCode.PartialContent)
		{
			int statusCode = (int)resp.StatusCode;
			ThrowIfBusy(url, statusCode, "Range GET");
			switch (statusCode)
			{
			case 503:
				throw new TooManyStreamsException(statusCode);
			case 200:
				throw new RangeIgnoredException();
			default:
				if (IsMissingOnMirror(url, statusCode))
				{
					DownloadLog.Write("chunk", $"{SafeHost(url)}: файл пропал между HEAD и GET ({statusCode}) - на хосте идёт заливка?");
					throw new FileNotOnMirrorException(SafeHost(url));
				}
				throw new InvalidOperationException($"Expected 206 Partial Content for Range request {start}-{end}, got {statusCode}");
			}
		}
		long? num = resp.Content.Headers.ContentRange?.From;
		if (num.HasValue)
		{
			long valueOrDefault = num.GetValueOrDefault();
			if (valueOrDefault != start)
			{
				throw new InvalidOperationException(Loc.T("net.wrongRangeReturned", ("got", valueOrDefault), ("want", start)));
			}
		}
		await using Stream src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		byte[] buf = new byte[524288];
		long offset = start;
		while (true)
		{
			using CancellationTokenSource readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			readCts.CancelAfter(TimeSpan.FromSeconds(30.0));
			int n;
			try
			{
				n = await src.ReadAsync(buf.AsMemory(), readCts.Token).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException) when (readCts.IsCancellationRequested && !ct.IsCancellationRequested)
			{
				throw new IOException($"read stalled for {30}s at offset {offset}");
			}
			if (n <= 0)
			{
				break;
			}
			await RandomAccess.WriteAsync(handle, buf.AsMemory(0, n), offset, ct).ConfigureAwait(continueOnCapturedContext: false);
			offset += n;
			resumeOffsetCallback(offset);
			deltaProgress(n);
			continue;
		}
		if (offset <= end)
		{
			throw new IOException(Loc.T("net.streamTruncated", ("at", offset), ("total", end + 1)));
		}
	}

	private static async Task SingleStreamDownloadAsync(string url, string destPath, Action<long, long>? bytesProgress, CancellationToken ct)
	{
		using CancellationTokenSource budgetCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		CancellationToken innerCt = budgetCts.Token;
		using HttpClient http = HttpClientFactory.CreateFragmenting(TimeSpan.FromMinutes(30.0));
		using HttpRequestMessage getReq = new HttpRequestMessage(HttpMethod.Get, url);
		using HttpResponseMessage resp = await SendWithHeaderTimeoutAsync(http, getReq, innerCt).ConfigureAwait(continueOnCapturedContext: false);
		if (IsMissingOnMirror(url, (int)resp.StatusCode))
		{
			DownloadLog.Write("chunk", $"{SafeHost(url)}: файла нет ({(int)resp.StatusCode} на single-stream GET)");
			throw new FileNotOnMirrorException(SafeHost(url));
		}
		ThrowIfBusy(url, (int)resp.StatusCode, "single-stream GET");
		resp.EnsureSuccessStatusCode();
		long total = resp.Content.Headers.ContentLength ?? (-1);
		TimeSpan budget = BudgetFor(total);
		budgetCts.CancelAfter(budget);
		await using Stream src = await resp.Content.ReadAsStreamAsync(innerCt).ConfigureAwait(continueOnCapturedContext: false);
		Directory.CreateDirectory(Path.GetDirectoryName(destPath));
		await using FileStream dst = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 524288, useAsync: true);
		byte[] buf = new byte[524288];
		long received = 0L;
		long lastReport = 0L;
		Stopwatch sw = Stopwatch.StartNew();
		long windowStartMs = 0L;
		long windowStartBytes = 0L;
		bool grace = true;
		bool slowSignalled = false;
		while (true)
		{
			using CancellationTokenSource readCts = CancellationTokenSource.CreateLinkedTokenSource(innerCt);
			readCts.CancelAfter(TimeSpan.FromSeconds(30.0));
			int n;
			try
			{
				n = await src.ReadAsync(buf.AsMemory(), readCts.Token).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException) when (readCts.IsCancellationRequested && !ct.IsCancellationRequested)
			{
				if (budgetCts.IsCancellationRequested)
				{
					string text = Loc.T("net.serverBudgetExceeded", ("minutes", budget.TotalMinutes.ToString("F0")), ("got", received.ToString("N0")), ("total", ((total > 0) ? total : received).ToString("N0")));
					DownloadLog.Write("chunk", SafeHost(url) + ": " + text);
					throw new IOException(text);
				}
				throw new IOException($"single-stream read stalled for {30}s at {received} bytes");
			}
			if (n <= 0)
			{
				break;
			}
			await dst.WriteAsync(buf.AsMemory(0, n), innerCt).ConfigureAwait(continueOnCapturedContext: false);
			received += n;
			if (received - lastReport >= 524288)
			{
				bytesProgress?.Invoke(received, total);
				lastReport = received;
			}
			if (sw.ElapsedMilliseconds - windowStartMs < 30000)
			{
				continue;
			}
			long num = received - windowStartBytes;
			windowStartMs = sw.ElapsedMilliseconds;
			windowStartBytes = received;
			if (num < 5242880 && !slowSignalled)
			{
				slowSignalled = true;
				DownloadLog.Write("chunk", $"{SafeHost(url)}: медленно - {(double)num / 1024.0 / 30.0:F0} КБ/с за окно {30} с, зову диагностику");
				try
				{
					OnSlowDownload?.Invoke(SafeHost(url), (double)num / 1024.0 / 30.0);
				}
				catch
				{
				}
			}
			if (!grace && num < 1843200)
			{
				DownloadLog.Write("chunk", $"{SafeHost(url)}: канал мёртв - {num / 1024} КБ за {30} с, рву кандидата");
				throw new IOException(Loc.T("net.channelThrottled", ("kb", num / 1024), ("sec", 30), ("got", received.ToString("N0"))));
			}
			grace = false;
			continue;
		}
		bytesProgress?.Invoke(received, (total > 0) ? total : received);
	}
}
