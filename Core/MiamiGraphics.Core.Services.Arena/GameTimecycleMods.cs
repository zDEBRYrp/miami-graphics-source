using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.Arena;

public static class GameTimecycleMods
{
	public static readonly IReadOnlyList<string> Paths = (from i in Enumerable.Range(1, 4)
		select $"common/data/timecycle/timecycle_mods_{i}.xml").ToList();

	public const string ArenaLounge = "MP_H_04";

	private static readonly Regex NameRx = new Regex("<modifier\\s+name=\"([^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly object Gate = new object();

	private static (string path, long len, long ticks, HashSet<uint>? mods)? _cache;

	public static bool HasArenaLounge(IReadOnlySet<uint>? mods)
	{
		return mods?.Contains(Hash("MP_H_04")) ?? true;
	}

	public static uint Hash(string name)
	{
		return JenkHash.GenHash(name.Trim().ToLowerInvariant());
	}

	public static HashSet<uint>? Parse(IReadOnlyList<byte[]?> files)
	{
		if (files.Count == 0 || files.Any((byte[] f) => f == null || f.Length == 0))
		{
			return null;
		}
		HashSet<uint> hashSet = new HashSet<uint>();
		foreach (byte[] file in files)
		{
			foreach (Match item in NameRx.Matches(Encoding.UTF8.GetString(file)))
			{
				hashSet.Add(Hash(item.Groups[1].Value));
			}
		}
		return hashSet;
	}

	public static HashSet<uint>? Read(string? updateRpf)
	{
		if (string.IsNullOrWhiteSpace(updateRpf))
		{
			return null;
		}
		try
		{
			FileInfo fileInfo = new FileInfo(updateRpf);
			if (!fileInfo.Exists)
			{
				return null;
			}
			long length = fileInfo.Length;
			long ticks = fileInfo.LastWriteTimeUtc.Ticks;
			lock (Gate)
			{
				(string, long, long, HashSet<uint>)? cache = _cache;
				if (cache.HasValue)
				{
					(string, long, long, HashSet<uint>) valueOrDefault = cache.GetValueOrDefault();
					if (valueOrDefault.Item2 == length && valueOrDefault.Item3 == ticks && string.Equals(valueOrDefault.Item1, fileInfo.FullName, StringComparison.OrdinalIgnoreCase))
					{
						return valueOrDefault.Item4;
					}
				}
			}
			Dictionary<string, byte[]> live = PatchCustomizationSupport.ExtractManyFromArchive(fileInfo.FullName, Paths);
			HashSet<uint> hashSet = Parse(Paths.Select((string p) => (!live.TryGetValue(p, out byte[] value)) ? null : value).ToList());
			if (hashSet != null)
			{
				lock (Gate)
				{
					_cache = (fileInfo.FullName, length, ticks, hashSet);
				}
			}
			return hashSet;
		}
		catch
		{
			return null;
		}
	}
}
