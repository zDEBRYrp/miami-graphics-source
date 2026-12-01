using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxFireTargets
{
	public const string Explosion = "explosion";

	public const string Fire = "fire";

	public const string Air = "air";

	public const string ExplosionFxPath = "common/data/effects/explosionfx.dat";

	public static readonly IReadOnlyList<FxFireTargetDef> All = new FxFireTargetDef[12]
	{
		new FxFireTargetDef("grenade", "explosion", new string[2] { "EXP_VFXTAG_GRENADE", "EXP_VFXTAG_STICKYBOMB" }, Array.Empty<string>()),
		new FxFireTargetDef("rocket", "explosion", new string[1] { "EXP_VFXTAG_ROCKET" }, Array.Empty<string>()),
		new FxFireTargetDef("car", "explosion", new string[3] { "EXP_VFXTAG_VEHICLE", "EXP_VFXTAG_BIKE", "EXP_VFXTAG_TRUCK" }, Array.Empty<string>()),
		new FxFireTargetDef("molotov", "explosion", new string[1] { "EXP_VFXTAG_MOLOTOV" }, new string[3] { "proj_molotov_flame", "proj_molotov_flame_fp", "proj_molotov_trail" }),
		new FxFireTargetDef("fuel", "explosion", new string[6] { "EXP_VFXTAG_PETROL_PUMP", "EXP_VFXTAG_GAS_CANISTER", "EXP_VFXTAG_BARREL", "EXP_VFXTAG_PROPANE", "EXP_VFXTAG_DIR_FLAME", "EXP_VFXTAG_DIR_GAS_CANISTER" }, Array.Empty<string>()),
		new FxFireTargetDef("heavy", "explosion", new string[8] { "EXP_VFXTAG_PLANE", "EXP_VFXTAG_TANKER", "EXP_VFXTAG_BOAT", "EXP_VFXTAG_BLIMP", "EXP_VFXTAG_BLIMP2", "EXP_VFXTAG_TRAIN", "EXP_VFXTAG_TANKSHELL", "EXP_VFXTAG_PLANE_ROCKET" }, Array.Empty<string>()),
		new FxFireTargetDef("air", "explosion", Array.Empty<string>(), Array.Empty<string>()),
		new FxFireTargetDef("carFire", "fire", Array.Empty<string>(), new string[18]
		{
			"fire_wrecked_car", "fire_wrecked_car_vent", "fire_wrecked_bike", "fire_wrecked_truck", "fire_wrecked_truck_vent", "fire_wrecked_bus", "fire_wrecked_heli", "fire_wrecked_heli_cockpit", "fire_wrecked_plane", "fire_wrecked_plane_cockpit",
			"fire_wrecked_boat", "fire_wrecked_train", "fire_wrecked_tank", "fire_wrecked_tank_cockpit", "fire_wrecked_rc", "fire_vehicle", "fire_wheel", "fire_wheel_bike"
		}),
		new FxFireTargetDef("tankFire", "fire", Array.Empty<string>(), new string[7] { "fire_petroltank_car", "fire_petroltank_car_bullet", "fire_petroltank_bike", "fire_petroltank_truck", "fire_petroltank_heli", "fire_petroltank_plane", "fire_petroltank_boat" }),
		new FxFireTargetDef("pedFire", "fire", Array.Empty<string>(), new string[3] { "fire_ped_body", "fire_ped_limb", "fire_ped_smoulder" }),
		new FxFireTargetDef("groundFire", "fire", Array.Empty<string>(), new string[9] { "fire_map", "fire_map_quick", "fire_map_slow", "fire_object", "fire_petrol_one", "fire_petrol_two", "fire_petrol_half", "fire_petrol_pool", "fire_petrol_script" }),
		new FxFireTargetDef("backfire", "fire", Array.Empty<string>(), new string[4] { "veh_backfire", "veh_backfire_narrow", "veh_sm_car_small_backfire", "veh_exhaust_misfire" })
	};

	internal static readonly IReadOnlyDictionary<string, string[]> VanillaRows = new Dictionary<string, string[]>(StringComparer.Ordinal)
	{
		["EXP_VFXTAG_GRENADE"] = new string[8] { "exp_grd_grenade", "exp_grd_gren_sp", "-", "exp_grd_grenade_lod", "exp_air_grenade", "-", "-", "exp_air_grenade_lod" },
		["EXP_VFXTAG_STICKYBOMB"] = new string[8] { "exp_grd_sticky", "exp_grd_sticky_sp", "-", "exp_grd_sticky_lod", "exp_air_grenade", "-", "-", "exp_air_grenade_lod" },
		["EXP_VFXTAG_MOLOTOV"] = new string[8] { "exp_grd_molotov", "-", "-", "exp_grd_molotov_lod", "exp_air_molotov", "-", "-", "exp_air_molotov_lod" },
		["EXP_VFXTAG_ROCKET"] = new string[8] { "exp_grd_rpg", "exp_grd_rpg_sp", "exp_grd_rpg_post", "exp_grd_rpg_lod", "exp_air_rpg", "exp_air_rpg_sp", "-", "exp_air_rpg_lod" },
		["EXP_VFXTAG_PETROL_PUMP"] = new string[8] { "exp_grd_petrol_pump", "exp_grd_petrol_pump_sp", "exp_grd_petrol_pump_post", "-", "exp_grd_petrol_pump", "exp_grd_petrol_pump_sp", "-", "-" },
		["EXP_VFXTAG_VEHICLE"] = new string[8] { "exp_grd_vehicle", "exp_grd_vehicle_sp", "-", "exp_grd_vehicle_lod", "exp_air_rpg", "exp_air_rpg_sp", "-", "exp_air_rpg_lod" },
		["EXP_VFXTAG_BIKE"] = new string[8] { "exp_grd_vehicle", "exp_grd_vehicle_sp", "exp_grd_vehicle_post", "exp_grd_vehicle_lod", "exp_air_rpg", "exp_air_rpg_sp", "-", "exp_air_rpg_lod" },
		["EXP_VFXTAG_DIR_FLAME"] = new string[8] { "exp_sht_flame", "-", "-", "-", "exp_sht_flame", "-", "-", "-" },
		["EXP_VFXTAG_DIR_GAS_CANISTER"] = new string[8] { "exp_sht_flame", "-", "-", "-", "exp_sht_flame", "-", "-", "-" },
		["EXP_VFXTAG_TRUCK"] = new string[8] { "exp_grd_vehicle", "exp_grd_vehicle_sp", "exp_grd_vehicle_post", "exp_grd_vehicle_lod", "exp_air_rpg", "exp_air_rpg_sp", "-", "exp_air_rpg_lod" },
		["EXP_VFXTAG_GAS_CANISTER"] = new string[8] { "exp_grd_gas_can", "-", "-", "-", "exp_air_rpg", "exp_air_rpg_sp", "-", "-" },
		["EXP_VFXTAG_TRAIN"] = new string[8] { "exp_grd_train", "exp_grd_vehicle_sp", "exp_grd_vehicle_post", "-", "exp_grd_train", "exp_grd_vehicle_sp", "-", "-" },
		["EXP_VFXTAG_BARREL"] = new string[8] { "exp_grd_barrel", "-", "-", "-", "exp_air_rpg", "exp_air_rpg_sp", "-", "-" },
		["EXP_VFXTAG_PROPANE"] = new string[8] { "exp_grd_propane", "exp_grd_petrol_pump_sp", "exp_grd_petrol_pump_post", "-", "exp_grd_propane", "exp_grd_petrol_pump_sp", "-", "-" },
		["EXP_VFXTAG_BLIMP"] = new string[8] { "exp_air_blimp", "exp_air_blimp_sp", "-", "-", "exp_air_blimp", "exp_air_blimp_sp", "-", "-" },
		["EXP_VFXTAG_PLANE_ROCKET"] = new string[8] { "exp_grd_tankshell", "exp_grd_rpg_plane_sp", "exp_grd_vehicle_post", "exp_grd_tankshell_lod", "exp_air_rpg_plane", "exp_air_rpg_plane_sp", "-", "exp_air_rpg_plane_lod" },
		["EXP_VFXTAG_TANKER"] = new string[8] { "exp_grd_plane", "exp_grd_plane_sp", "exp_grd_plane_post", "exp_grd_plane_lod", "exp_grd_plane", "exp_grd_plane_sp", "-", "exp_grd_plane_lod" },
		["EXP_VFXTAG_PLANE"] = new string[8] { "exp_grd_plane", "exp_grd_plane_sp", "exp_grd_plane_post", "exp_grd_plane_lod", "exp_grd_plane", "exp_grd_plane_sp", "-", "exp_grd_plane_lod" },
		["EXP_VFXTAG_BOAT"] = new string[8] { "exp_grd_boat", "exp_grd_boat_sp", "exp_grd_vehicle_post", "exp_grd_boat_lod", "exp_grd_boat", "exp_grd_boat_sp", "-", "exp_grd_boat_lod" },
		["EXP_VFXTAG_TANKSHELL"] = new string[8] { "exp_grd_tankshell", "-", "exp_grd_vehicle_post", "exp_grd_tankshell_lod", "exp_grd_tankshell", "-", "-", "exp_grd_tankshell_lod" },
		["EXP_VFXTAG_BLIMP2"] = new string[8] { "exp_air_blimp2", "exp_air_blimp2_sp", "-", "-", "exp_air_blimp2", "exp_air_blimp2_sp", "-", "-" }
	};

	public static FxFireTargetDef? Get(string? id)
	{
		return All.FirstOrDefault((FxFireTargetDef t) => t.Id == id);
	}

	public static bool IsTarget(string? id)
	{
		return Get(id) != null;
	}

	public static Dictionary<string, string[]> ReadRows(string? explosionFx)
	{
		Dictionary<string, string[]> dictionary = new Dictionary<string, string[]>(StringComparer.Ordinal);
		string[] value;
		if (!string.IsNullOrEmpty(explosionFx))
		{
			bool flag = false;
			value = explosionFx.Split('\n');
			for (int i = 0; i < value.Length; i++)
			{
				string text = value[i].Trim();
				if (text.Length == 0 || text.StartsWith("#", StringComparison.Ordinal))
				{
					continue;
				}
				if (text.StartsWith("EXPLOSIONFX_TABLE_START", StringComparison.Ordinal))
				{
					flag = true;
				}
				else if (text.StartsWith("EXPLOSIONFX_TABLE_END", StringComparison.Ordinal))
				{
					flag = false;
				}
				else if (flag)
				{
					string[] array = text.Split(new char[2] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
					if (array.Length >= 10 && array[0].StartsWith("EXP_VFXTAG_", StringComparison.Ordinal) && !dictionary.ContainsKey(array[0]))
					{
						dictionary[array[0]] = array.Skip(1).Take(8).ToArray();
					}
				}
			}
		}
		foreach (KeyValuePair<string, string[]> vanillaRow in VanillaRows)
		{
			vanillaRow.Deconstruct(out var key, out value);
			string key2 = key;
			string[] value2 = value;
			dictionary.TryAdd(key2, value2);
		}
		return dictionary;
	}

	public static Dictionary<string, string> Resolve(string? explosionFx)
	{
		Dictionary<string, string[]> dictionary = ReadRows(explosionFx);
		Dictionary<string, string> res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		foreach (FxFireTargetDef item in All)
		{
			if (item.Id == "air")
			{
				foreach (string item2 in list)
				{
					Claim(item2, "air");
				}
				continue;
			}
			string[] tags = item.Tags;
			foreach (string key in tags)
			{
				if (!dictionary.TryGetValue(key, out var value))
				{
					continue;
				}
				for (int j = 0; j < Math.Min(4, value.Length); j++)
				{
					Claim(value[j], item.Id);
				}
				for (int k = 4; k < Math.Min(8, value.Length); k++)
				{
					if (value[k] != "-")
					{
						list.Add(value[k]);
					}
				}
			}
			tags = item.Effects;
			for (int i = 0; i < tags.Length; i++)
			{
				Claim(tags[i], item.Id);
			}
		}
		return res;
		void Claim(string? name, string target)
		{
			if (!string.IsNullOrWhiteSpace(name) && !(name == "-"))
			{
				res.TryAdd(name.Trim(), target);
			}
		}
	}
}
