using System;
using System.Collections.Generic;
using System.IO;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.StockReset;

public sealed class StockHashCache
{
	public sealed class Entry
	{
		public long Size { get; set; }

		public long MtimeTicks { get; set; }

		public string? Head { get; set; }

		public string? Sha256 { get; set; }
	}

	private readonly Dictionary<string, Entry> _map;

	private readonly string? _path;

	private readonly object _lock = new object();

	public StockHashCache(string? path)
	{
		_path = path;
		_map = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
		if (path == null)
		{
			return;
		}
		try
		{
			Dictionary<string, Entry> dictionary = AtomicFile.ReadJson<Dictionary<string, Entry>>(path);
			if (dictionary == null)
			{
				return;
			}
			foreach (KeyValuePair<string, Entry> item in dictionary)
			{
				_map[item.Key] = item.Value;
			}
		}
		catch
		{
		}
	}

	public Entry? Get(string rel, long size, DateTime mtimeUtc)
	{
		lock (_lock)
		{
			Entry value;
			return (_map.TryGetValue(rel, out value) && value.Size == size && value.MtimeTicks == mtimeUtc.Ticks) ? new Entry
			{
				Size = value.Size,
				MtimeTicks = value.MtimeTicks,
				Head = value.Head,
				Sha256 = value.Sha256
			} : null;
		}
	}

	public void Put(string rel, Entry e)
	{
		lock (_lock)
		{
			_map[rel] = e;
		}
	}

	public void Save()
	{
		if (_path == null)
		{
			return;
		}
		Dictionary<string, Entry> value;
		lock (_lock)
		{
			value = new Dictionary<string, Entry>(_map, StringComparer.OrdinalIgnoreCase);
		}
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(_path));
			AtomicFile.WriteJson(_path, value);
		}
		catch
		{
		}
	}
}
