using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundPackPick
{
	public static string ModeOfField(string field)
	{
		if (!(field == "SuppressedFireSound") && !(field == "SuppressedEchoSound"))
		{
			return "normal";
		}
		return "suppressed";
	}

	private static bool IsShot(string field)
	{
		string text = GunSoundSlotKinds.OfField(field);
		if (text == "fire" || text == "suppressed")
		{
			return true;
		}
		return false;
	}

	public static HashSet<GunSoundWaveKey> WavesToRevert(IEnumerable<GunSoundWaveKey> changed, IReadOnlyDictionary<GunSoundWaveKey, List<GunSoundSlotUse>> uses, IReadOnlyCollection<GunSoundPick> excluded, List<GunSoundPickShared>? shared = null)
	{
		HashSet<(string, string)> off = new HashSet<(string, string)>(excluded.Select((GunSoundPick p) => (p.Weapon.ToLowerInvariant(), Mode: p.Mode)));
		HashSet<GunSoundWaveKey> hashSet = new HashSet<GunSoundWaveKey>();
		Dictionary<(string, string), SortedSet<string>> dictionary = new Dictionary<(string, string), SortedSet<string>>();
		foreach (GunSoundWaveKey item in changed)
		{
			if (!uses.TryGetValue(item, out List<GunSoundSlotUse> value) || value.Count == 0)
			{
				continue;
			}
			if (value.All(Off))
			{
				hashSet.Add(item);
				continue;
			}
			List<string> list = (from u in value
				where !Off(u)
				select u.Weapon).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			foreach (GunSoundSlotUse item2 in value.Where((GunSoundSlotUse u) => Off(u) && IsShot(u.Field)))
			{
				(string, string) key = (item2.Weapon, ModeOfField(item2.Field));
				if (!dictionary.TryGetValue(key, out var value2))
				{
					value2 = (dictionary[key] = new SortedSet<string>(StringComparer.OrdinalIgnoreCase));
				}
				foreach (string item3 in list)
				{
					if (!string.Equals(item3, item2.Weapon, StringComparison.OrdinalIgnoreCase))
					{
						value2.Add(item3);
					}
				}
			}
		}
		if (shared != null)
		{
			foreach (var (tuple2, sortedSet3) in dictionary.OrderBy((KeyValuePair<(string Weapon, string Mode), SortedSet<string>> x) => x.Key.Weapon, StringComparer.Ordinal).ThenBy((KeyValuePair<(string Weapon, string Mode), SortedSet<string>> x) => x.Key.Mode, StringComparer.Ordinal))
			{
				if (sortedSet3.Count > 0)
				{
					shared.Add(new GunSoundPickShared(tuple2.Item1, tuple2.Item2, sortedSet3.ToList()));
				}
			}
		}
		return hashSet;
		bool Off(GunSoundSlotUse u)
		{
			return off.Contains((u.Weapon.ToLowerInvariant(), ModeOfField(u.Field)));
		}
	}

	public static HashSet<uint> ChangedStreams(AwcFile pack, AwcFile stock)
	{
		HashSet<uint> hashSet = new HashSet<uint>();
		AwcStream[] array = pack.Streams ?? Array.Empty<AwcStream>();
		foreach (AwcStream awcStream in array)
		{
			uint num = (awcStream.StreamInfo?.Id ?? 0) & 0x1FFFFFFF;
			if (num == 0)
			{
				continue;
			}
			AwcStream awcStream2 = AwcWaveReplacer.FindStream(stock, num);
			if (awcStream2 == null || awcStream.SampleCount != awcStream2.SampleCount)
			{
				hashSet.Add(num);
				continue;
			}
			byte[] rawData = awcStream.GetRawData();
			byte[] rawData2 = awcStream2.GetRawData();
			if (rawData == null || rawData2 == null || !rawData.AsSpan().SequenceEqual(rawData2))
			{
				hashSet.Add(num);
			}
		}
		return hashSet;
	}

	public static GunSoundPackPickResult Apply(GunSoundGameIndex index, GunSoundSlotIndex slots, IEnumerable<string> packFiles, IReadOnlyCollection<GunSoundPick> excluded, Func<string, byte[]?> stockBank, string outDir, Action<string>? log = null)
	{
		GunSoundPackPickResult gunSoundPackPickResult = new GunSoundPackPickResult();
		if (excluded.Count == 0)
		{
			return gunSoundPackPickResult;
		}
		GunSoundKeys.Ensure();
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, Func<byte[]>> dictionary2 = GunSoundPackExtractor.MapContainers(packFiles, index, gunSoundPackPickResult.Warnings, dictionary);
		Dictionary<string, List<GunSoundWaveKey>> dictionary3 = slots.ByWave.Keys.GroupBy((GunSoundWaveKey k) => k.Container, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, GunSoundWaveKey> g) => g.Key, (IGrouping<string, GunSoundWaveKey> g) => g.ToList(), StringComparer.OrdinalIgnoreCase);
		Dictionary<string, List<(string, byte[], bool)>> dictionary4 = new Dictionary<string, List<(string, byte[], bool)>>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<GunSoundPickShared> list = new List<GunSoundPickShared>();
		string key;
		foreach (KeyValuePair<string, Func<byte[]>> item6 in dictionary2.OrderBy((KeyValuePair<string, Func<byte[]>> kv) => kv.Key, StringComparer.Ordinal))
		{
			item6.Deconstruct(out key, out var value);
			string container = key;
			Func<byte[]> func = value;
			if (!dictionary3.TryGetValue(container, out var value2) || !dictionary.TryGetValue(container, out var value3))
			{
				continue;
			}
			int num = value3.IndexOf("::", StringComparison.Ordinal);
			string text = ((num < 0) ? value3 : value3.Substring(0, num));
			string text2;
			if (num >= 0)
			{
				key = value3;
				int num2 = num + 2;
				text2 = key.Substring(num2, key.Length - num2);
			}
			else
			{
				text2 = "";
			}
			string item = text2;
			if (num < 0 && !hashSet.Add(text))
			{
				continue;
			}
			byte[] array = func();
			byte[] array2 = stockBank(container);
			if (array == null || array2 == null)
			{
				gunSoundPackPickResult.Warnings.Add(container + ": банк не читается");
				continue;
			}
			AwcFile pack;
			AwcFile awcFile;
			try
			{
				pack = AwcWaveReplacer.Load(array, container + ".awc");
				awcFile = AwcWaveReplacer.Load(array2, container + ".awc");
			}
			catch (Exception ex)
			{
				gunSoundPackPickResult.Warnings.Add(container + ": " + ex.Message);
				continue;
			}
			HashSet<uint> changed = ChangedStreams(pack, awcFile);
			if (changed.Count == 0)
			{
				continue;
			}
			HashSet<GunSoundWaveKey> revert = WavesToRevert(value2.Where((GunSoundWaveKey k) => changed.Contains(k.StreamId)), slots.ByWave, excluded, list);
			if (revert.Count == 0)
			{
				continue;
			}
			bool flag = changed.All((uint id) => revert.Contains(new GunSoundWaveKey(container.ToLowerInvariant(), id)));
			byte[] item2;
			if (flag)
			{
				item2 = array2;
			}
			else
			{
				Dictionary<uint, WavPcm> dictionary5 = new Dictionary<uint, WavPcm>();
				foreach (GunSoundWaveKey item7 in revert)
				{
					WavPcm wavPcm = AwcWaveReplacer.ReadWave(awcFile, item7.StreamId);
					if (wavPcm == null)
					{
						gunSoundPackPickResult.Warnings.Add($"{item7}: волна игры не читается, остаётся из пака");
					}
					else
					{
						dictionary5[item7.StreamId] = wavPcm;
					}
				}
				if (dictionary5.Count == 0)
				{
					continue;
				}
				item2 = AwcWaveReplacer.Replace(array, dictionary5, out AwcReplaceReport report, container + ".awc");
				foreach (uint item8 in report.Missing)
				{
					gunSoundPackPickResult.Warnings.Add($"{container}#{item8:X8}: волны нет в банке пака");
				}
			}
			gunSoundPackPickResult.WavesReverted += revert.Count;
			if (flag)
			{
				gunSoundPackPickResult.BanksRestored++;
			}
			log?.Invoke($"{container}: вернул к игре {revert.Count} из {changed.Count} изменённых волн" + (flag ? " (банк целиком)" : ""));
			if (!dictionary4.TryGetValue(text, out var value4))
			{
				value4 = (dictionary4[text] = new List<(string, byte[], bool)>());
			}
			value4.Add((item, item2, flag));
		}
		foreach (IGrouping<(string, string), GunSoundPickShared> item9 in from x in list
			group x by (x.Weapon.ToLowerInvariant(), Mode: x.Mode))
		{
			gunSoundPackPickResult.Shared.Add(new GunSoundPickShared(item9.First().Weapon, item9.First().Mode, item9.SelectMany((GunSoundPickShared x) => x.With).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string x) => x, StringComparer.Ordinal)
				.ToList()));
		}
		if (dictionary4.Count == 0)
		{
			return gunSoundPackPickResult;
		}
		Directory.CreateDirectory(outDir);
		foreach (KeyValuePair<string, List<(string, byte[], bool)>> item10 in dictionary4)
		{
			item10.Deconstruct(out key, out var value5);
			string text3 = key;
			List<(string, byte[], bool)> list3 = value5;
			if (list3.All(((string Inner, byte[] Bytes, bool Restored) p) => p.Inner.Length == 0))
			{
				(string, byte[], bool) tuple = list3[0];
				byte[] item3 = tuple.Item2;
				if (tuple.Item3)
				{
					gunSoundPackPickResult.Files[text3] = null;
					continue;
				}
				string text4 = Path.Combine(outDir, Path.GetFileName(text3));
				File.WriteAllBytes(text4, item3);
				gunSoundPackPickResult.Files[text3] = text4;
				continue;
			}
			if (list3.All(((string Inner, byte[] Bytes, bool Restored) p) => p.Restored) && SameAsStockExcept(text3, list3.Select(((string Inner, byte[] Bytes, bool Restored) p) => p.Inner), dictionary2, dictionary, stockBank))
			{
				log?.Invoke(Path.GetFileName(text3) + ": после отбора как в игре - не ставится");
				gunSoundPackPickResult.Files[text3] = null;
				continue;
			}
			string text5 = Path.Combine(outDir, Path.GetFileName(text3));
			File.Copy(text3, text5, overwrite: true);
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text5))
			{
				foreach (var item11 in list3)
				{
					string item4 = item11.Item1;
					byte[] item5 = item11.Item2;
					IArchiveBinaryFile obj = (GunSoundArchives.File(rageArchiveWrapper.Root, item4) as IArchiveBinaryFile) ?? throw new InvalidOperationException(Path.GetFileName(text3) + ": нет записи " + item4);
					obj.Import(new MemoryStream(item5));
					obj.IsCompressed = false;
					obj.IsEncrypted = false;
					obj.UncompressedSize = (uint)item5.Length;
				}
				rageArchiveWrapper.Flush();
			}
			if (!PatchCustomizationSupport.FixLiveArchiveChecksums(text5, Array.Empty<string>()))
			{
				throw new InvalidOperationException(Path.GetFileName(text3) + ": архив не запечатан после отбора звуков");
			}
			gunSoundPackPickResult.Files[text3] = text5;
		}
		return gunSoundPackPickResult;
	}

	private static bool SameAsStockExcept(string file, IEnumerable<string> restoredInner, IReadOnlyDictionary<string, Func<byte[]?>> packMap, IReadOnlyDictionary<string, string> sources, Func<string, byte[]?> stockBank)
	{
		HashSet<string> hashSet = new HashSet<string>(restoredInner, StringComparer.OrdinalIgnoreCase);
		string text = file + "::";
		foreach (KeyValuePair<string, string> source in sources)
		{
			source.Deconstruct(out var key, out var value);
			string text2 = key;
			string text3 = value;
			if (!text3.StartsWith(text, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			value = text3;
			int length = text.Length;
			if (!hashSet.Contains(value.Substring(length, value.Length - length)))
			{
				byte[] array = (packMap.TryGetValue(text2, out Func<byte[]> value2) ? value2() : null);
				byte[] array2 = stockBank(text2);
				if (array == null || array2 == null || !array.AsSpan().SequenceEqual(array2))
				{
					return false;
				}
			}
		}
		return true;
	}
}
