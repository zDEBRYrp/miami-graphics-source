using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using CodeWalker.GameFiles;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundPackExtractor
{
	public static GunSoundPackExtraction Extract(string gtaRoot, IEnumerable<string> packFiles, GunSoundExtractOptions? options = null, GunSoundGameIndex? index = null, GunSoundTargets? targets = null, Action<string>? log = null)
	{
		if (options == null)
		{
			options = new GunSoundExtractOptions();
		}
		if (targets == null)
		{
			targets = GunSoundTargets.Load();
		}
		if (index == null)
		{
			index = GunSoundGameIndex.Build(gtaRoot, GunSoundIndexParts.Game | GunSoundIndexParts.Sounds | GunSoundIndexParts.Containers, log, trimMemory: true);
		}
		GunSoundPackExtraction gunSoundPackExtraction = new GunSoundPackExtraction();
		Dictionary<string, Func<byte[]>> dictionary = MapContainers(packFiles, index, gunSoundPackExtraction.Warnings, gunSoundPackExtraction.Containers);
		if (dictionary.Count == 0)
		{
			gunSoundPackExtraction.Warnings.Add("в файлах пака не найдено ни одного банка .awc");
			return gunSoundPackExtraction;
		}
		Dictionary<string, Func<byte[]>> containerOverrides = null;
		IReadOnlyCollection<string> vanillaFiles = options.VanillaFiles;
		if (vanillaFiles != null && vanillaFiles.Count > 0)
		{
			containerOverrides = MapContainers(options.VanillaFiles, index, gunSoundPackExtraction.Warnings, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
		}
		GunSoundRenderer gunSoundRenderer = new GunSoundRenderer(index, containerOverrides, options.SampleRate)
		{
			RetriggerReleaseTail = !options.ShotOnly
		};
		GunSoundRenderer gunSoundRenderer2 = new GunSoundRenderer(index, dictionary, options.SampleRate)
		{
			RetriggerReleaseTail = !options.ShotOnly
		};
		foreach (string item in (options.WeaponKeys?.Select(GunSoundTargets.KeyOf) ?? targets.Weapons.Keys).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string k) => k, StringComparer.Ordinal))
		{
			GunSoundWeaponTarget gunSoundWeaponTarget = targets.TryGet(item);
			if (gunSoundWeaponTarget == null)
			{
				gunSoundPackExtraction.Warnings.Add(item + ": нет в целях");
				continue;
			}
			Dat151WeaponSettings weaponSettings = index.GetWeaponSettings(gunSoundWeaponTarget.SettingsHashValue);
			string[] array = new string[2] { "normal", "suppressed" };
			foreach (string text in array)
			{
				if (!(text == "suppressed") || gunSoundWeaponTarget.HasSuppressor)
				{
					GunSoundExtractedWave gunSoundExtractedWave = ExtractMode(item, gunSoundWeaponTarget, weaponSettings, text, index, gunSoundRenderer, gunSoundRenderer2, dictionary, options);
					if (gunSoundExtractedWave != null)
					{
						gunSoundPackExtraction.Waves.Add(gunSoundExtractedWave);
						log?.Invoke($"{item,-22} {text,-10} {gunSoundExtractedWave.Field,-20} листьев {gunSoundExtractedWave.LeavesChanged}/{gunSoundExtractedWave.LeavesTotal} (тихих {gunSoundExtractedWave.LeavesSilent}) " + (gunSoundExtractedWave.Silent ? "ТИШИНА" : $"{gunSoundExtractedWave.DurationMs} мс пик {gunSoundExtractedWave.SourcePeakDb:0.0} dB"));
					}
				}
			}
		}
		foreach (string item2 in gunSoundRenderer.Warnings.Concat(gunSoundRenderer2.Warnings).Distinct())
		{
			gunSoundPackExtraction.Warnings.Add(item2);
		}
		return gunSoundPackExtraction;
	}

	private static GunSoundExtractedWave? ExtractMode(string key, GunSoundWeaponTarget t, Dat151WeaponSettings? live, string mode, GunSoundGameIndex index, GunSoundRenderer vanilla, GunSoundRenderer pack, IReadOnlyDictionary<string, Func<byte[]?>> packMap, GunSoundExtractOptions o)
	{
		string[] array = GunSoundRenderer.ModeFields(mode, t.IsAuto);
		HashSet<(string, uint)> hashSet = new HashSet<(string, uint)>();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		string text = null;
		uint soundHash = 0u;
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
		double num4 = 32768.0 * Math.Pow(10.0, o.SilentDb / 20.0);
		string[] array2 = array;
		foreach (string text2 in array2)
		{
			uint num5 = ((live != null) ? GunSoundRenderer.FieldOf(live, text2) : t.Field(text2));
			if (num5 == 0 || num5 == 3817852694u)
			{
				continue;
			}
			bool flag = false;
			foreach (GunSoundLeaf item2 in index.Leaves(num5))
			{
				if (item2.Container == null)
				{
					continue;
				}
				(string, uint) item = (item2.Container.ToLowerInvariant(), item2.StreamId);
				bool flag2 = hashSet.Add(item);
				if (flag2)
				{
					num++;
				}
				if (!packMap.ContainsKey(item2.Container))
				{
					continue;
				}
				GunSoundLeafWave leaf = pack.GetLeaf(item2.Container, item2.StreamId);
				if (leaf == null)
				{
					continue;
				}
				GunSoundLeafWave leaf2 = vanilla.GetLeaf(item2.Container, item2.StreamId);
				if (!(leaf2 == null) && leaf2.SampleRate == leaf.SampleRate && leaf2.Pcm.AsSpan().SequenceEqual(leaf.Pcm))
				{
					continue;
				}
				flag = true;
				if (flag2)
				{
					num2++;
					sortedSet.Add(item2.Container);
					if ((double)PeakAbs(leaf.Pcm) < num4)
					{
						num3++;
					}
				}
			}
			if (flag && text == null)
			{
				text = text2;
				soundHash = num5;
			}
		}
		if (text == null)
		{
			return null;
		}
		WavPcm wavPcm = pack.Render(soundHash);
		if (wavPcm != null && o.SameAsVanilla < 1.0)
		{
			WavPcm wavPcm2 = vanilla.Render(soundHash);
			if (wavPcm2 != null && Similarity(wavPcm, wavPcm2, o.SampleRate) >= o.SameAsVanilla)
			{
				return null;
			}
		}
		GunSoundExtractedWave gunSoundExtractedWave = new GunSoundExtractedWave
		{
			WeaponKey = key,
			Mode = mode,
			Field = text,
			SampleRate = o.SampleRate,
			LeavesTotal = num,
			LeavesChanged = num2,
			LeavesSilent = num3,
			ChangedContainers = sortedSet.ToList(),
			SourcePeakDb = Db(wavPcm?.PeakDb),
			SourceRmsDb = Db(wavPcm?.RmsDb)
		};
		WavPcm wavPcm3;
		if (wavPcm == null || wavPcm.PeakDb < o.SilentDb)
		{
			gunSoundExtractedWave.Silent = true;
			wavPcm3 = new WavPcm(o.SampleRate, Array.Empty<short>());
		}
		else
		{
			wavPcm3 = wavPcm.TrimSilence(o.TrimDb, o.FadeMs);
			if (wavPcm3.IsEmpty)
			{
				gunSoundExtractedWave.Silent = true;
			}
			else
			{
				wavPcm3 = wavPcm3.NormalizePeak(o.PeakDb);
			}
		}
		gunSoundExtractedWave.Wav = wavPcm3.ToBytes();
		gunSoundExtractedWave.DurationMs = wavPcm3.DurationMs;
		gunSoundExtractedWave.Sha256 = Convert.ToHexString(SHA256.HashData(gunSoundExtractedWave.Wav)).ToLowerInvariant();
		return gunSoundExtractedWave;
	}

	internal static double Similarity(WavPcm a, WavPcm b, int sampleRate)
	{
		float[] array = a.ToFloat();
		float[] array2 = b.ToFloat();
		int val = (int)(0.6 * (double)sampleRate);
		int num = (int)(0.015 * (double)sampleRate);
		int num2 = Math.Min(array.Length, val);
		int num3 = Math.Min(array2.Length, val);
		if (num2 < 64 || num3 < 64)
		{
			return 0.0;
		}
		double num4 = 0.0;
		for (int i = -num; i <= num; i += 8)
		{
			int num5 = Math.Max(i, 0);
			int num6 = Math.Max(-i, 0);
			int num7 = Math.Min(num2 - num5, num3 - num6);
			if (num7 >= 64)
			{
				double num8 = 0.0;
				double num9 = 0.0;
				double num10 = 0.0;
				for (int j = 0; j < num7; j++)
				{
					double num11 = array[num5 + j];
					double num12 = array2[num6 + j];
					num8 += num11 * num12;
					num9 += num11 * num11;
					num10 += num12 * num12;
				}
				if (!(num9 <= 0.0) && !(num10 <= 0.0))
				{
					num4 = Math.Max(num4, num8 / Math.Sqrt(num9 * num10));
				}
			}
		}
		return num4;
	}

	private static double Db(double? v)
	{
		if (v.HasValue && !double.IsNegativeInfinity(v.Value))
		{
			return Math.Round(v.Value, 2);
		}
		return -200.0;
	}

	private static int PeakAbs(byte[] pcm)
	{
		int num = 0;
		for (int i = 0; i + 1 < pcm.Length; i += 2)
		{
			int num2 = (short)(pcm[i] | (pcm[i + 1] << 8));
			int num3 = ((num2 == -32768) ? 32768 : Math.Abs(num2));
			if (num3 > num)
			{
				num = num3;
			}
		}
		return num;
	}

	public static List<GunSoundExtractedSlotWave> ExtractWaves(GunSoundGameIndex index, GunSoundSlotIndex slots, IEnumerable<string> packFiles, IReadOnlyCollection<string>? vanillaFiles = null, List<string>? warnings = null)
	{
		if (warnings == null)
		{
			warnings = new List<string>();
		}
		List<GunSoundExtractedSlotWave> list = new List<GunSoundExtractedSlotWave>();
		Dictionary<string, Func<byte[]>> dictionary = MapContainers(packFiles, index, warnings, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
		Dictionary<string, Func<byte[]>> dictionary2 = ((vanillaFiles != null && vanillaFiles.Count > 0) ? MapContainers(vanillaFiles, index, warnings, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)) : null);
		foreach (IGrouping<string, GunSoundWaveKey> item in slots.ByWave.Keys.GroupBy((GunSoundWaveKey k) => k.Container, StringComparer.OrdinalIgnoreCase))
		{
			if (!dictionary.TryGetValue(item.Key, out var value))
			{
				continue;
			}
			byte[] array = value();
			byte[] array2 = ((dictionary2 != null && dictionary2.TryGetValue(item.Key, out var value2)) ? value2() : index.ReadContainer(item.Key));
			if (array == null || array2 == null)
			{
				warnings.Add(item.Key + ": банк не читается");
				continue;
			}
			AwcFile awc;
			AwcFile awc2;
			try
			{
				awc = AwcWaveReplacer.Load(array, item.Key + ".awc");
				awc2 = AwcWaveReplacer.Load(array2, item.Key + ".awc");
			}
			catch (Exception ex)
			{
				warnings.Add(item.Key + ": " + ex.Message);
				continue;
			}
			foreach (GunSoundWaveKey item2 in item)
			{
				AwcStream awcStream = AwcWaveReplacer.FindStream(awc, item2.StreamId);
				AwcStream awcStream2 = AwcWaveReplacer.FindStream(awc2, item2.StreamId);
				if (awcStream == null)
				{
					continue;
				}
				byte[] rawData = awcStream.GetRawData();
				byte[] array3 = awcStream2?.GetRawData();
				if (array3 == null || rawData == null || !rawData.AsSpan().SequenceEqual(array3) || awcStream.SampleCount != awcStream2.SampleCount)
				{
					WavPcm wavPcm = AwcWaveReplacer.ReadWave(awc, item2.StreamId);
					if (wavPcm != null)
					{
						byte[] array4 = wavPcm.ToBytes();
						slots.SlotOfWave.TryGetValue(item2, out string value3);
						GunSoundSlot gunSoundSlot = ((value3 != null && slots.Slots.TryGetValue(value3, out GunSoundSlot value4)) ? value4 : null);
						list.Add(new GunSoundExtractedSlotWave
						{
							Wave = item2.ToString(),
							SlotId = (value3 ?? ""),
							Kind = (gunSoundSlot?.Kind ?? "other"),
							Part = (gunSoundSlot?.Part ?? "single"),
							Weapons = slots.WeaponsOf(item2).ToList(),
							Wav = array4,
							Sha256 = Convert.ToHexString(SHA256.HashData(array4)).ToLowerInvariant(),
							SampleRate = wavPcm.SampleRate,
							DurationMs = wavPcm.DurationMs,
							PeakDb = (double.IsNegativeInfinity(wavPcm.PeakDb) ? (-200.0) : Math.Round(wavPcm.PeakDb, 2)),
							Silent = (wavPcm.IsEmpty || wavPcm.PeakDb < -50.0)
						});
					}
				}
			}
		}
		return list;
	}

	public static Dictionary<string, Func<byte[]?>> MapContainers(IEnumerable<string> files, GunSoundGameIndex index, List<string> warnings, Dictionary<string, string> sources)
	{
		Dictionary<string, Func<byte[]>> dictionary = new Dictionary<string, Func<byte[]>>(StringComparer.OrdinalIgnoreCase);
		foreach (string file in files)
		{
			if (!File.Exists(file))
			{
				warnings.Add("нет файла пака: " + file);
				continue;
			}
			string text = Path.GetExtension(file).ToLowerInvariant();
			if (text == ".awc")
			{
				string stem = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
				List<string> list = index.Containers.Keys.Where((string k) => k.Split('/')[^1].Equals(stem, StringComparison.OrdinalIgnoreCase)).OrderBy((string k) => k, StringComparer.Ordinal).ToList();
				if (list.Count == 0)
				{
					warnings.Add(Path.GetFileName(file) + ": в игре нет банка с таким именем - пропущен");
					continue;
				}
				if (list.Count > 1)
				{
					warnings.Add(Path.GetFileName(file) + ": банков с таким именем несколько (" + string.Join(", ", list) + ") - подставлен во все");
				}
				string path = file;
				foreach (string item3 in list)
				{
					dictionary[item3] = () => File.ReadAllBytes(path);
					sources[item3] = file;
				}
				continue;
			}
			if (text != ".rpf")
			{
				warnings.Add("не .rpf и не .awc, пропущен: " + file);
				continue;
			}
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = GunSoundArchives.OpenRead(file);
				string text2 = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
				foreach (var item4 in GunSoundArchives.List(rageArchiveWrapper.Root))
				{
					string item = item4.path;
					IArchiveFile item2 = item4.file;
					if (item2.Name.EndsWith(".awc", StringComparison.OrdinalIgnoreCase))
					{
						string[] array = item.ToLowerInvariant().Split('/');
						string key = ((array.Length >= 3 && item.StartsWith("x64/audio/sfx/", StringComparison.OrdinalIgnoreCase)) ? array[^2] : text2) + "/" + Path.GetFileNameWithoutExtension(item2.Name).ToLowerInvariant();
						GunSoundArchiveRef where = new GunSoundArchiveRef(file, file, item);
						dictionary[key] = () => GunSoundArchives.TryRead(where);
						sources[key] = file + "::" + item;
					}
				}
			}
			catch (Exception ex)
			{
				warnings.Add(Path.GetFileName(file) + ": не открылся (" + ex.Message + ")");
			}
		}
		return dictionary;
	}
}
