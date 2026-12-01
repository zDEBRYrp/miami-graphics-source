using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.GunSounds;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public static class AmbientSilenceWaves
{
	public const string ShippedResource = "ambient_silence.json";

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		WriteIndented = false,
		PropertyNameCaseInsensitive = true
	};

	public const string WeatherBank = "resident/weather";

	private const uint Mark = uint.MaxValue;

	private static readonly object Gate = new object();

	private static (GunSoundGameIndex Gi, List<string> Keys)? _cache;

	public static AmbientSilencePlan? Shipped()
	{
		try
		{
			Assembly assembly = typeof(AmbientSilenceWaves).Assembly;
			string text = assembly.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith("ambient_silence.json", StringComparison.OrdinalIgnoreCase));
			if (text == null)
			{
				return null;
			}
			using Stream utf8Json = assembly.GetManifestResourceStream(text);
			return JsonSerializer.Deserialize<AmbientSilencePlan>(utf8Json, Json);
		}
		catch
		{
			return null;
		}
	}

	public static string? GameBuild(string gtaRoot)
	{
		try
		{
			string text = Path.Combine(gtaRoot, "GTA5.exe");
			return File.Exists(text) ? FileVersionInfo.GetVersionInfo(text).FileVersion : null;
		}
		catch
		{
			return null;
		}
	}

	public static AmbientSilencePlan Resolve(string gtaRoot, string cacheDir, Func<GunSoundGameIndex> index, out string source)
	{
		string text = GameBuild(gtaRoot) ?? "unknown";
		AmbientSilencePlan ambientSilencePlan = Shipped();
		if (ambientSilencePlan != null && ambientSilencePlan.GameBuild == text)
		{
			source = "shipped";
			return ambientSilencePlan;
		}
		string text2 = Path.Combine(cacheDir, string.Concat("silence_", string.Concat(text.Split(Path.GetInvalidFileNameChars())), ".json"));
		try
		{
			if (File.Exists(text2))
			{
				AmbientSilencePlan ambientSilencePlan2 = JsonSerializer.Deserialize<AmbientSilencePlan>(File.ReadAllText(text2), Json);
				if (ambientSilencePlan2 != null)
				{
					List<AmbientSilenceBank> banks = ambientSilencePlan2.Banks;
					if (banks != null && banks.Count > 0 && ambientSilencePlan2.GameBuild == text)
					{
						source = "cache";
						return ambientSilencePlan2;
					}
				}
			}
		}
		catch
		{
		}
		AmbientSilencePlan ambientSilencePlan3 = BuildPlan(index(), gtaRoot, text);
		try
		{
			Directory.CreateDirectory(cacheDir);
			File.WriteAllText(text2 + ".tmp", JsonSerializer.Serialize(ambientSilencePlan3, Json));
			File.Move(text2 + ".tmp", text2, overwrite: true);
		}
		catch
		{
		}
		source = "computed";
		return ambientSilencePlan3;
	}

	public static AmbientSilencePlan BuildPlan(GunSoundGameIndex gi, string gtaRoot, string gameBuild)
	{
		AmbientSilencePlan ambientSilencePlan = new AmbientSilencePlan
		{
			GameBuild = gameBuild
		};
		string text = Path.GetFullPath(gtaRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		foreach (IGrouping<string, string> item in Compute(gi).GroupBy((string k) => k.Split('#')[0], StringComparer.OrdinalIgnoreCase).OrderBy((IGrouping<string, string> g) => g.Key, StringComparer.Ordinal))
		{
			if (!gi.Containers.TryGetValue(item.Key, out GunSoundArchiveRef value))
			{
				continue;
			}
			string fullPath = Path.GetFullPath(value.Disk);
			if (fullPath.StartsWith(text, StringComparison.OrdinalIgnoreCase))
			{
				string text2 = fullPath;
				int length = text.Length;
				string archive = text2.Substring(length, text2.Length - length).Replace(Path.DirectorySeparatorChar, '/');
				ambientSilencePlan.Banks.Add(new AmbientSilenceBank
				{
					Container = item.Key,
					Archive = archive,
					Inner = value.Inner,
					Waves = item.Select((string k) => k.Split('#')[1]).OrderBy((string x) => x, StringComparer.Ordinal).ToList()
				});
			}
		}
		return ambientSilencePlan;
	}

	public static List<string> Compute(GunSoundGameIndex gi)
	{
		lock (Gate)
		{
			(GunSoundGameIndex, List<string>)? cache = _cache;
			if (cache.HasValue)
			{
				(GunSoundGameIndex, List<string>) valueOrDefault = cache.GetValueOrDefault();
				if (valueOrDefault.Item1 == gi)
				{
					return valueOrDefault.Item2;
				}
			}
		}
		List<string> list = Build(gi);
		lock (Gate)
		{
			_cache = (gi, list);
			return list;
		}
	}

	private static List<string> Build(GunSoundGameIndex gi)
	{
		HashSet<uint> silCats = OtherTweaksRules.SilenceCategories.ToHashSet();
		HashSet<uint> extras = OtherTweaksRules.SilenceExtraSounds.ToHashSet();
		Dictionary<uint, uint[]> dictionary = new Dictionary<uint, uint[]>();
		HashSet<uint> hashSet = new HashSet<uint>();
		uint key;
		GunSoundRelEntry value;
		foreach (KeyValuePair<uint, GunSoundRelEntry> sound in gi.Sounds)
		{
			sound.Deconstruct(out key, out value);
			uint key2 = key;
			GunSoundRelEntry gunSoundRelEntry = value;
			uint[] array = (dictionary[key2] = (from x in gunSoundRelEntry.Data.GetSoundHashes() ?? Array.Empty<MetaHash>()
				select x.Hash into x
				where x != 0 && gi.Sounds.ContainsKey(x)
				select x).Distinct().ToArray());
			uint[] array3 = array;
			foreach (uint item in array3)
			{
				hashSet.Add(item);
			}
		}
		Dictionary<uint, HashSet<uint>> inc = new Dictionary<uint, HashSet<uint>>();
		Queue<(uint H, uint C)> work = new Queue<(uint, uint)>();
		foreach (uint key4 in gi.Sounds.Keys)
		{
			if (!hashSet.Contains(key4))
			{
				Push(key4, 0u);
			}
		}
		while (work.Count > 0)
		{
			(uint H, uint C) tuple = work.Dequeue();
			uint item2 = tuple.H;
			uint item3 = tuple.C;
			uint c = Eff(item2, item3);
			uint[] array3 = dictionary[item2];
			foreach (uint h in array3)
			{
				Push(h, c);
			}
		}
		Dictionary<string, bool> dictionary2 = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<uint, GunSoundRelEntry> sound2 in gi.Sounds)
		{
			sound2.Deconstruct(out key, out value);
			uint h2 = key;
			GunSoundRelEntry gunSoundRelEntry2 = value;
			if (!(gunSoundRelEntry2.Data is Dat54SimpleSound dat54SimpleSound))
			{
				continue;
			}
			string text = gi.ContainerName(dat54SimpleSound.ContainerName.Hash);
			if (text != null)
			{
				string key3 = new GunSoundWaveKey(text.ToLowerInvariant(), dat54SimpleSound.FileName.Hash & 0x1FFFFFFF).ToString();
				bool flag = (inc.TryGetValue(h2, out HashSet<uint> value2) ? value2 : new HashSet<uint> { 0u }).All((uint incoming) => Sil(Eff(h2, incoming)));
				if (string.Equals(text, "resident/weather", StringComparison.OrdinalIgnoreCase))
				{
					flag = true;
				}
				dictionary2[key3] = (dictionary2.TryGetValue(key3, out var value3) ? (value3 & flag) : flag);
			}
		}
		return (from kv in dictionary2
			where kv.Value
			select kv.Key).OrderBy((string k) => k, StringComparer.Ordinal).ToList();
		uint Eff(uint num2, uint incoming)
		{
			if (incoming == uint.MaxValue || extras.Contains(num2))
			{
				return uint.MaxValue;
			}
			uint num3 = Own(num2);
			if (num3 == 0)
			{
				return incoming;
			}
			return num3;
		}
		uint Own(uint key4)
		{
			if (!(gi.Sounds[key4].Data is RelSound s))
			{
				return 0u;
			}
			return AmbientMixPlan.OwnCategory(s);
		}
		void Push(uint num2, uint num3)
		{
			if (!inc.TryGetValue(num2, out HashSet<uint> value4))
			{
				value4 = (inc[num2] = new HashSet<uint>());
			}
			if (value4.Add(num3))
			{
				work.Enqueue((num2, num3));
			}
		}
		bool Sil(uint num2)
		{
			if (num2 != uint.MaxValue)
			{
				return silCats.Contains(num2);
			}
			return true;
		}
	}
}
