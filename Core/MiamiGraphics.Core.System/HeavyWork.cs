using System;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.System;

public static class HeavyWork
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
				_held.Value = _was;
				if (_was == 0)
				{
					_gate.Release();
				}
			}
		}
	}

	private static readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

	private static readonly AsyncLocal<int> _held = new AsyncLocal<int>();

	public static int Workers => BackgroundWork.Degree(Math.Clamp(Environment.ProcessorCount / 2, 2, 8));

	public static Task<IDisposable> EnterAsync()
	{
		int value = _held.Value;
		_held.Value = value + 1;
		Scope scope = new Scope(value);
		if (value > 0)
		{
			return Task.FromResult((IDisposable)scope);
		}
		return WaitGate(scope);
	}

	private static async Task<IDisposable> WaitGate(Scope scope)
	{
		await _gate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		return scope;
	}

	public static IDisposable Enter()
	{
		int value = _held.Value;
		if (value == 0)
		{
			_gate.Wait();
		}
		_held.Value = value + 1;
		return new Scope(value);
	}

	public static async Task<T> RunAsync<T>(Func<T> work)
	{
		using (await EnterAsync().ConfigureAwait(continueOnCapturedContext: false))
		{
			return await Task.Run(work).ConfigureAwait(continueOnCapturedContext: false);
		}
	}
}
