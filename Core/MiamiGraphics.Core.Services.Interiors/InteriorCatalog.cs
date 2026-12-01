using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Interiors;

public static class InteriorCatalog
{
	public const int Version = 2;

	public static readonly Regex OwnFile = new Regex("^v_(int|[0-9]+)_", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static readonly InteriorDef Shop247 = new InteriorDef
	{
		Id = "shop247",
		Mlo = "v_shop_247",
		Ytyp = "v_int_66",
		Category = "stores",
		Places = 9,
		Preview = new Vector3(27.248524f, -1343.679f, 28.49696f),
		Featured = new string[6] { "prop_vend_soda_01", "prop_vend_soda_02", "prop_vend_snak_01", "prop_vend_coffe_01", "prop_atm_01", "prop_bin_05a" }
	};

	public static readonly InteriorDef GasStation = new InteriorDef
	{
		Id = "ltd",
		Mlo = "v_gasstation",
		Ytyp = "v_int_68",
		Category = "gas",
		Places = 5,
		Preview = new Vector3(1156.7665f, -321.44058f, 68.20503f),
		Featured = new string[5] { "prop_vend_water_01", "prop_vend_soda_02", "prop_vend_snak_01", "prop_atm_02", "prop_bin_07a" }
	};

	public static readonly InteriorDef Liquor = new InteriorDef
	{
		Id = "liquor",
		Mlo = "v_gen_liquor",
		Ytyp = "v_int_10",
		Category = "stores",
		Places = 5,
		Pack = "bank_liquor",
		Preview = new Vector3(1136.448f, -980.007f, 45.798f),
		Featured = new string[5] { "prop_till_01", "prop_cctv_cam_01a", "prop_beer_box_01", "prop_vend_soda_01", "prop_atm_01" }
	};

	public static readonly InteriorDef Binco = new InteriorDef
	{
		Id = "binco",
		Mlo = "v_clotheslo",
		Ytyp = "v_int_51",
		Category = "clothes",
		Places = 7,
		Preview = new Vector3(75.708f, -1393.818f, 28.197f),
		Featured = new string[5] { "prop_clothes_rail_01", "prop_clothes_rail_02", "prop_clothes_rail_03", "prop_till_01", "prop_plant_int_01a" }
	};

	public static readonly InteriorDef Suburban = new InteriorDef
	{
		Id = "suburban",
		Mlo = "v_clothesmid",
		Ytyp = "v_int_52",
		Category = "clothes",
		Places = 4,
		Preview = new Vector3(124.497f, -219.318f, 53.736f),
		Featured = new string[5] { "prop_clothes_rail_01", "prop_clothes_rail_02", "prop_clothes_rail_03", "prop_till_01", "prop_couch_01" }
	};

	public static readonly InteriorDef Ponsonbys = new InteriorDef
	{
		Id = "ponsonbys",
		Mlo = "v_clotheshi",
		Ytyp = "v_int_53",
		Category = "clothes",
		Places = 3,
		Preview = new Vector3(-709.812f, -150.627f, 35.753f),
		Featured = new string[5] { "prop_clothes_rail_01", "prop_clothes_rail_02", "prop_couch_01", "prop_plant_int_02a", "prop_till_01" }
	};

	public static readonly InteriorDef LscBurton = new InteriorDef
	{
		Id = "lsc_burton",
		Mlo = "v_carmod",
		Ytyp = "v_int_46",
		Category = "customs",
		Places = 2,
		Pack = "lsc",
		Radius = 40f,
		Preview = new Vector3(-342.733f, -131.938f, 38.038f),
		Featured = new string[6] { "prop_tool_bench02", "prop_toolchest_01", "prop_compressor_01", "prop_carjack", "prop_engine_hoist", "prop_tyre_rack_01" }
	};

	public static readonly InteriorDef Lsc68 = new InteriorDef
	{
		Id = "lsc_68",
		Mlo = "v_carmod3",
		Ytyp = "v_int_46",
		Category = "customs",
		Places = 2,
		Pack = "lsc",
		Radius = 36f,
		Preview = new Vector3(1174.968f, 2641.397f, 36.75f),
		Featured = new string[6] { "prop_tool_bench02", "prop_toolchest_03", "prop_compressor_01", "prop_carjack", "prop_tyre_rack_01", "prop_oilcan_01a" }
	};

	public static readonly InteriorDef LscLaMesa = new InteriorDef
	{
		Id = "lsc_lamesa",
		Mlo = "v_lockup",
		Ytyp = "v_int_71",
		Category = "customs",
		Places = 1,
		Radius = 36f,
		Preview = new Vector3(732.032f, -1070.518f, 21.203f),
		Featured = new string[5] { "prop_tool_bench02", "prop_toolchest_01", "prop_engine_hoist", "prop_car_battery_01", "prop_rub_tyre_01" }
	};

	public static readonly InteriorDef Barbers = new InteriorDef
	{
		Id = "barbers",
		Mlo = "v_barbers",
		Ytyp = "v_int_38",
		Category = "barbers",
		Places = 6,
		Preview = new Vector3(-33.016f, -152.318f, 56.092f),
		Featured = new string[5] { "prop_chair_04a", "prop_couch_01", "prop_tv_flat_01", "prop_plant_int_01a", "prop_till_01" }
	};

	public static readonly InteriorDef BobMulet = new InteriorDef
	{
		Id = "bobmulet",
		Mlo = "v_hairdresser",
		Ytyp = "v_int_37",
		Category = "barbers",
		Places = 1,
		Preview = new Vector3(-817.974f, -185.959f, 36.571f),
		Featured = new string[5] { "prop_couch_01", "prop_plant_int_02a", "prop_tv_flat_01", "prop_watercooler", "prop_till_01" }
	};

	public static readonly InteriorDef Fleeca = new InteriorDef
	{
		Id = "fleeca",
		Mlo = "v_genbank",
		Ytyp = "v_int_10",
		Category = "banks",
		Places = 6,
		Pack = "bank_liquor",
		Preview = new Vector3(145.417f, -1039.277f, 28.438f),
		Featured = new string[6] { "prop_atm_01", "prop_off_chair_01", "prop_office_desk_01", "prop_monitor_01a", "prop_watercooler", "prop_cctv_cam_01a" }
	};

	public static readonly InteriorDef Blaine = new InteriorDef
	{
		Id = "blaine",
		Mlo = "v_bank4",
		Ytyp = "v_int_41",
		Category = "banks",
		Places = 1,
		Radius = 34f,
		Preview = new Vector3(-109.45f, 6467.768f, 30.439f),
		Featured = new string[6] { "prop_atm_02", "prop_off_chair_01", "prop_office_desk_01", "prop_pc_01a", "prop_printer_02", "prop_cctv_cam_01a" }
	};

	public static readonly IReadOnlyList<InteriorDef> All = new InteriorDef[13]
	{
		Shop247, Liquor, GasStation, Binco, Suburban, Ponsonbys, LscBurton, Lsc68, LscLaMesa, Barbers,
		BobMulet, Fleeca, Blaine
	};

	public static readonly IReadOnlyList<InteriorProp> Props = new InteriorProp[45]
	{
		new InteriorProp("prop_vend_soda_01", "vending"),
		new InteriorProp("prop_vend_soda_02", "vending"),
		new InteriorProp("prop_vend_snak_01", "vending"),
		new InteriorProp("prop_vend_coffe_01", "vending"),
		new InteriorProp("prop_vend_water_01", "vending"),
		new InteriorProp("prop_atm_01", "atm"),
		new InteriorProp("prop_atm_02", "atm"),
		new InteriorProp("prop_atm_03", "atm"),
		new InteriorProp("prop_bin_05a", "decor"),
		new InteriorProp("prop_bin_07a", "decor"),
		new InteriorProp("prop_plant_int_01a", "decor"),
		new InteriorProp("prop_plant_int_02a", "decor"),
		new InteriorProp("prop_plant_01a", "decor"),
		new InteriorProp("prop_fire_exting_1a", "decor"),
		new InteriorProp("prop_watercooler", "decor"),
		new InteriorProp("prop_wall_light_05a", "light"),
		new InteriorProp("prop_wall_light_06a", "light"),
		new InteriorProp("prop_chair_04a", "furniture"),
		new InteriorProp("prop_chair_08", "furniture"),
		new InteriorProp("prop_table_04", "furniture"),
		new InteriorProp("prop_couch_01", "furniture"),
		new InteriorProp("prop_off_chair_01", "furniture"),
		new InteriorProp("prop_office_desk_01", "furniture"),
		new InteriorProp("prop_cs_cardbox_01", "boxes"),
		new InteriorProp("prop_boxpile_07d", "boxes"),
		new InteriorProp("prop_beer_box_01", "boxes"),
		new InteriorProp("prop_clothes_rail_01", "clothes"),
		new InteriorProp("prop_clothes_rail_02", "clothes"),
		new InteriorProp("prop_clothes_rail_03", "clothes"),
		new InteriorProp("prop_till_01", "tech"),
		new InteriorProp("prop_cctv_cam_01a", "tech"),
		new InteriorProp("prop_tv_flat_01", "tech"),
		new InteriorProp("prop_monitor_01a", "tech"),
		new InteriorProp("prop_pc_01a", "tech"),
		new InteriorProp("prop_printer_02", "tech"),
		new InteriorProp("prop_tool_bench02", "garage"),
		new InteriorProp("prop_toolchest_01", "garage"),
		new InteriorProp("prop_toolchest_03", "garage"),
		new InteriorProp("prop_compressor_01", "garage"),
		new InteriorProp("prop_carjack", "garage"),
		new InteriorProp("prop_engine_hoist", "garage"),
		new InteriorProp("prop_tyre_rack_01", "garage"),
		new InteriorProp("prop_car_battery_01", "garage"),
		new InteriorProp("prop_oilcan_01a", "garage"),
		new InteriorProp("prop_rub_tyre_01", "garage")
	};

	public static bool OwnsFile(string? name)
	{
		if (!string.IsNullOrEmpty(name))
		{
			return OwnFile.IsMatch(name);
		}
		return false;
	}

	public static InteriorDef? ById(string? id)
	{
		return All.FirstOrDefault((InteriorDef d) => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));
	}

	public static IReadOnlyList<InteriorDef> MembersOfPlace(string? key)
	{
		if (key == null || !key.StartsWith("interior_", StringComparison.OrdinalIgnoreCase))
		{
			return Array.Empty<InteriorDef>();
		}
		return All.Where((InteriorDef d) => d.PlaceKey.Equals(key, StringComparison.OrdinalIgnoreCase)).ToList();
	}

	public static bool IsPlaceKey(string? key)
	{
		return MembersOfPlace(key).Count > 0;
	}

	public static InteriorDef? ByPlaceKey(string? key)
	{
		return MembersOfPlace(key).FirstOrDefault();
	}

	public static IReadOnlyList<InteriorDef> PackOf(InteriorDef def)
	{
		return All.Where((InteriorDef d) => d.PackId == def.PackId).ToList();
	}

	public static bool IsArchetypeName(string? name)
	{
		if (!string.IsNullOrEmpty(name) && name.Length <= 64)
		{
			return name.All((char c) => char.IsAsciiLetterOrDigit(c) || c == '_');
		}
		return false;
	}
}
