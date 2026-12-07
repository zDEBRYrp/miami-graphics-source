using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.HotSwap;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Shell.Services;

public static class UpdateRpfMutex
{
	public sealed record WaitedLock(IDisposable? Lock, TimeSpan Waited, string? BusyHolder);

	private sealed class Releaser : IDisposable
	{
		private readonly string _holder;

		private readonly IDisposable? _gameLock;

		private int _disposed;

		public Releaser(string holder, IDisposable? gameLock)
		{
			_holder = holder;
			_gameLock = gameLock;
		}

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _disposed, 1) != 0)
			{
				return;
			}
			if (!_holder.StartsWith("hotswap-", StringComparison.Ordinal))
			{
				try
				{
					Sealing?.Invoke();
				}
				catch (Exception)
				{
				}
			}
			if (!_holder.StartsWith("probe:", StringComparison.Ordinal))
			{
				try
				{
					WriterDone?.Invoke(_holder);
				}
				catch (Exception)
				{
				}
			}
			if (_gameLock != null)
			{
				GameOwnership.MarkMine();
				try
				{
					_gameLock.Dispose();
				}
				catch
				{
				}
			}
			lock (_holderLock)
			{
				if (_currentHolder == _holder)
				{
					_currentHolder = null;
				}
			}
			try
			{
				_mutex.Release();
			}
			catch (Exception)
			{
			}
			if (_holder.StartsWith("probe:", StringComparison.Ordinal))
			{
				return;
			}
			try
			{
				BackgroundSeal.OnWriterReleased(_holder);
			}
			catch (Exception)
			{
			}
			try
			{
				WriterReleased?.Invoke(_holder);
			}
			catch (Exception)
			{
			}
		}
	}

	private static readonly SemaphoreSlim _mutex = new SemaphoreSlim(1, 1);

	private static readonly TimeSpan AcquireTimeout = TimeSpan.FromMinutes(10.0);

	private static string? _currentHolder;

	private static readonly object _holderLock = new object();

	public static Action<string>? Contended;

	public static Action? GameRunning;

	private static DateTime _lastGameRunningNotice = DateTime.MinValue;

	private static readonly TimeSpan GameRunningNoticeGap = TimeSpan.FromMinutes(1.0);

	public static Action? Sealing;

	public static Action<string>? WriterReleased;

	public static Action<string>? WriterDone;

	public const string ProbePrefix = "probe:";

	public static Func<Task>? RecoverInterrupted;

	public static Func<Task>? BeforeWrite;

	public static string? CurrentHolder
	{
		get
		{
			lock (_holderLock)
			{
				return _currentHolder;
			}
		}
	}

	public static bool NoWriterInside
	{
		get
		{
			lock (_holderLock)
			{
				return _mutex.CurrentCount > 0 || (_currentHolder?.StartsWith("probe:", StringComparison.Ordinal) ?? false);
			}
		}
	}

	private static async Task EnterAsWriterAsync(string holderName)
	{
		if (holderName.StartsWith("probe:", StringComparison.Ordinal))
		{
			return;
		}
		try
		{
			BackgroundSeal.OnWriterEntering();
		}
		catch (Exception)
		{
		}
		Func<Task> beforeWrite = BeforeWrite;
		if (beforeWrite != null)
		{
			try
			{
				await beforeWrite();
			}
			catch (Exception)
			{
			}
		}
		Func<Task> recoverInterrupted = RecoverInterrupted;
		if (recoverInterrupted == null)
		{
			return;
		}
		try
		{
			await recoverInterrupted();
		}
		catch (Exception)
		{
		}
	}

	public static async Task<IDisposable> AcquireAsync(string holderName, CancellationToken ct = default(CancellationToken), bool silent = false)
	{
		Stopwatch.StartNew();
		if (!silent && _mutex.CurrentCount == 0)
		{
			try
			{
				Contended?.Invoke(holderName);
			}
			catch
			{
			}
		}
		if (!silent && GameRunning != null && DateTime.UtcNow - _lastGameRunningNotice > GameRunningNoticeGap)
		{
			try
			{
				if (GameProcessWatcher.FindRpfHolderProcess().HasValue)
				{
					_lastGameRunningNotice = DateTime.UtcNow;
					GameRunning();
				}
			}
			catch
			{
			}
		}
		if (!(await _mutex.WaitAsync(AcquireTimeout, ct)))
		{
			string currentHolder;
			lock (_holderLock)
			{
				currentHolder = _currentHolder;
			}
			throw new TimeoutException($"UpdateRpfMutex acquire timeout ({AcquireTimeout.TotalMinutes:F0} min). Current holder: {currentHolder ?? "<unknown>"}. Requested by: {holderName}.");
		}
		lock (_holderLock)
		{
			_currentHolder = holderName;
		}
		IDisposable gameLock;
		try
		{
			gameLock = await AcquireGameLockAsync(holderName, AcquireTimeout, ct);
		}
		catch
		{
			ReleaseSemaphore(holderName);
			throw;
		}
		Releaser releaser = new Releaser(holderName, gameLock);
		await EnterAsWriterAsync(holderName);
		return releaser;
	}

	public static async Task<IDisposable?> TryAcquireAsync(string holderName, TimeSpan wait, CancellationToken ct = default(CancellationToken))
	{
		Stopwatch.StartNew();
		bool flag;
		try
		{
			flag = await _mutex.WaitAsync(wait, ct);
		}
		catch (OperationCanceledException)
		{
			return null;
		}
		if (!flag)
		{
			lock (_holderLock)
			{
				_ = _currentHolder;
			}
			return null;
		}
		lock (_holderLock)
		{
			_currentHolder = holderName;
		}
		IDisposable gameLock;
		try
		{
			gameLock = await AcquireGameLockAsync(holderName, wait, ct);
		}
		catch
		{
			ReleaseSemaphore(holderName);
			return null;
		}
		Releaser releaser = new Releaser(holderName, gameLock);
		await EnterAsWriterAsync(holderName);
		return releaser;
	}

	public static async Task<WaitedLock> TryAcquireWaitingAsync(string holderName, TimeSpan maxWait, Action? onWaiting = null, CancellationToken ct = default(CancellationToken))
	{
		Stopwatch sw = Stopwatch.StartNew();
		IDisposable disposable = await TryAcquireAsync(holderName, TimeSpan.Zero, ct);
		if (disposable != null)
		{
			return new WaitedLock(disposable, TimeSpan.Zero, null);
		}
		try
		{
			onWaiting?.Invoke();
		}
		catch
		{
		}
		disposable = await TryAcquireAsync(holderName, maxWait, ct);
		return new WaitedLock(disposable, sw.Elapsed, (disposable == null) ? CurrentHolder : null);
	}

	private static async Task<IDisposable?> AcquireGameLockAsync(string holderName, TimeSpan wait, CancellationToken ct)
	{
		if (holderName.StartsWith("probe:", StringComparison.Ordinal))
		{
			return null;
		}
		if (!GameOwnership.WriteLockBusy())
		{
			return await GameOwnership.AcquireWriteAsync(wait, ct);
		}
		try
		{
			Contended?.Invoke(holderName);
		}
		catch
		{
		}
		return await GameOwnership.AcquireWriteAsync(wait, ct);
	}

	private static void ReleaseSemaphore(string holderName)
	{
		lock (_holderLock)
		{
			if (_currentHolder == holderName)
			{
				_currentHolder = null;
			}
		}
		try
		{
			_mutex.Release();
		}
		catch (Exception)
		{
		}
	}
}
