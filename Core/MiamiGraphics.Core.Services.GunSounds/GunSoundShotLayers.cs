using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundShotLayers
{
	public const double MinMainShare = 0.02;

	public const int WideGuns = 30;

	public const double StereoWeight = 2.0;

	public static WavPcm Silence(int rate = 32000)
	{
		return new WavPcm(rate, new short[16]);
	}

	public static GunSoundShotAnalysis? Analyze(GunSoundGameIndex index, string weaponKey, string mode, GunSoundTargets? targets = null, GunSoundRenderer? renderer = null, GunSoundSlotIndex? slots = null, GunSoundRenderer? structure = null)
	{
		if (targets == null)
		{
			targets = GunSoundTargets.Load();
		}
		GunSoundStructureSpec gunSoundStructureSpec = null;
		if (structure != null && structure != renderer)
		{
			gunSoundStructureSpec = GunSoundStructureSpec.Of(structure);
			if ((object)gunSoundStructureSpec == null)
			{
				return AnalyzeInner(index, weaponKey, mode, targets, renderer, slots, structure);
			}
		}
		bool banks = (renderer != null && renderer.HasContainerOverrides) || renderer?.WaveOverrides != null;
		GunSoundBankSpec spec = ((renderer?.WaveOverrides != null) ? null : renderer?.BankSpec);
		if (renderer?.WaveOverrides == null && SoundWearShadow.TryLayersCore(index, weaponKey, mode, targets, banks, spec, out GunSoundShotAnalysis analysis, gunSoundStructureSpec))
		{
			return analysis;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			GunSoundShotAnalysis gunSoundShotAnalysis = AnalyzeInner(index, weaponKey, mode, targets, renderer, slots, structure);
			SoundWearShadow.Layers(index, weaponKey, mode, targets, banks, spec, gunSoundShotAnalysis, null, stopwatch.ElapsedMilliseconds, gunSoundStructureSpec);
			return gunSoundShotAnalysis;
		}
		catch (Exception ex)
		{
			SoundWearShadow.Layers(index, weaponKey, mode, targets, banks, spec, null, ex.GetType().Name + ": " + ex.Message, stopwatch.ElapsedMilliseconds, gunSoundStructureSpec);
			throw;
		}
	}

	private static GunSoundShotAnalysis? AnalyzeInner(GunSoundGameIndex index, string weaponKey, string mode, GunSoundTargets targets, GunSoundRenderer? renderer, GunSoundSlotIndex? slots, GunSoundRenderer? structure)
	{
		GunSoundWeaponTarget gunSoundWeaponTarget = targets.TryGet(weaponKey);
		if (gunSoundWeaponTarget == null || (mode == "suppressed" && !gunSoundWeaponTarget.HasSuppressor))
		{
			return null;
		}
		Dat151WeaponSettings weaponSettings = index.GetWeaponSettings(gunSoundWeaponTarget.SettingsHashValue);
		GunSoundRenderer gunSoundRenderer = renderer ?? new GunSoundRenderer(index);
		if (slots == null)
		{
			slots = GunSoundSlotIndex.Build(index, targets);
		}
		IReadOnlyDictionary<GunSoundWaveKey, WavPcm> waveOverrides = gunSoundRenderer.WaveOverrides;
		try
		{
			string[] array = GunSoundRenderer.ModeFields(mode, gunSoundWeaponTarget.IsAuto);
			foreach (string text in array)
			{
				uint num = ((weaponSettings != null) ? GunSoundRenderer.FieldOf(weaponSettings, text) : gunSoundWeaponTarget.Field(text));
				if (num == 0 || num == 3817852694u)
				{
					continue;
				}
				GunSoundShotAnalysis gunSoundShotAnalysis = new GunSoundShotAnalysis
				{
					Weapon = weaponKey,
					Mode = mode,
					Field = text,
					FieldHash = num,
					IsAuto = gunSoundWeaponTarget.IsAuto
				};
				foreach (var item5 in PartsOf(index, num))
				{
					string item = item5.Part;
					uint item2 = item5.Root;
					int item3 = item5.Pitch;
					double item4 = item5.Vol;
					List<GunSoundLayer> list = new List<GunSoundLayer>();
					Collect(index, gunSoundRenderer, structure ?? gunSoundRenderer, item2, item, item3, item4, list, 0, new HashSet<uint>());
					if (list.Count == 0)
					{
						continue;
					}
					gunSoundRenderer.WaveOverrides = null;
					double num2 = Energy(gunSoundRenderer.RenderMix(item2));
					if (num2 <= 0.0)
					{
						continue;
					}
					foreach (GunSoundLayer item6 in list)
					{
						gunSoundRenderer.WaveOverrides = item6.Waves.ToDictionary((GunSoundWaveKey k) => k, (GunSoundWaveKey _) => Silence());
						item6.Share = Math.Clamp(1.0 - Energy(gunSoundRenderer.RenderMix(item2)) / num2, 0.0, 1.0);
						item6.Guns = item6.Waves.SelectMany(slots.WeaponsOf).Distinct(StringComparer.OrdinalIgnoreCase).Count();
					}
					RankLayers(list);
					gunSoundShotAnalysis.Layers.AddRange(list);
				}
				if (gunSoundShotAnalysis.Layers.Any((GunSoundLayer l) => l.Main))
				{
					return gunSoundShotAnalysis;
				}
			}
			return null;
		}
		finally
		{
			gunSoundRenderer.WaveOverrides = waveOverrides;
		}
	}

	public static void RankLayers(IList<GunSoundLayer> layers)
	{
		foreach (GunSoundLayer layer in layers)
		{
			layer.Rank = -1;
			layer.Main = false;
		}
		List<GunSoundLayer> list = layers.Where((GunSoundLayer l) => l.Share > 0.02).ToList();
		List<GunSoundLayer> list2 = list.Where((GunSoundLayer l) => l.SampleRate >= 8000 && l.Guns < 30).ToList();
		if (list2.Count == 0)
		{
			list2 = list.Where((GunSoundLayer l) => l.SampleRate >= 8000).ToList();
		}
		if (list2.Count == 0)
		{
			list2 = list;
		}
		List<GunSoundLayer> list3 = (from l in list2
			orderby l.Share * ((l.Channels >= 2) ? 2.0 : 1.0) descending, l.Guns
			select l).ToList();
		for (int num = 0; num < list3.Count; num++)
		{
			list3[num].Rank = num;
		}
		if (list3.Count > 0)
		{
			list3[0].Main = true;
		}
	}

	private static List<(string Part, uint Root, int Pitch, double Vol)> PartsOf(GunSoundGameIndex index, uint field)
	{
		uint key = field;
		int num = 0;
		double num2 = 0.0;
		for (int i = 0; i < 4; i++)
		{
			if (!index.Sounds.TryGetValue(key, out var value))
			{
				break;
			}
			if (!(value.Data is Dat54Sound dat54Sound))
			{
				break;
			}
			bool flag;
			if (dat54Sound is Dat54RetriggeredOverlappedSound dat54RetriggeredOverlappedSound)
			{
				num += dat54Sound.Header?.Pitch ?? 0;
				num2 += (double)(dat54Sound.Header?.Volume ?? 0) / 100.0;
				List<(string, uint, int, double)> list = new List<(string, uint, int, double)>();
				uint hash = dat54RetriggeredOverlappedSound.StartSound.Hash;
				if ((hash != 0 && hash != 3817852694u) || 1 == 0)
				{
					list.Add(("start", dat54RetriggeredOverlappedSound.StartSound.Hash, num, num2));
				}
				hash = dat54RetriggeredOverlappedSound.RetriggerSound.Hash;
				flag = ((hash == 0 || hash == 3817852694u) ? true : false);
				if (!flag && dat54RetriggeredOverlappedSound.RetriggerSound.Hash != dat54RetriggeredOverlappedSound.StartSound.Hash)
				{
					list.Add(("retrigger", dat54RetriggeredOverlappedSound.RetriggerSound.Hash, num, num2));
				}
				if (list.Count <= 0)
				{
					break;
				}
				return list;
			}
			MetaHash[] soundHashes = dat54Sound.GetSoundHashes();
			flag = soundHashes == null || soundHashes.Length != 1;
			if (!flag)
			{
				bool flag2 = ((dat54Sound is Dat54MultitrackSound || dat54Sound is Dat54RandomizedSound || dat54Sound is Dat54SimpleSound) ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				break;
			}
			num += dat54Sound.Header?.Pitch ?? 0;
			num2 += (double)(dat54Sound.Header?.Volume ?? 0) / 100.0;
			key = soundHashes[0].Hash;
		}
		return new List<(string, uint, int, double)> { ("single", field, 0, 0.0) };
	}

	private static void Collect(GunSoundGameIndex index, GunSoundRenderer r, GunSoundRenderer structure, uint h, string part, int pitch, double vol, List<GunSoundLayer> layers, int depth, HashSet<uint> seen)
	{
		if (h == 0 || h == 3817852694u || depth > 24 || !seen.Add(h) || !index.Sounds.TryGetValue(h, out var value) || !(value.Data is Dat54Sound dat54Sound))
		{
			return;
		}
		int num = pitch + (dat54Sound.Header?.Pitch ?? 0);
		double num2 = vol + (double)(dat54Sound.Header?.Volume ?? 0) / 100.0;
		if (!(dat54Sound is Dat54SimpleSound ss))
		{
			MetaHash[] array;
			if (!(dat54Sound is Dat54RandomizedSound dat54RandomizedSound))
			{
				if (dat54Sound is Dat54MultitrackSound)
				{
					MetaHash[] obj = dat54Sound.GetSoundHashes() ?? Array.Empty<MetaHash>();
					List<(string, int, uint, int, double, List<GunSoundWaveKey>)> list = new List<(string, int, uint, int, double, List<GunSoundWaveKey>)>();
					array = obj;
					for (int i = 0; i < array.Length; i++)
					{
						MetaHash metaHash = array[i];
						if (index.Sounds.TryGetValue(metaHash.Hash, out var value2) && value2.Data is Dat54SimpleSound dat54SimpleSound)
						{
							if (!seen.Add(metaHash.Hash))
							{
								continue;
							}
							GunSoundWaveKey? gunSoundWaveKey = Key(index, dat54SimpleSound);
							if (gunSoundWaveKey.HasValue)
							{
								GunSoundWaveKey valueOrDefault = gunSoundWaveKey.GetValueOrDefault();
								string sig = HeaderSig(dat54SimpleSound.Header);
								int ms = LeafMs(structure, valueOrDefault);
								if (ms == 0 && structure != r)
								{
									ms = LeafMs(r, valueOrDefault);
								}
								int num3 = list.FindIndex(((string Sig, int Ms, uint First, int Pitch, double Vol, List<GunSoundWaveKey> Keys) g) => g.Sig == sig && Math.Abs(g.Ms - ms) <= 10);
								if (num3 >= 0)
								{
									list[num3].Item6.Add(valueOrDefault);
									continue;
								}
								list.Add((sig, ms, metaHash.Hash, num + (dat54SimpleSound.Header?.Pitch ?? 0), num2 + (double)(dat54SimpleSound.Header?.Volume ?? 0) / 100.0, new List<GunSoundWaveKey> { valueOrDefault }));
							}
						}
						else
						{
							Collect(index, r, structure, metaHash.Hash, part, num, num2, layers, depth + 1, seen);
						}
					}
					{
						foreach (var item in list)
						{
							Add(layers, r, part, item.Item3, item.Item4, item.Item5, new List<List<GunSoundWaveKey>> { item.Item6 });
						}
						return;
					}
				}
				array = dat54Sound.GetSoundHashes() ?? Array.Empty<MetaHash>();
				foreach (MetaHash metaHash2 in array)
				{
					Collect(index, r, structure, metaHash2.Hash, part, num, num2, layers, depth + 1, seen);
				}
				return;
			}
			List<List<GunSoundWaveKey>> list2 = new List<List<GunSoundWaveKey>>();
			int num4 = int.MinValue;
			double num5 = 0.0;
			array = dat54RandomizedSound.ChildSoundsHashes ?? Array.Empty<MetaHash>();
			foreach (MetaHash metaHash3 in array)
			{
				List<(GunSoundWaveKey, int, double)> list3 = new List<(GunSoundWaveKey, int, double)>();
				Leaves(index, metaHash3.Hash, 0, 0.0, list3, 0, new HashSet<uint>());
				if (list3.Count != 0)
				{
					list2.Add(list3.Select(((GunSoundWaveKey Key, int Pitch, double Vol) x) => x.Key).Distinct().ToList());
					if (num4 == int.MinValue)
					{
						num4 = list3[0].Item2;
						num5 = list3[0].Item3;
					}
				}
			}
			if (list2.Count > 0)
			{
				Add(layers, r, part, h, num + ((num4 != int.MinValue) ? num4 : 0), num2 + num5, list2);
			}
		}
		else
		{
			GunSoundWaveKey? gunSoundWaveKey = Key(index, ss);
			if (gunSoundWaveKey.HasValue)
			{
				GunSoundWaveKey valueOrDefault2 = gunSoundWaveKey.GetValueOrDefault();
				Add(layers, r, part, h, num, num2, new List<List<GunSoundWaveKey>>
				{
					new List<GunSoundWaveKey> { valueOrDefault2 }
				});
			}
		}
	}

	private static void Leaves(GunSoundGameIndex index, uint h, int pitch, double vol, List<(GunSoundWaveKey, int, double)> res, int depth, HashSet<uint> seen)
	{
		if (h == 0 || h == 3817852694u || depth > 24 || !seen.Add(h) || !index.Sounds.TryGetValue(h, out var value) || !(value.Data is Dat54Sound dat54Sound))
		{
			return;
		}
		int num = pitch + (dat54Sound.Header?.Pitch ?? 0);
		double num2 = vol + (double)(dat54Sound.Header?.Volume ?? 0) / 100.0;
		if (dat54Sound is Dat54SimpleSound ss)
		{
			GunSoundWaveKey? gunSoundWaveKey = Key(index, ss);
			if (gunSoundWaveKey.HasValue)
			{
				GunSoundWaveKey valueOrDefault = gunSoundWaveKey.GetValueOrDefault();
				res.Add((valueOrDefault, num, num2));
			}
		}
		else
		{
			MetaHash[] array = dat54Sound.GetSoundHashes() ?? Array.Empty<MetaHash>();
			foreach (MetaHash metaHash in array)
			{
				Leaves(index, metaHash.Hash, num, num2, res, depth + 1, seen);
			}
		}
	}

	private static void Add(List<GunSoundLayer> layers, GunSoundRenderer r, string part, uint node, int pitch, double vol, List<List<GunSoundWaveKey>> vars)
	{
		HashSet<GunSoundWaveKey> set = vars.SelectMany((List<GunSoundWaveKey> x) => x).ToHashSet();
		if (!layers.Any((GunSoundLayer l) => l.Part == part && l.Waves.ToHashSet().SetEquals(set)))
		{
			layers.Add(new GunSoundLayer
			{
				Id = $"{part}:{node:X8}",
				Node = node,
				Part = part,
				PathPitchCents = pitch,
				PathVolumeDb = vol,
				DurationMs = LeafMs(r, vars[0][0]),
				SampleRate = set.Min((GunSoundWaveKey k) => r.GetLeaf(k.Container, k.StreamId)?.SampleRate ?? 0)
			});
			layers[layers.Count - 1].Variations.AddRange(vars);
		}
	}

	private static GunSoundWaveKey? Key(GunSoundGameIndex index, Dat54SimpleSound ss)
	{
		string text = index.ContainerName(ss.ContainerName.Hash);
		if (text != null)
		{
			return new GunSoundWaveKey(text.ToLowerInvariant(), ss.FileName.Hash & 0x1FFFFFFF);
		}
		return null;
	}

	private static int LeafMs(GunSoundRenderer r, GunSoundWaveKey k)
	{
		GunSoundLeafWave leaf = r.GetLeaf(k.Container, k.StreamId);
		if (!(leaf == null) && leaf.SampleRate > 0)
		{
			return (int)Math.Round((double)(leaf.Pcm.Length / 2) * 1000.0 / (double)leaf.SampleRate);
		}
		return 0;
	}

	private static string HeaderSig(RelSoundHeader? h)
	{
		if (h != null)
		{
			return $"{h.Volume}|{h.Pitch}|{h.LPFCutoff}|{h.HPFCutoff}|{h.StartOffset}|{h.PreDelay}|{h.AttackTime}";
		}
		return "-";
	}

	private static double Energy(float[]? x)
	{
		if (x == null)
		{
			return 0.0;
		}
		double num = 0.0;
		foreach (float num2 in x)
		{
			num += (double)num2 * (double)num2;
		}
		return num;
	}

	public static Dictionary<GunSoundWaveKey, WavPcm> MainReplacements(GunSoundShotAnalysis a, WavPcm sound, GunSoundRenderer r, bool compensatePitch = true, bool matchLevel = true)
	{
		Dictionary<GunSoundWaveKey, WavPcm> dictionary = new Dictionary<GunSoundWaveKey, WavPcm>();
		foreach (GunSoundLayer item in a.Main)
		{
			foreach (var (key, value) in LayerReplacements(item, sound, r, compensatePitch, matchLevel))
			{
				dictionary[key] = value;
			}
		}
		return dictionary;
	}

	public static Dictionary<GunSoundWaveKey, WavPcm> LayerReplacements(GunSoundLayer l, WavPcm sound, GunSoundRenderer r, bool compensatePitch = true, bool matchLevel = true)
	{
		Dictionary<GunSoundWaveKey, WavPcm> dictionary = new Dictionary<GunSoundWaveKey, WavPcm>();
		if (sound.IsEmpty)
		{
			return dictionary;
		}
		WavPcm wavPcm = (compensatePitch ? ShiftCents(sound, -l.PathPitchCents) : sound);
		if (matchLevel)
		{
			int num = l.Variations[0].Distinct().Count();
			wavPcm = MatchLevel(wavPcm, VanillaPunchDb(l, r), (num > 1) ? (20.0 * Math.Log10(num)) : 0.0);
		}
		foreach (GunSoundWaveKey wave in l.Waves)
		{
			dictionary[wave] = wavPcm;
		}
		return dictionary;
	}

	private static double? VanillaPunchDb(GunSoundLayer l, GunSoundRenderer r)
	{
		float[] array = null;
		int num = 0;
		foreach (GunSoundWaveKey item in l.Variations[0].Distinct())
		{
			GunSoundLeafWave leaf = r.GetLeaf(item.Container, item.StreamId);
			if (leaf == null || leaf.Pcm.Length < 2)
			{
				continue;
			}
			float[] array2 = WavPcm.FromPcmBytes(leaf.SampleRate, leaf.Pcm).ToFloat();
			if (num == 0)
			{
				num = leaf.SampleRate;
			}
			else if (leaf.SampleRate != num)
			{
				array2 = WavPcm.ResampleFloat(array2, leaf.SampleRate, num);
			}
			if (array == null)
			{
				array = array2;
				continue;
			}
			if (array2.Length > array.Length)
			{
				Array.Resize(ref array, array2.Length);
			}
			for (int i = 0; i < array2.Length; i++)
			{
				array[i] += array2[i];
			}
		}
		if (array == null || (long)array.Length * 1000L / num < 30)
		{
			return null;
		}
		double num2 = PunchDb(array, num);
		if (!double.IsInfinity(num2) && !(num2 < -45.0))
		{
			return num2;
		}
		return null;
	}

	public static WavPcm ShiftCents(WavPcm w, double cents)
	{
		if (Math.Abs(cents) < 3.0 || w.IsEmpty)
		{
			return w;
		}
		cents = Math.Clamp(cents, -2400.0, 2400.0);
		int srcRate = (int)Math.Round((double)w.SampleRate * Math.Pow(2.0, cents / 1200.0));
		return WavPcm.FromFloat(w.SampleRate, WavPcm.ResampleFloat(w.ToFloat(), srcRate, w.SampleRate));
	}

	public static double PunchDb(WavPcm w)
	{
		if (!w.IsEmpty)
		{
			return PunchDb(w.ToFloat(), w.SampleRate);
		}
		return double.NegativeInfinity;
	}

	public static double PunchDb(float[] x, int rate)
	{
		if (x.Length == 0)
		{
			return double.NegativeInfinity;
		}
		int num = Math.Max(1, rate / 20);
		double num2 = 0.0;
		double num3 = 0.0;
		for (int i = 0; i < x.Length; i++)
		{
			num3 += (double)x[i] * (double)x[i];
			if (i >= num)
			{
				num3 -= (double)x[i - num] * (double)x[i - num];
			}
			if (num3 > num2)
			{
				num2 = num3;
			}
		}
		double num4 = Math.Sqrt(num2 / (double)Math.Min(num, x.Length));
		if (!(num4 <= 1E-09))
		{
			return 20.0 * Math.Log10(num4);
		}
		return double.NegativeInfinity;
	}

	public static WavPcm MatchLevel(WavPcm w, double? targetDb, double sumDb = 0.0)
	{
		double num = PunchDb(w);
		double num2;
		if (targetDb.HasValue)
		{
			double valueOrDefault = targetDb.GetValueOrDefault();
			if (!double.IsInfinity(num))
			{
				num2 = valueOrDefault - (num + sumDb);
				goto IL_0037;
			}
		}
		num2 = -1.0 - w.PeakDb;
		goto IL_0037;
		IL_0037:
		double val = num2;
		val = Math.Min(val, -0.3 - w.PeakDb);
		if (Math.Abs(val) < 0.05)
		{
			return w;
		}
		float num3 = (float)Math.Pow(10.0, val / 20.0);
		float[] array = w.ToFloat();
		for (int i = 0; i < array.Length; i++)
		{
			array[i] *= num3;
		}
		return WavPcm.FromFloat(w.SampleRate, array);
	}
}
