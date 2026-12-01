using System;
using System.Collections;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.BloodPreview;

internal sealed class PyDict : IEnumerable<KeyValuePair<string, object?>>, IEnumerable
{
	private readonly List<string> _keys = new List<string>();

	private readonly Dictionary<string, object?> _map = new Dictionary<string, object>(StringComparer.Ordinal);

	public int Count => _keys.Count;

	public IReadOnlyList<string> Keys => _keys;

	public bool ContainsKey(string k)
	{
		return _map.ContainsKey(k);
	}

	public object? Get(string k)
	{
		if (!_map.TryGetValue(k, out object value))
		{
			return null;
		}
		return value;
	}

	public bool TryGet(string k, out object? v)
	{
		return _map.TryGetValue(k, out v);
	}

	public void Set(string k, object? v)
	{
		if (!_map.ContainsKey(k))
		{
			_keys.Add(k);
		}
		_map[k] = v;
	}

	public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
	{
		foreach (string key in _keys)
		{
			yield return new KeyValuePair<string, object>(key, _map[key]);
		}
	}

	IEnumerator IEnumerable.GetEnumerator()
	{
		return GetEnumerator();
	}
}
