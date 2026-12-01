using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.Clothing;

public static class ClothingGloves
{
	private static readonly Lazy<Dictionary<int, int[]>[]> Table = new Lazy<Dictionary<int, int[]>[]>(Load);

	private static readonly Lazy<Dictionary<int, int>[]> TopTable = new Lazy<Dictionary<int, int>[]>(() => LoadTops("top_torsos.json"));

	private static readonly Lazy<Dictionary<int, int>[]> TopGuess = new Lazy<Dictionary<int, int>[]>(() => LoadTops("top_torsos_guess.json"));

	private static Dictionary<int, int[]>[] Load()
	{
		Dictionary<int, int[]>[] array = LoadRows(".gloves_torsos.json");
		Dictionary<int, int[]>[] array2 = LoadRows(".gloves_torsos_guess.json");
		for (int i = 0; i < Math.Min(array.Length, array2.Length); i++)
		{
			foreach (KeyValuePair<int, int[]> item in array2[i])
			{
				array[i].TryAdd(item.Key, item.Value);
			}
		}
		return array;
	}

	private static Dictionary<int, int[]>[] LoadRows(string file)
	{
		Assembly assembly = typeof(ClothingGloves).Assembly;
		string name = assembly.GetManifestResourceNames().First((string n) => n.EndsWith(file, StringComparison.OrdinalIgnoreCase));
		using Stream utf8Json = assembly.GetManifestResourceStream(name);
		return (JsonSerializer.Deserialize<List<Dictionary<string, int[]>>>(utf8Json) ?? new List<Dictionary<string, int[]>>()).Select((Dictionary<string, int[]> g) => g.ToDictionary((KeyValuePair<string, int[]> kv) => int.Parse(kv.Key), (KeyValuePair<string, int[]> kv) => kv.Value)).ToArray();
	}

	private static Dictionary<int, int[]>? Rows(string gender)
	{
		int num = (string.Equals(gender, "female", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
		if (num >= Table.Value.Length)
		{
			return null;
		}
		return Table.Value[num];
	}

	public static int? GloveIndex(string gender, int torsoId)
	{
		Dictionary<int, int[]> dictionary = Rows(gender);
		if (dictionary == null)
		{
			return null;
		}
		foreach (int[] value in dictionary.Values)
		{
			int num = Array.IndexOf(value, torsoId);
			if (num >= 0)
			{
				return num;
			}
		}
		return null;
	}

	public static int? GloveTorso(string gender, int topTorso, int gloveIndex)
	{
		Dictionary<int, int[]> dictionary = Rows(gender);
		if (dictionary == null || !dictionary.TryGetValue(topTorso, out var value) || gloveIndex < 0 || gloveIndex >= value.Length || value[gloveIndex] <= 0)
		{
			return null;
		}
		return value[gloveIndex];
	}

	public static int? BareTorso(string gender, int torsoId)
	{
		Dictionary<int, int[]> dictionary = Rows(gender);
		if (dictionary == null || torsoId <= 0 || dictionary.ContainsKey(torsoId))
		{
			return null;
		}
		foreach (KeyValuePair<int, int[]> item in dictionary)
		{
			if (Array.IndexOf(item.Value, torsoId) >= 0)
			{
				return item.Key;
			}
		}
		return null;
	}

	private static Dictionary<int, int>[] LoadTops(string file)
	{
		Assembly assembly = typeof(ClothingGloves).Assembly;
		string name = assembly.GetManifestResourceNames().First((string n) => n.EndsWith("." + file, StringComparison.OrdinalIgnoreCase));
		Dictionary<string, Dictionary<string, int>> raw;
		using (Stream utf8Json = assembly.GetManifestResourceStream(name))
		{
			raw = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, int>>>(utf8Json) ?? new Dictionary<string, Dictionary<string, int>>();
			return new Dictionary<int, int>[2]
			{
				Of("male"),
				Of("female")
			};
		}
		Dictionary<int, int> Of(string g)
		{
			if (!raw.TryGetValue(g, out Dictionary<string, int> value))
			{
				return new Dictionary<int, int>();
			}
			return value.ToDictionary((KeyValuePair<string, int> kv) => int.Parse(kv.Key), (KeyValuePair<string, int> kv) => kv.Value);
		}
	}

	public static int? TopTorso(string gender, int topId)
	{
		int num = (string.Equals(gender, "female", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
		if (TopTable.Value[num].TryGetValue(topId, out var value))
		{
			if (value < 0)
			{
				return null;
			}
			return value;
		}
		if (!TopGuess.Value[num].TryGetValue(topId, out var value2))
		{
			return null;
		}
		return value2;
	}

	public static List<(int TargetId, int SourceId)> TopPairs(string gender, int targetTopTorso, int sourceTopTorso)
	{
		Dictionary<int, int[]> dictionary = Rows(gender);
		if (dictionary == null || !dictionary.TryGetValue(targetTopTorso, out var t) || !dictionary.TryGetValue(sourceTopTorso, out var s))
		{
			return new List<(int, int)>();
		}
		return (from i in Enumerable.Range(0, Math.Min(t.Length, s.Length))
			where t[i] > 0 && s[i] > 0 && t[i] != s[i]
			select (t[i], s[i]) into x
			group x by x.Item1 into g
			select g.First()).ToList();
	}

	public static List<(int TargetId, int SourceId)> Pairs(string gender, int targetGlove, int sourceGlove)
	{
		return PairsIn(Rows(gender), targetGlove, sourceGlove);
	}

	public static int? OwnRowSource(string gender, int targetTorso, int sourceTorso)
	{
		return OwnRowSourceIn(Rows(gender), targetTorso, sourceTorso);
	}

	internal static int? OwnRowSourceIn(Dictionary<int, int[]>? rows, int targetTorso, int sourceTorso)
	{
		if (rows == null)
		{
			return null;
		}
		foreach (int[] value in rows.Values)
		{
			if (Array.IndexOf(value, targetTorso) >= 0)
			{
				int num = rows.Values.Select((int[] x) => Array.IndexOf(x, sourceTorso)).FirstOrDefault((int i) => i >= 0, -1);
				if (num < 0 || num >= value.Length || value[num] <= 0 || value[num] == sourceTorso)
				{
					return null;
				}
				return value[num];
			}
		}
		return null;
	}

	internal static List<(int TargetId, int SourceId)> PairsIn(Dictionary<int, int[]>? rows, int targetGlove, int sourceGlove)
	{
		if (rows == null)
		{
			return new List<(int, int)>();
		}
		return (from r in rows.Values
			where targetGlove < r.Length && sourceGlove < r.Length && r[targetGlove] > 0 && r[sourceGlove] > 0
			select (r[targetGlove], r[sourceGlove]) into x
			group x by x.Item1 into g
			select g.First()).ToList();
	}
}
