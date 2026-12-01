using System.Collections.Generic;
using System.Diagnostics;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class ReduxInstallClock
{
	private readonly Stopwatch _total = Stopwatch.StartNew();

	private readonly List<KeyValuePair<string, long>> _stages = new List<KeyValuePair<string, long>>();

	private readonly object _gate = new object();

	private readonly List<KeyValuePair<string, long>> _subs = new List<KeyValuePair<string, long>>();

	private string? _current;

	private long _currentFrom;

	private string? _sub;

	private long _subFrom;

	public long TotalMs => _total.ElapsedMilliseconds;

	public long WaitMs { get; set; }

	public IReadOnlyList<KeyValuePair<string, long>> Substages
	{
		get
		{
			lock (_gate)
			{
				return _subs.ToArray();
			}
		}
	}

	public IReadOnlyList<KeyValuePair<string, long>> Stages
	{
		get
		{
			lock (_gate)
			{
				return _stages.ToArray();
			}
		}
	}

	public void Start(string stage)
	{
		lock (_gate)
		{
			CloseSub();
			CloseCurrent();
			_current = stage;
			_currentFrom = _total.ElapsedMilliseconds;
		}
	}

	public void Sub(string key)
	{
		lock (_gate)
		{
			CloseSub();
			_sub = key;
			_subFrom = _total.ElapsedMilliseconds;
		}
	}

	public void Stop()
	{
		lock (_gate)
		{
			CloseSub();
			CloseCurrent();
		}
	}

	private void CloseSub()
	{
		if (_sub != null)
		{
			long num = _total.ElapsedMilliseconds - _subFrom;
			int num2 = _subs.FindIndex((KeyValuePair<string, long> s) => s.Key == _sub);
			if (num2 >= 0)
			{
				_subs[num2] = new KeyValuePair<string, long>(_sub, _subs[num2].Value + num);
			}
			else
			{
				_subs.Add(new KeyValuePair<string, long>(_sub, num));
			}
			_sub = null;
		}
	}

	private void CloseCurrent()
	{
		if (_current != null)
		{
			long num = _total.ElapsedMilliseconds - _currentFrom;
			int num2 = _stages.FindIndex((KeyValuePair<string, long> s) => s.Key == _current);
			if (num2 >= 0)
			{
				_stages[num2] = new KeyValuePair<string, long>(_current, _stages[num2].Value + num);
			}
			else
			{
				_stages.Add(new KeyValuePair<string, long>(_current, num));
			}
			_current = null;
		}
	}
}
