using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundSlotIndex
{
	private readonly record struct Ctx(string Weapon, string Field, string Category, string Part, uint Group);

	public const string PlayerCategory = "player";

	public const string OtherCategory = "other";

	public static readonly string[] ShotFields = new string[7] { "FireSound", "AutoSound", "SuppressedFireSound", "ReportSound", "EchoSound", "SuppressedEchoSound", "InteriorShotSound" };

	private readonly GunSoundGameIndex _index;

	public Dictionary<string, GunSoundSlot> Slots { get; } = new Dictionary<string, GunSoundSlot>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<GunSoundWaveKey, List<GunSoundSlotUse>> ByWave { get; } = new Dictionary<GunSoundWaveKey, List<GunSoundSlotUse>>();

	public Dictionary<GunSoundWaveKey, string> SlotOfWave { get; } = new Dictionary<GunSoundWaveKey, string>();

	public List<string> Warnings { get; } = new List<string>();

	private GunSoundSlotIndex(GunSoundGameIndex index)
	{
		_index = index;
	}

	public static GunSoundSlotIndex Build(GunSoundGameIndex index, IEnumerable<(string Weapon, string AudioItem)> guns, IReadOnlyCollection<string>? fields = null, Action<string>? log = null)
	{
		GunSoundSlotIndex gunSoundSlotIndex = new GunSoundSlotIndex(index);
		List<PropertyInfo> list = (from p in typeof(Dat151WeaponSettings).GetProperties()
			where p.PropertyType == typeof(MetaHash) && (fields ?? ShotFields).Contains(p.Name)
			select p).ToList();
		foreach (var (text, text2) in guns)
		{
			if (string.IsNullOrEmpty(text2))
			{
				continue;
			}
			if (!index.Game.TryGetValue(GunSoundGameIndex.Hash(text2), out var value) || !(value.Data is Dat151ItemAudioSettings dat151ItemAudioSettings))
			{
				gunSoundSlotIndex.Warnings.Add(text + ": нет " + text2 + " в dat151");
				continue;
			}
			Dat151ItemAudioSettingsItem[] array = dat151ItemAudioSettings.Weapons ?? Array.Empty<Dat151ItemAudioSettingsItem>();
			for (int num = 0; num < array.Length; num++)
			{
				Dat151ItemAudioSettingsItem dat151ItemAudioSettingsItem = array[num];
				Dat151WeaponSettings weaponSettings = index.GetWeaponSettings(dat151ItemAudioSettingsItem.Weapon.Hash);
				if (weaponSettings == null)
				{
					continue;
				}
				string category = ((dat151ItemAudioSettingsItem.Category.Hash == 1862763509) ? "player" : "other");
				foreach (PropertyInfo item in list)
				{
					uint hash = ((MetaHash)item.GetValue(weaponSettings)).Hash;
					if (hash != 0 && hash != 3817852694u)
					{
						gunSoundSlotIndex.Walk(hash, new Ctx(text, item.Name, category, "single", 0u), 0, new HashSet<uint>());
					}
				}
			}
		}
		log?.Invoke($"слоты звука: {gunSoundSlotIndex.Slots.Count}, волн {gunSoundSlotIndex.ByWave.Count}, стволов {guns.Count()}");
		return gunSoundSlotIndex;
	}

	public static GunSoundSlotIndex Build(GunSoundGameIndex index, GunSoundTargets targets, IReadOnlyCollection<string>? fields = null, Action<string>? log = null)
	{
		return Build(index, targets.Weapons.Select((KeyValuePair<string, GunSoundWeaponTarget> kv) => (Key: kv.Key, AudioItem: kv.Value.AudioItem)), fields, log);
	}

	public IEnumerable<GunSoundSlot> ForWeapon(string weapon)
	{
		return Slots.Values.Where((GunSoundSlot s) => s.UsedBy.Any((GunSoundSlotUse u) => string.Equals(u.Weapon, weapon, StringComparison.OrdinalIgnoreCase)));
	}

	public IEnumerable<GunSoundSlot> ForWeapon(string weapon, string kind, string category = "player")
	{
		return from s in ForWeapon(weapon)
			where s.UsedBy.Any((GunSoundSlotUse u) => string.Equals(u.Weapon, weapon, StringComparison.OrdinalIgnoreCase) && u.Category == category && GunSoundSlotKinds.OfField(u.Field) == kind)
			select s;
	}

	public IReadOnlyList<string> WeaponsOf(GunSoundWaveKey wave)
	{
		if (!ByWave.TryGetValue(wave, out List<GunSoundSlotUse> value))
		{
			return Array.Empty<string>();
		}
		return value.Select((GunSoundSlotUse u) => u.Weapon).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	private void Walk(uint h, Ctx ctx, int depth, HashSet<uint> seen)
	{
		if (h == 0 || h == 3817852694u || depth > 32 || !seen.Add(h) || !_index.Sounds.TryGetValue(h, out var value))
		{
			return;
		}
		RelData data = value.Data;
		if (!(data is Dat54SimpleSound ss))
		{
			if (!(data is Dat54RetriggeredOverlappedSound dat54RetriggeredOverlappedSound))
			{
				if (data is Dat54RandomizedSound dat54RandomizedSound)
				{
					MetaHash[] array = dat54RandomizedSound.ChildSoundsHashes ?? Array.Empty<MetaHash>();
					foreach (MetaHash metaHash in array)
					{
						Walk(metaHash.Hash, ctx with
						{
							Group = h
						}, depth + 1, new HashSet<uint>(seen));
					}
				}
				else
				{
					MetaHash[] array = value.Data.GetSoundHashes() ?? Array.Empty<MetaHash>();
					foreach (MetaHash metaHash2 in array)
					{
						Walk(metaHash2.Hash, ctx, depth + 1, new HashSet<uint>(seen));
					}
				}
			}
			else
			{
				Walk(dat54RetriggeredOverlappedSound.StartSound.Hash, ctx with
				{
					Part = "start"
				}, depth + 1, new HashSet<uint>(seen));
				Walk(dat54RetriggeredOverlappedSound.RetriggerSound.Hash, ctx with
				{
					Part = "retrigger"
				}, depth + 1, new HashSet<uint>(seen));
				Walk(dat54RetriggeredOverlappedSound.StopSound.Hash, ctx with
				{
					Part = "release"
				}, depth + 1, new HashSet<uint>(seen));
			}
		}
		else
		{
			AddLeaf(h, ss, ctx);
		}
	}

	private void AddLeaf(uint leafHash, Dat54SimpleSound ss, Ctx ctx)
	{
		string text = _index.ContainerName(ss.ContainerName.Hash);
		if (text != null)
		{
			GunSoundWaveKey key = new GunSoundWaveKey(text.ToLowerInvariant(), ss.FileName.Hash & 0x1FFFFFFF);
			GunSoundSlotUse item = new GunSoundSlotUse(ctx.Weapon, ctx.Field, ctx.Category, ctx.Part);
			if (!ByWave.TryGetValue(key, out List<GunSoundSlotUse> value))
			{
				value = (ByWave[key] = new List<GunSoundSlotUse>());
			}
			if (!value.Contains(item))
			{
				value.Add(item);
			}
			uint num = ((ctx.Group != 0) ? ctx.Group : leafHash);
			string text2 = $"{key.Container}@{num:X8}";
			if (SlotOfWave.TryGetValue(key, out string value2) && value2 != text2)
			{
				text2 = value2;
			}
			if (!Slots.TryGetValue(text2, out GunSoundSlot value3))
			{
				Dictionary<string, GunSoundSlot> slots = Slots;
				string key2 = text2;
				GunSoundSlot gunSoundSlot = new GunSoundSlot
				{
					Id = text2,
					Container = key.Container,
					GroupHash = num
				};
				value3 = gunSoundSlot;
				slots[key2] = gunSoundSlot;
			}
			if (!value3.Variations.Contains(key.StreamId))
			{
				value3.Variations.Add(key.StreamId);
			}
			if (!value3.UsedBy.Contains(item))
			{
				value3.UsedBy.Add(item);
			}
			SlotOfWave[key] = text2;
		}
	}
}
