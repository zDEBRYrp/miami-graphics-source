using System;

namespace MiamiGraphics.Core.Services;

public sealed class MinimapJavaSource
{
	private readonly Func<string?> _resolve;

	private readonly bool _fixed;

	private readonly object _lock = new object();

	private bool _asked;

	private string? _value;

	public bool Asked
	{
		get
		{
			lock (_lock)
			{
				return _asked;
			}
		}
	}

	public bool Refused
	{
		get
		{
			lock (_lock)
			{
				return _asked && !_fixed && _value == null;
			}
		}
	}

	public MinimapJavaSource(Func<string?> resolve)
		: this(resolve, isFixed: false)
	{
	}

	private MinimapJavaSource(Func<string?> resolve, bool isFixed)
	{
		_resolve = resolve ?? throw new ArgumentNullException("resolve");
		_fixed = isFixed;
	}

	public static MinimapJavaSource Fixed(string? javaExe)
	{
		return new MinimapJavaSource(() => javaExe, isFixed: true);
	}

	internal string Get(Func<string?, string> pin)
	{
		string value;
		lock (_lock)
		{
			if (!_asked)
			{
				_asked = true;
				_value = _resolve();
			}
			value = _value;
		}
		if (value == null && !_fixed)
		{
			throw new MinimapJavaUnavailableException();
		}
		return pin(value);
	}
}
