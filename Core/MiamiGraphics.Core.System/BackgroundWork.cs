using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.System;

public static class BackgroundWork
{
	private sealed class Scope : IDisposable
	{
		private readonly int _was;

		private int _done;

		public Scope(int was)
		{
			_was = was;
		}

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _done, 1) == 0)
			{
				_depth.Value = _was;
			}
		}
	}

	private sealed class ThreadMode : IDisposable
	{
		private readonly int _thread;

		private int _done;

		public ThreadMode(int thread)
		{
			_thread = thread;
		}

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _done, 1) != 0 || Environment.CurrentManagedThreadId != _thread)
			{
				return;
			}
			try
			{
				SetThreadPriority(GetCurrentThread(), 131072);
			}
			catch
			{
			}
		}
	}

	private sealed class Nothing : IDisposable
	{
		public static readonly Nothing Instance = new Nothing();

		public void Dispose()
		{
		}
	}

	public const int Threads = 2;

	public const int MaxStreams = 2;

	private static readonly AsyncLocal<int> _depth = new AsyncLocal<int>();

	private const int ThreadModeBackgroundBegin = 65536;

	private const int ThreadModeBackgroundEnd = 131072;

	public static bool Active => _depth.Value > 0;

	public static IDisposable Begin()
	{
		int value = _depth.Value;
		_depth.Value = value + 1;
		return new Scope(value);
	}

	public static int Degree(int normal)
	{
		if (Active)
		{
			if (normal > 0)
			{
				return Math.Min(normal, 2);
			}
			return 2;
		}
		return normal;
	}

	public static int Streams(int normal)
	{
		if (!Active)
		{
			return normal;
		}
		return Math.Max(1, Math.Min(normal, 2));
	}

	public static void For(int fromInclusive, int toExclusive, Action<int> body)
	{
		if (!Active)
		{
			Parallel.For(fromInclusive, toExclusive, body);
			return;
		}
		Parallel.For(fromInclusive, toExclusive, new ParallelOptions
		{
			MaxDegreeOfParallelism = 2
		}, LowerThread, (int i, ParallelLoopState _, IDisposable low) =>
		{
			body(i);
			return low;
		}, (IDisposable low) =>
		{
			low.Dispose();
		});
	}

	public static IDisposable LowerThread()
	{
		if (!Active || !OperatingSystem.IsWindows())
		{
			return Nothing.Instance;
		}
		try
		{
			IDisposable result;
			if (!SetThreadPriority(GetCurrentThread(), 65536))
			{
				IDisposable instance = Nothing.Instance;
				result = instance;
			}
			else
			{
				IDisposable instance = new ThreadMode(Environment.CurrentManagedThreadId);
				result = instance;
			}
			return result;
		}
		catch
		{
			return Nothing.Instance;
		}
	}

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentThread();

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetThreadPriority(nint thread, int priority);
}
