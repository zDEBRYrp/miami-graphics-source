using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundSfxPlanner
{
	public const double FallbackShare = 0.5;

	public static readonly string[] TailFields = new string[4] { "EchoSound", "ReportSound", "InteriorShotSound", "SuppressedEchoSound" };

	public static GunSoundSfxPlan Build(GunSoundGameIndex index, GunSoundTargets targets, GunSoundSlotIndex slots, IReadOnlyList<GunSoundSfxChoice> choices, IReadOnlyCollection<string>? tailNone = null, Func<string, string>? name = null, GunSoundRenderer? renderer = null, Func<string, string, GunSoundShotAnalysis?>? analyze = null, GunSoundRenderer? structure = null)
	{
		if (name == null)
		{
			name = (string k) => k;
		}
		GunSoundSfxPlan gunSoundSfxPlan = new GunSoundSfxPlan();
		GunSoundRenderer r = renderer ?? new GunSoundRenderer(index);
		if (analyze == null)
		{
			analyze = (string w, string m) => GunSoundShotLayers.Analyze(index, w, m, targets, r, slots, structure);
		}
		Dictionary<GunSoundWaveKey, string> owner = new Dictionary<GunSoundWaveKey, string>();
		Dictionary<string, WavPcm> soundOf = new Dictionary<string, WavPcm>();
		HashSet<string> hashSet = choices.Select((GunSoundSfxChoice gunSoundSfxChoice) => gunSoundSfxChoice.Weapon).ToHashSet(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet2 = new HashSet<string>();
		foreach (GunSoundSfxChoice item in Order(choices))
		{
			GunSoundSfxChoice c = item;
			GunSoundShotAnalysis gunSoundShotAnalysis = analyze(c.Weapon, c.Mode);
			if (gunSoundShotAnalysis == null)
			{
				List<string> warnings = gunSoundSfxPlan.Warnings;
				string text = MissingGameArchive(index, targets, c.Weapon);
				warnings.Add((text != null) ? Loc.T("warn.gunSounds.gameArchiveMissingSkipped", ("gun", name(c.Weapon)), ("mode", ModeText(c.Mode)), ("archive", text)) : Loc.T("warn.gunSounds.noSuchSoundSkipped", ("gun", name(c.Weapon)), ("mode", ModeText(c.Mode))));
				gunSoundSfxPlan.Missed.Add((c.Weapon, c.Mode));
				continue;
			}
			string me = c.Weapon + "/" + c.Mode;
			soundOf[me] = c.Sound;
			int num = 0;
			List<string> list = new List<string>();
			List<string> list2 = new List<string>();
			foreach (string item2 in gunSoundShotAnalysis.Parts.ToList())
			{
				List<GunSoundLayer> list3 = gunSoundShotAnalysis.Ranked(item2).ToList();
				if (list3.Count == 0)
				{
					continue;
				}
				GunSoundLayer layer = list3[0];
				string text2 = BusyBy(layer);
				if (text2 != null)
				{
					GunSoundLayer gunSoundLayer = list3.Skip(1).FirstOrDefault((GunSoundLayer l) => l.Share >= 0.5 * layer.Share && BusyBy(l) == null);
					if (gunSoundLayer != null)
					{
						list2.Add(text2);
						layer = gunSoundLayer;
					}
					else
					{
						list.Add(text2);
					}
				}
				foreach (var (gunSoundWaveKey2, value) in GunSoundShotLayers.LayerReplacements(layer, c.Sound, r))
				{
					if (owner.TryGetValue(gunSoundWaveKey2, out string value2) && value2 != me)
					{
						if (Same(value2))
						{
							num++;
						}
						continue;
					}
					owner[gunSoundWaveKey2] = me;
					gunSoundSfxPlan.Waves[gunSoundWaveKey2] = value;
					num++;
					foreach (string item3 in slots.WeaponsOf(gunSoundWaveKey2))
					{
						if (!hashSet.Contains(item3))
						{
							gunSoundSfxPlan.AlsoChanged.Add(item3);
						}
					}
				}
			}
			foreach (string item4 in list.Distinct())
			{
				if (hashSet2.Add(me + ">" + item4))
				{
					gunSoundSfxPlan.Warnings.Add(Loc.T("warn.gunSounds.sharedWithGun", ("gun", name(c.Weapon)), ("mode", ModeText(c.Mode)), ("other", Other(item4))));
				}
			}
			foreach (string item5 in list2.Distinct().Except(list))
			{
				if (hashSet2.Add(me + ">" + item5))
				{
					gunSoundSfxPlan.Warnings.Add(Loc.T("warn.gunSounds.sharedMainFallback", ("gun", name(c.Weapon)), ("mode", ModeText(c.Mode)), ("other", Other(item5))));
				}
			}
			if (num == 0)
			{
				gunSoundSfxPlan.Missed.Add((c.Weapon, c.Mode));
			}
			else if (!gunSoundSfxPlan.Guns.Contains(c.Weapon, StringComparer.OrdinalIgnoreCase))
			{
				gunSoundSfxPlan.Guns.Add(c.Weapon);
			}
			string? BusyBy(GunSoundLayer l)
			{
				return l.Waves.Select((GunSoundWaveKey k) => (!owner.TryGetValue(k, out string value3) || !(value3 != me) || Same(value3)) ? null : value3).FirstOrDefault((string x) => x != null);
			}
			string Other(string who)
			{
				string[] array = who.Split('/');
				if (!string.Equals(array[0], c.Weapon, StringComparison.OrdinalIgnoreCase))
				{
					return name(array[0]);
				}
				return name(array[0]) + ", " + ModeText(array[1]);
			}
			bool Same(string who)
			{
				return SameSound(soundOf[who], c.Sound);
			}
		}
		if (tailNone != null && tailNone.Count > 0)
		{
			SilenceTails(index, targets, slots, tailNone, gunSoundSfxPlan, owner, name);
		}
		return gunSoundSfxPlan;
	}

	private static void SilenceTails(GunSoundGameIndex index, GunSoundTargets targets, GunSoundSlotIndex slots, IReadOnlyCollection<string> tailNone, GunSoundSfxPlan plan, Dictionary<GunSoundWaveKey, string> owner, Func<string, string> name)
	{
		HashSet<string> none = tailNone.ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (string item in none)
		{
			GunSoundWeaponTarget gunSoundWeaponTarget = targets.TryGet(item);
			if (gunSoundWeaponTarget == null)
			{
				continue;
			}
			Dat151WeaponSettings weaponSettings = index.GetWeaponSettings(gunSoundWeaponTarget.SettingsHashValue);
			SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
			int num = 0;
			string[] tailFields = TailFields;
			foreach (string text in tailFields)
			{
				uint num2 = ((weaponSettings != null) ? GunSoundRenderer.FieldOf(weaponSettings, text) : gunSoundWeaponTarget.Field(text));
				if (num2 == 0 || num2 == 3817852694u)
				{
					continue;
				}
				foreach (GunSoundLeaf item2 in index.Leaves(num2))
				{
					if (item2.Container == null)
					{
						continue;
					}
					GunSoundWaveKey gunSoundWaveKey = new GunSoundWaveKey(item2.Container.ToLowerInvariant(), item2.StreamId);
					if (owner.ContainsKey(gunSoundWaveKey))
					{
						continue;
					}
					List<string> list = (from x in slots.ByWave.TryGetValue(gunSoundWaveKey, out List<GunSoundSlotUse> value) ? value : new List<GunSoundSlotUse>()
						where !none.Contains(x.Weapon) || !Enumerable.Contains(TailFields, x.Field)
						select x.Weapon).ToList();
					if (list.Count > 0)
					{
						foreach (string item3 in list)
						{
							sortedSet.Add(item3);
						}
					}
					else
					{
						plan.Waves[gunSoundWaveKey] = GunSoundShotLayers.Silence();
						plan.Silenced.Add(gunSoundWaveKey);
						num++;
					}
				}
			}
			if (sortedSet.Count > 0)
			{
				plan.Warnings.Add(Loc.T((num > 0) ? "warn.gunSounds.sharedTailOwnSilenced" : "warn.gunSounds.sharedTailKept", ("gun", name(item)), ("guns", string.Join(", ", sortedSet.Take(4).Select(name)) + ((sortedSet.Count > 4) ? "…" : ""))));
			}
			if (num > 0 && !plan.Guns.Contains(item, StringComparer.OrdinalIgnoreCase))
			{
				plan.Guns.Add(item);
			}
		}
	}

	internal static IEnumerable<GunSoundSfxChoice> Order(IEnumerable<GunSoundSfxChoice> choices)
	{
		return choices.OrderBy((GunSoundSfxChoice c) => c.Weapon, StringComparer.OrdinalIgnoreCase).ThenBy((GunSoundSfxChoice c) => (c.Mode == "suppressed") ? 1 : 0);
	}

	internal static bool SameSound(WavPcm a, WavPcm b)
	{
		if (a != b)
		{
			if (a.SampleRate == b.SampleRate)
			{
				return a.Samples.AsSpan().SequenceEqual(b.Samples);
			}
			return false;
		}
		return true;
	}

	internal static string? MissingGameArchive(GunSoundGameIndex index, GunSoundTargets targets, string weapon)
	{
		GunSoundWeaponTarget gunSoundWeaponTarget = targets.TryGet(weapon);
		GunSoundBankLocation gunSoundBankLocation = gunSoundWeaponTarget?.PlayerBankSource;
		if (gunSoundBankLocation == null || string.IsNullOrWhiteSpace(gunSoundBankLocation.Archive))
		{
			return null;
		}
		if (!string.IsNullOrEmpty(gunSoundWeaponTarget.PlayerBank) && index.Containers.ContainsKey(gunSoundWeaponTarget.PlayerBank))
		{
			return null;
		}
		try
		{
			return File.Exists(Path.Combine(index.GtaRoot, gunSoundBankLocation.Archive.Replace('/', Path.DirectorySeparatorChar))) ? null : gunSoundBankLocation.Archive.Replace('\\', '/');
		}
		catch
		{
			return null;
		}
	}

	private static string ModeText(string mode)
	{
		return Loc.T((mode == "suppressed") ? "misc.gunSoundModeSuppressed" : "misc.gunSoundModeNormal");
	}
}
