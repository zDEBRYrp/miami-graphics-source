using System;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Admin;

internal sealed class CoalescingPercent : IProgress<int>
{
	private readonly Func<int, Task> _apply;

	private readonly object _gate = new object();

	private int _latest = int.MinValue;

	private int _applied = int.MinValue;

	private bool _running;

	public CoalescingPercent(Func<int, Task> apply)
	{
		_apply = apply;
	}

	public void Report(int value)
	{
		lock (_gate)
		{
			if (value == _latest)
			{
				return;
			}
			_latest = value;
			if (_running)
			{
				return;
			}
			_running = true;
		}
		Task.Run((Func<Task?>)PumpAsync);
	}

	private async Task PumpAsync()
	{
		while (true)
		{
			int v;
			lock (_gate)
			{
				if (_latest == _applied)
				{
					_running = false;
					break;
				}
				v = _latest;
			}
			try
			{
				await _apply(v).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception)
			{
			}
			lock (_gate)
			{
				_applied = v;
			}
		}
	}
}
