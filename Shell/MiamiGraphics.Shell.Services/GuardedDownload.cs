using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Shell.Services;

public static class GuardedDownload
{
	public static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(15.0);

	private const long SpeedWindowMs = 25000L;

	private const long MinWindowBytes = 1280000L;

	public static async Task CopyAsync(Stream src, Stream dst, Action<long>? onBytes, CancellationToken ct, bool throttleGuard = true, long expectedTotal = -1L)
	{
		byte[] buf = new byte[262144];
		long done = 0L;
		Stopwatch sw = Stopwatch.StartNew();
		long windowStartMs = 0L;
		long windowStartBytes = 0L;
		bool firstWindow = true;
		using CancellationTokenSource stallCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		stallCts.CancelAfter(StallTimeout);
		while (true)
		{
			int n;
			try
			{
				n = await src.ReadAsync(buf.AsMemory(), stallCts.Token);
			}
			catch (OperationCanceledException) when (!ct.IsCancellationRequested)
			{
				throw new IOException(Loc.T("net.streamStalled", ("sec", StallTimeout.TotalSeconds.ToString("F0")), ("got", done.ToString("N0"))));
			}
			if (n <= 0)
			{
				break;
			}
			await dst.WriteAsync(buf.AsMemory(0, n), ct);
			done += n;
			stallCts.CancelAfter(StallTimeout);
			onBytes?.Invoke(done);
			if (throttleGuard && (expectedTotal <= 0 || done < expectedTotal) && sw.ElapsedMilliseconds - windowStartMs >= 25000)
			{
				long num = done - windowStartBytes;
				if (!firstWindow && num < 1280000)
				{
					throw new IOException(Loc.T("net.channelThrottled", ("kb", num / 1024), ("sec", 25L), ("got", done.ToString("N0"))));
				}
				firstWindow = false;
				windowStartMs = sw.ElapsedMilliseconds;
				windowStartBytes = done;
			}
		}
	}
}
