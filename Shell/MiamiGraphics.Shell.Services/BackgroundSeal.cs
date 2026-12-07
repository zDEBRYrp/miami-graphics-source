using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Services;

public static class BackgroundSeal
{
	private static readonly object _lock = new object();

	private static IDisposable? _deferral;

	private static string? _path;

	private static (long Size, long Mtime) _stamp;

	private static long _gen;

	private static CancellationTokenSource? _cts;

	private static readonly ManualResetEventSlim _handleClosed = new ManualResetEventSlim(initialState: true);

	public static bool Enabled { get; set; } = !string.Equals(Environment.GetEnvironmentVariable("MG_BG_SEAL"), "0", StringComparison.Ordinal);

	public static bool Active
	{
		get
		{
			lock (_lock)
			{
				return _deferral != null;
			}
		}
	}

	private static (long Size, long Mtime)? StampOf(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			return fileInfo.Exists ? new (long, long)?((fileInfo.Length, fileInfo.LastWriteTimeUtc.Ticks)) : (((long, long)?)null);
		}
		catch
		{
			return null;
		}
	}

	private static bool SamePath(string a, string? b)
	{
		if (b != null)
		{
			return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static string SealOrDefer(string path, string marker)
	{
		if (!Enabled)
		{
			return FileShaCache.ComputeSha256Cached(path);
		}
		lock (_lock)
		{
			bool flag = _deferral != null && SamePath(path, _path) && FileShaCache.IsDeferred(path);
			if (!flag)
			{
				if (_deferral != null && !SamePath(path, _path))
				{
					return FileShaCache.ComputeSha256Cached(path);
				}
				if (FileShaCache.IsDeferred(path))
				{
					return FileShaCache.ComputeSha256Cached(path);
				}
				string text = FileShaCache.TryGetCached(path);
				if (text != null)
				{
					return text;
				}
			}
			(long, long)? tuple = StampOf(path);
			if (!tuple.HasValue)
			{
				return FileShaCache.ComputeSha256Cached(path);
			}
			if (flag)
			{
				(long, long) value = tuple.Value;
				(long, long) stamp = _stamp;
				if (value.Item1 == stamp.Item1 && value.Item2 == stamp.Item2)
				{
					return marker;
				}
			}
			if (!flag)
			{
				_deferral?.Dispose();
				_deferral = FileShaCache.Defer(path, marker);
				_path = path;
			}
			_stamp = tuple.Value;
			Restart();
			return marker;
		}
	}

	public static bool OnSealUnderLock(string path, string marker)
	{
		if (!Enabled)
		{
			return false;
		}
		lock (_lock)
		{
			if (_deferral != null && SamePath(path, _path))
			{
				if (FileShaCache.IsDeferred(path))
				{
					(long, long)? tuple = StampOf(path);
					if (tuple.HasValue)
					{
						(long, long) valueOrDefault = tuple.GetValueOrDefault();
						(long, long) tuple2 = valueOrDefault;
						(long, long) stamp = _stamp;
						if (tuple2.Item1 != stamp.Item1 || tuple2.Item2 != stamp.Item2)
						{
							_stamp = valueOrDefault;
							Restart();
						}
					}
					return true;
				}
				AbandonLocked();
			}
			if (_deferral != null)
			{
				return false;
			}
			if (FileShaCache.IsDeferred(path))
			{
				return false;
			}
			if (FileShaCache.TryGetCached(path) != null)
			{
				return false;
			}
			(long, long)? tuple3 = StampOf(path);
			if (!tuple3.HasValue)
			{
				return false;
			}
			_deferral = FileShaCache.Defer(path, marker);
			_path = path;
			_stamp = tuple3.Value;
			Restart();
			return true;
		}
	}

	public static void OnWriterEntering()
	{
		if (!_handleClosed.IsSet)
		{
			_handleClosed.Wait(TimeSpan.FromSeconds(5.0));
		}
	}

	public static void OnWriterReleased(string holder)
	{
		if (!holder.StartsWith("hotswap-", StringComparison.Ordinal))
		{
			return;
		}
		lock (_lock)
		{
			if (_deferral != null)
			{
				AbandonLocked();
			}
		}
	}

	private static void AbandonLocked()
	{
		_gen++;
		try
		{
			_cts?.Cancel();
		}
		catch
		{
		}
		_cts = null;
		try
		{
			_deferral?.Dispose();
		}
		catch
		{
		}
		_deferral = null;
		_path = null;
	}

	private static void Restart()
	{
		_gen++;
		try
		{
			_cts?.Cancel();
		}
		catch
		{
		}
		CancellationTokenSource cts = (_cts = new CancellationTokenSource());
		long gen = _gen;
		Task.Run(() => RunAsync(gen, cts.Token));
	}

	private static async Task RunAsync(long gen, CancellationToken ct)
	{
		_ = 2;
		try
		{
			await Task.Delay(400, ct).ConfigureAwait(continueOnCapturedContext: false);
			for (int attempt = 0; attempt < 200; attempt++)
			{
				string path;
				(long Size, long Mtime) stamp;
				lock (_lock)
				{
					if (gen != _gen || _deferral == null || _path == null)
					{
						return;
					}
					path = _path;
					stamp = _stamp;
				}
				Stopwatch.StartNew();
				string text = HashIfQuiet(path, stamp, ct);
				if (text == null)
				{
					await Task.Delay(300, ct).ConfigureAwait(continueOnCapturedContext: false);
					continue;
				}
				FileShaCache.Seed(path, stamp.Size, stamp.Mtime, text);
				using (await UpdateRpfMutex.AcquireAsync("probe:bg-seal", ct, silent: true).ConfigureAwait(continueOnCapturedContext: false))
				{
					lock (_lock)
					{
						if (gen != _gen || _deferral == null)
						{
							return;
						}
						(long, long)? tuple = StampOf(path);
						if (!tuple.HasValue)
						{
							continue;
						}
						(long, long) valueOrDefault = tuple.GetValueOrDefault();
						(long, long) tuple2 = valueOrDefault;
						(long, long) tuple3 = stamp;
						if (tuple2.Item1 != tuple3.Item1 || tuple2.Item2 != tuple3.Item2)
						{
							continue;
						}
						try
						{
							_deferral.Dispose();
						}
						catch
						{
						}
						_deferral = null;
						_path = null;
						_cts = null;
						return;
					}
				}
			}
			lock (_lock)
			{
				if (gen == _gen)
				{
					AbandonLocked();
				}
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception)
		{
			lock (_lock)
			{
				if (gen == _gen)
				{
					AbandonLocked();
				}
			}
		}
	}

	private static string? HashIfQuiet(string path, (long Size, long Mtime) stamp, CancellationToken ct)
	{
		_handleClosed.Reset();
		try
		{
			if (!UpdateRpfMutex.NoWriterInside)
			{
				return null;
			}
			(long, long)? tuple = StampOf(path);
			if (tuple.HasValue)
			{
				(long, long) valueOrDefault = tuple.GetValueOrDefault();
				(long, long) tuple2 = valueOrDefault;
				(long, long) tuple3 = stamp;
				if (tuple2.Item1 == tuple3.Item1 && tuple2.Item2 == tuple3.Item2)
				{
					using SHA256 sHA = SHA256.Create();
					using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1048576, FileOptions.SequentialScan);
					byte[] array = new byte[1048576];
					int inputCount;
					while ((inputCount = fileStream.Read(array, 0, array.Length)) > 0)
					{
						if (ct.IsCancellationRequested || !UpdateRpfMutex.NoWriterInside)
						{
							return null;
						}
						sHA.TransformBlock(array, 0, inputCount, null, 0);
					}
					sHA.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
					tuple = StampOf(path);
					if (tuple.HasValue)
					{
						(long, long) valueOrDefault2 = tuple.GetValueOrDefault();
						tuple3 = valueOrDefault2;
						tuple2 = stamp;
						if (tuple3.Item1 == tuple2.Item1 && tuple3.Item2 == tuple2.Item2)
						{
							return Convert.ToHexString(sHA.Hash).ToLowerInvariant();
						}
					}
					return null;
				}
			}
			return null;
		}
		catch (IOException)
		{
			return null;
		}
		catch (UnauthorizedAccessException)
		{
			return null;
		}
		finally
		{
			_handleClosed.Set();
		}
	}
}
