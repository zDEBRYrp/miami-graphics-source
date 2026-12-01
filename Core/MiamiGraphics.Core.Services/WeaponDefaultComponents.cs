using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public static class WeaponDefaultComponents
{
	public sealed record Component(string Name, bool Default);

	public sealed record Point(string Bone, string Kind, IReadOnlyList<Component> Components)
	{
		public string? Current => Components.FirstOrDefault((Component c) => c.Default)?.Name;
	}

	public sealed class Wishes
	{
		public Dictionary<string, Dictionary<string, string>> Weapons { get; set; } = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

		public Dictionary<string, string> Before { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
	}

	public const string KindScope = "scope";

	public const string KindSupp = "supp";

	public const string KindFlash = "flash";

	public const string KindGrip = "grip";

	public static readonly IReadOnlyDictionary<string, (string Weapon, string Meta)> Table = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase)
	{
		["w_ar_advancedrifle"] = ("WEAPON_ADVANCEDRIFLE", "common/data/ai/weapons.meta"),
		["w_ar_assaultrifle"] = ("WEAPON_ASSAULTRIFLE", "common/data/ai/weapons.meta"),
		["w_ar_bullpuprifle"] = ("WEAPON_BULLPUPRIFLE", "dlc_patch/mpbusiness2/common/data/ai/weaponbullpuprifle.meta"),
		["w_ar_carbinerifle"] = ("WEAPON_CARBINERIFLE", "common/data/ai/weapons.meta"),
		["w_ar_specialcarbine"] = ("WEAPON_SPECIALCARBINE", "dlc_patch/mpbusiness/common/data/ai/weaponspecialcarbine.meta"),
		["w_mg_combatmg"] = ("WEAPON_COMBATMG", "common/data/ai/weapons.meta"),
		["w_mg_combatmgmk2"] = ("WEAPON_COMBATMG_MK2", "dlc_patch/mpgunrunning/common/data/ai/weapons_combatmg_mk2.meta"),
		["w_mg_mg"] = ("WEAPON_MG", "common/data/ai/weapons.meta"),
		["w_pi_appistol"] = ("WEAPON_APPISTOL", "common/data/ai/weapons.meta"),
		["w_pi_combatpistol"] = ("WEAPON_COMBATPISTOL", "common/data/ai/weapons.meta"),
		["w_pi_heavypistol"] = ("WEAPON_HEAVYPISTOL", "dlc_patch/mpbusiness/common/data/ai/weaponheavypistol.meta"),
		["w_pi_pistol"] = ("WEAPON_PISTOL", "common/data/ai/weapons.meta"),
		["w_pi_pistol50"] = ("WEAPON_PISTOL50", "common/data/ai/weapons.meta"),
		["w_pi_pistolmk2"] = ("WEAPON_PISTOL_MK2", "dlc_patch/mpgunrunning/common/data/ai/weapons_pistol_mk2.meta"),
		["w_pi_revolvermk2"] = ("WEAPON_REVOLVER_MK2", "dlc_patch/mpchristmas2017/common/data/ai/weapons_revolver_mk2.meta"),
		["w_pi_vintage_pistol"] = ("WEAPON_VINTAGEPISTOL", "dlc_patch/mphipster/common/data/ai/weaponvintagepistol.meta"),
		["w_sb_assaultsmg"] = ("WEAPON_ASSAULTSMG", "common/data/ai/weapons.meta"),
		["w_sb_compactsmg"] = ("WEAPON_MACHINEPISTOL", "dlc_patch/mplowrider/common/data/ai/weaponmachinepistol.meta"),
		["w_sb_microsmg"] = ("WEAPON_MICROSMG", "common/data/ai/weapons.meta"),
		["w_sb_pdw"] = ("WEAPON_COMBATPDW", "dlc_patch/mpluxe/common/data/ai/weaponcombatpdw.meta"),
		["w_sb_smg"] = ("WEAPON_SMG", "common/data/ai/weapons.meta"),
		["w_sg_assaultshotgun"] = ("WEAPON_ASSAULTSHOTGUN", "common/data/ai/weapons.meta"),
		["w_sg_bullpupshotgun"] = ("WEAPON_BULLPUPSHOTGUN", "common/data/ai/weapons.meta"),
		["w_sg_heavyshotgun"] = ("WEAPON_HEAVYSHOTGUN", "dlc_patch/mplts/common/data/ai/weaponheavyshotgun.meta"),
		["w_sg_pumpshotgun"] = ("WEAPON_PUMPSHOTGUN", "common/data/ai/weapons.meta"),
		["w_sr_heavysniper"] = ("WEAPON_HEAVYSNIPER", "common/data/ai/weapons.meta"),
		["w_sr_heavysnipermk2"] = ("WEAPON_HEAVYSNIPER_MK2", "dlc_patch/mpgunrunning/common/data/ai/weapons_heavysniper_mk2.meta"),
		["w_sr_marksmanrifle"] = ("WEAPON_MARKSMANRIFLE", "dlc_patch/mplts/common/data/ai/weaponmarksmanrifle.meta"),
		["w_sr_sniperrifle"] = ("WEAPON_SNIPERRIFLE", "common/data/ai/weapons.meta")
	};

	private static readonly Regex BoneRx = new Regex("^[WA]AP(Scop|Supp|Flsh|Grip)", RegexOptions.Compiled);

	private static readonly Regex WeaponItem = new Regex("<Item\\s+type=\"CWeaponInfo\"\\s*>", RegexOptions.Compiled);

	private static readonly Regex PointRx = new Regex("<AttachBone>\\s*([^<\\s]+)\\s*</AttachBone>\\s*<Components>(.*?)</Components>", RegexOptions.Compiled | RegexOptions.Singleline);

	private static readonly Regex ComponentRx = new Regex("(<Name>\\s*([^<\\s]+)\\s*</Name>\\s*<Default\\s+value=\")(true|false)(\"\\s*/>)", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

	private static readonly object Gate = new object();

	private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNameCaseInsensitive = true
	};

	public static string StateDir => AppDataRoot.BackupDir("weapon_defaults");

	private static string WishesPath => Path.Combine(StateDir, "wishes.json");

	public static string? KindOf(string bone)
	{
		Match match = BoneRx.Match(bone ?? "");
		if (!match.Success)
		{
			return null;
		}
		return match.Groups[1].Value switch
		{
			"Scop" => "scope", 
			"Supp" => "supp", 
			"Flsh" => "flash", 
			_ => "grip", 
		};
	}

	private static (int Start, int End)? AttachPointsRange(string text, string weapon)
	{
		List<int> list = (from m in WeaponItem.Matches(text)
			select m.Index).ToList();
		for (int num = 0; num < list.Count; num++)
		{
			int num2 = list[num];
			int num3 = ((num + 1 < list.Count) ? list[num + 1] : text.Length);
			int num4 = text.IndexOf("<Name>", num2, num3 - num2, StringComparison.Ordinal);
			if (num4 < 0)
			{
				continue;
			}
			int num5 = text.IndexOf("</Name>", num4, num3 - num4, StringComparison.Ordinal);
			if (num5 >= 0 && text.Substring(num4 + 6, num5 - num4 - 6).Trim().Equals(weapon, StringComparison.OrdinalIgnoreCase))
			{
				int num6 = text.IndexOf("<AttachPoints>", num5, num3 - num5, StringComparison.Ordinal);
				if (num6 < 0)
				{
					return null;
				}
				int num7 = text.IndexOf("</AttachPoints>", num6, num3 - num6, StringComparison.Ordinal);
				if (num7 >= 0)
				{
					return (num6, num7);
				}
				return null;
			}
		}
		return null;
	}

	public static IReadOnlyList<Point>? ParsePoints(string metaText, string weapon)
	{
		(int, int)? tuple = AttachPointsRange(metaText, weapon);
		if (!tuple.HasValue)
		{
			return null;
		}
		string input = metaText.Substring(tuple.Value.Item1, tuple.Value.Item2 - tuple.Value.Item1);
		List<Point> list = new List<Point>();
		foreach (Match item in PointRx.Matches(input))
		{
			string text = KindOf(item.Groups[1].Value);
			if (text != null)
			{
				List<Component> list2 = (from c in ComponentRx.Matches(item.Groups[2].Value)
					select new Component(c.Groups[2].Value, c.Groups[3].Value.Equals("true", StringComparison.OrdinalIgnoreCase))).ToList();
				if (list2.Count > 0)
				{
					list.Add(new Point(item.Groups[1].Value, text, list2));
				}
			}
		}
		return list;
	}

	public static string? SetDefault(string metaText, string weapon, string bone, string? component)
	{
		(int, int)? tuple = AttachPointsRange(metaText, weapon);
		if (!tuple.HasValue)
		{
			return null;
		}
		(int, int) value = tuple.Value;
		int item = value.Item1;
		int item2 = value.Item2;
		string input = metaText.Substring(item, item2 - item);
		foreach (Match item3 in PointRx.Matches(input))
		{
			if (item3.Groups[1].Value.Equals(bone, StringComparison.OrdinalIgnoreCase))
			{
				Group obj = item3.Groups[2];
				if (component != null && !ComponentRx.Matches(obj.Value).Any((Match c) => c.Groups[2].Value.Equals(component, StringComparison.OrdinalIgnoreCase)))
				{
					return null;
				}
				string text = ComponentRx.Replace(obj.Value, (Match c) =>
				{
					bool flag = component != null && c.Groups[2].Value.Equals(component, StringComparison.OrdinalIgnoreCase);
					return c.Groups[1].Value + (flag ? "true" : "false") + c.Groups[4].Value;
				});
				int num = item + obj.Index;
				string text2 = metaText.Substring(0, num);
				int num2 = num + obj.Length;
				return text2 + text + metaText.Substring(num2, metaText.Length - num2);
			}
		}
		return null;
	}

	public static string Decode(byte[] bytes, out bool bom)
	{
		bom = bytes.Length >= 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191;
		return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
	}

	public static byte[] Encode(string text, bool bom)
	{
		byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text);
		if (!bom)
		{
			return bytes;
		}
		byte[] array = new byte[bytes.Length + 3];
		array[0] = 239;
		array[1] = 187;
		array[2] = 191;
		bytes.CopyTo(array, 3);
		return array;
	}

	public static Wishes LoadWishes()
	{
		lock (Gate)
		{
			try
			{
				if (File.Exists(WishesPath))
				{
					Wishes? obj = JsonSerializer.Deserialize<Wishes>(File.ReadAllText(WishesPath), JsonOpts) ?? new Wishes();
					obj.Weapons = new Dictionary<string, Dictionary<string, string>>(obj.Weapons.ToDictionary((KeyValuePair<string, Dictionary<string, string>> kv) => kv.Key, (KeyValuePair<string, Dictionary<string, string>> kv) => new Dictionary<string, string>(kv.Value, StringComparer.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
					obj.Before = new Dictionary<string, string>(obj.Before, StringComparer.OrdinalIgnoreCase);
					return obj;
				}
			}
			catch
			{
			}
			return new Wishes();
		}
	}

	public static void SaveWishes(Wishes w)
	{
		lock (Gate)
		{
			Directory.CreateDirectory(StateDir);
			string text = WishesPath + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(w, JsonOpts));
			File.Move(text, WishesPath, overwrite: true);
		}
	}

	public static bool HasWishes()
	{
		return LoadWishes().Weapons.Any((KeyValuePair<string, Dictionary<string, string>> kv) => kv.Value.Count > 0);
	}

	public static Dictionary<string, byte[]> BuildPatches(Wishes wishes, Func<string, byte[]?> readLive)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (IGrouping<string, KeyValuePair<string, Dictionary<string, string>>> item2 in wishes.Weapons.Where((KeyValuePair<string, Dictionary<string, string>> kv) => kv.Value.Count > 0 && Table.ContainsKey(kv.Key)).GroupBy((KeyValuePair<string, Dictionary<string, string>> kv) => Table[kv.Key].Meta, StringComparer.OrdinalIgnoreCase))
		{
			byte[] array = readLive(item2.Key);
			if (array == null)
			{
				continue;
			}
			string text = Decode(array, out var bom);
			string text2 = text;
			foreach (KeyValuePair<string, Dictionary<string, string>> item3 in item2)
			{
				item3.Deconstruct(out var key, out var value);
				string key2 = key;
				Dictionary<string, string> dictionary2 = value;
				string item = Table[key2].Weapon;
				foreach (KeyValuePair<string, string> item4 in dictionary2)
				{
					item4.Deconstruct(out key, out var value2);
					string bone = key;
					string text3 = value2;
					text2 = SetDefault(text2, item, bone, string.IsNullOrEmpty(text3) ? null : text3) ?? text2;
				}
			}
			if ((object)text2 != text && text2 != text)
			{
				dictionary[item2.Key] = Encode(text2, bom);
			}
		}
		return dictionary;
	}
}
