using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingLocations
{
	private const RegexOptions Rx = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

	public static readonly MappingLocation Stops = new MappingLocation
	{
		Id = "stops",
		ShipKey = "bus_stops",
		View = "studio",
		Lods = true,
		Core = new string[3] { "prop_busstop_02", "prop_busstop_04", "prop_busstop_05" },
		Signature = new Regex("^prop_busstop_0[245](\\.yft|\\+hifr\\.ytd)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
	};

	public static readonly MappingLocation Banners = new MappingLocation
	{
		Id = "banners",
		ShipKey = "banners",
		Lods = true,
		Core = new string[10] { "bt1_02_mallblock", "bt1_02_mall_ov", "bt1_02_mall_ov_2", "dt1_22_bldg1", "dt1_22_bldg1b", "bt1_02_emissive_b", "bt1_02_emissive_c", "dt1_22_dt1_emissive_dt1_22a", "dt1_22_dt1_emissive_dt1_22c", "dt1_22_b1_emiss" },
		ViewTokens = new (string, string)[2]
		{
			("dt1_22", "downtown"),
			("bt1_02", "mall")
		},
		Signature = new Regex("^(bt1_02_mall(block|_ov|_ov_2)(\\.ydr|\\+hidr\\.ytd)|bt1_02_(build|detail)(\\+hi)?\\.ytd|dt1_22_bldg1b?(\\.ydr|\\+hidr\\.ytd)|dt1_22_bld1x(\\+hi)?\\.ytd)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
		Sites = new MappingSite[2]
		{
			new MappingSite
			{
				Id = "mall",
				Center = new Vector3(-345f, -69f, 55f),
				Radius = 60f,
				OverlayRadius = 100f,
				Eye = new Vector3(-300f, -175f, 72f),
				Look = new Vector3(-345f, -69f, 58f),
				Prefixes = new string[3] { "bt1", "ss1", "sunset" }
			},
			new MappingSite
			{
				Id = "downtown",
				Center = new Vector3(35f, -1015f, 50f),
				Radius = 50f,
				OverlayRadius = 85f,
				Eye = new Vector3(105f, -1110f, 70f),
				Look = new Vector3(35f, -1015f, 62f),
				Prefixes = new string[2] { "dt1", "downtown" }
			}
		}
	};

	public static readonly MappingLocation BannersMall = MappingSections.Section(Banners, "banners_mall", "mall");

	public static readonly MappingLocation BannersDowntown = MappingSections.Section(Banners, "banners_downtown", "downtown");

	public static readonly MappingLocation GgHangar = new MappingLocation
	{
		Id = "gg_hangar",
		ShipKey = "gg_hangar",
		Lods = true,
		Core = new string[8] { "ap1_01_c_sthbld3", "ap1_01_c_sthbld3_int", "ap1_01_c_sthbld3_intc", "ap1_01_c_sthbld3_lines", "ap1_01_c_sthbld3bbb", "hei_ap1_01_c_sthbld3", "hei_ap1_01_c_sthbld3_int", "hei_ap1_01_c_sthbld3_lines" },
		Signature = new Regex("^((hei_)?ap1_01_c_sthbld(3|3_int|3_intc|3_lines|3bbb)(\\.ydr|\\+hidr\\.ytd)|(hei_)?ap1_01_c_buildings(\\+hi)?\\.ytd)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
		Sites = new MappingSite[1]
		{
			new MappingSite
			{
				Id = "hangar_c",
				Center = new Vector3(-1276f, -3388f, 18f),
				Radius = 70f,
				OverlayRadius = 90f,
				EditRadius = 55f,
				Eye = new Vector3(-1260f, -3390f, 17f),
				Look = new Vector3(-1300f, -3385f, 16f)
			}
		}
	};

	public static readonly MappingLocation GgLift = new MappingLocation
	{
		Id = "gg_lift",
		ShipKey = "gg_lift",
		Lods = true,
		Core = new string[35]
		{
			"cs4_13_build_01", "cs4_13_build_01_b", "cs4_13_build_01_b001", "cs4_13_build_01_fiz", "cs4_13_build_02", "cs4_13_build_03_g", "cs4_13_gnd_01", "cs4_13_land_01_ov", "cs4_13_build_conv001", "cs4_13_build_conv002",
			"cs4_13_build_conv003", "cs4_13_build_conv004", "cs4_13_build_conv005", "cs4_13_build_conv006", "cs4_13_build_conv007", "cs4_13_build_conv008", "cs4_13_build_conv01", "cs4_13_conv_00", "cs4_13_conv_00_fiz", "cs4_13_conv_00_grille",
			"cs4_13_conv_01", "cs4_13_conv_01_fiz", "cs4_13_conv_01_grille", "cs4_13_conv_02", "cs4_13_conv_02_fiz", "cs4_13_conv_02_grille", "cs4_13_conv_03", "cs4_13_conv_03_fiz", "cs4_13_conv_03_grille", "cs4_13_conv_04",
			"cs4_13_conv_04_fiz", "cs4_13_conv_04_grille", "cs4_13_conv_05", "cs4_13_conv_05_fiz", "cs4_13_conv_05_grille"
		},
		Signature = new Regex("^(cs4_13_(build_0[123][a-z0-9_]*|build_conv[0-9]+|conv_0[0-9](_fiz|_grille)?|gnd_01|land_01_ov)(\\.ydr|\\+hidr\\.ytd)|cs4_13_build3(\\+hi)?\\.ytd)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
		Sites = new MappingSite[1]
		{
			new MappingSite
			{
				Id = "lift",
				Center = new Vector3(300f, 2868f, 50f),
				Radius = 75f,
				OverlayRadius = 95f,
				EditRadius = 70f,
				Eye = new Vector3(355f, 2800f, 75f),
				Look = new Vector3(295f, 2865f, 55f)
			}
		}
	};

	public static readonly MappingLocation ArenaGta5rp = new MappingLocation
	{
		Id = "arena_gta5rp",
		ShipKey = "arena_gta5rp",
		View = "interior",
		Mlo = "v_stadium",
		Signature = new Regex("^(v_62_|v_int_62)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
		HiddenOutside = new string[2] { "sp1_10_int", "sp1_10__fake_int" },
		Sites = new MappingSite[1]
		{
			new MappingSite
			{
				Id = "stadium",
				Center = new Vector3(-258f, -2024f, 29f),
				Radius = 140f,
				OverlayRadius = 140f,
				Eye = new Vector3(-258f, -2060f, 38f),
				Look = new Vector3(-258f, -2024f, 28f)
			}
		}
	};

	public static readonly MappingLocation Lamps = new MappingLocation
	{
		Id = "lamps",
		ShipKey = "lamps",
		View = "studio",
		Core = new string[25]
		{
			"prop_streetlight_01", "prop_streetlight_01b", "prop_streetlight_02", "prop_streetlight_03", "prop_streetlight_03b", "prop_streetlight_03c", "prop_streetlight_03d", "prop_streetlight_03e", "prop_streetlight_04", "prop_streetlight_05",
			"prop_streetlight_05_b", "prop_streetlight_06", "prop_streetlight_07a", "prop_streetlight_07b", "prop_streetlight_08", "prop_streetlight_09", "prop_streetlight_10", "prop_streetlight_11a", "prop_streetlight_11b", "prop_streetlight_11c",
			"prop_streetlight_12a", "prop_streetlight_12b", "prop_streetlight_14a", "prop_streetlight_15a", "prop_streetlight_16a"
		},
		Signature = new Regex("^(prop_streetlight_[0-9a-z_]+(\\.yft|\\+hifr\\.ytd)|zc_lights\\.ytyp)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
	};

	public static readonly MappingLocation MegaMall = new MappingLocation
	{
		Id = "megamall",
		ShipKey = "megamall",
		Lods = true,
		Core = new string[9] { "sc1_22_mall_04bb", "sc1_22_mall_dec", "sc1_22_mall_can", "sc1_22_mall_can01", "sc1_22_mall_railings_01", "sc1_22_mall_railings_02", "sc1_22_ladder_002", "sc1_22_ladder_01", "miami_megamall_wall" },
		Signature = new Regex("^(sc1_22_mall_[a-z0-9_]+(\\.ydr|\\+hidr\\.ytd)|sc1_22(_[a-z0-9]+)?(\\+hi)?\\.ytd|blade_mall\\.rpf)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
		Sites = new MappingSite[1]
		{
			new MappingSite
			{
				Id = "megamall",
				Center = new Vector3(86f, -1776f, 36f),
				Radius = 100f,
				OverlayRadius = 120f,
				Eye = new Vector3(-10f, -1860f, 70f),
				Look = new Vector3(70f, -1775f, 38f)
			}
		}
	};

	public static readonly MappingLocation Gunshop = new MappingLocation
	{
		Id = "gunshop",
		ShipKey = "gunshop",
		Lods = true,
		TexturesOnly = true,
		PackOverVanilla = true,
		Mlo = "v_gun",
		GraftInMlo = true,
		ViewTokens = new (string, string)[4]
		{
			("dt1_22", "front"),
			("v_7_", "shop"),
			("v_ret_gc", "shop"),
			("v_ilev_gc", "shop")
		},
		Core = new string[11]
		{
			"dt1_22_bldg2", "dt1_22_bldg2_detail2", "dt1_22_bldg2_detail2b", "dt1_22_bldg2_r", "dt1_22_nwdec", "dt1_22_b2_r2", "dt1_22_dt1_22b", "dt1_22_bldg2_detail", "dt1_22_grnd_detail", "hei_dt1_22_gd_detail10",
			"dt1_22_gd_detail10"
		},
		Signature = new Regex("^(dt1_22_(bldg2(_detail2b?|_r)?|nwdec|b2_r2|dt1_22b)(\\.ydr|\\+hidr\\.ytd)|dt1_22_(bld2x|detail)(\\+hi)?\\.ytd|v_7_[a-z0-9_]+(\\.ydr|\\.yft|\\+hidr\\.ytd|\\+hifr\\.ytd)|v_7_gunclub[12]_txd(\\+hi)?\\.ytd|v_int_7\\.ytyp|v_ilev_gc_[a-z0-9_]+(\\.ydr|\\.yft))$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
		Sites = new MappingSite[1]
		{
			new MappingSite
			{
				Id = "gunclub",
				Center = new Vector3(10f, -1100f, 31f),
				Radius = 60f,
				OverlayRadius = 80f,
				Eye = new Vector3(34f, -1138f, 36f),
				Look = new Vector3(14f, -1110f, 34f)
			}
		},
		LodStandIns = new MappingLodBaker.LodRef[1]
		{
			new MappingLodBaker.LodRef
			{
				Hash = 1455570742u,
				Level = 1,
				Ydd = "dt1_22_slod1_children",
				Txd = "dt1_22_lod",
				P = new float[3] { 17.360504f, -1115.0237f, 29.920298f },
				Of = new List<string> { "v_ilev_gc_door03", "v_ilev_gc_door04" }
			}
		}
	};

	public static readonly MappingLocation Booths = new MappingLocation
	{
		Id = "booths",
		ShipKey = "booths",
		View = "studio",
		Lods = true,
		Core = new string[2] { "prop_parking_hut_2", "prop_parking_hut_2b" },
		Signature = new Regex("^(prop_parking_hut_2b?(\\.yft|\\+hifr\\.ytd)|prop_parking_hut\\.ytd)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
	};

	public static readonly MappingLocation Auchan = new MappingLocation
	{
		Id = "auchan",
		ShipKey = "auchan",
		Lods = true,
		LodDaySigns = new string[1] { "CS4_02_rsl_mr_ems_lod" },
		LodStrict = true,
		Core = new string[23]
		{
			"cs4_02_nmall00", "cs4_02_nmall00_dec", "cs4_02_nmall00_dtl", "cs4_02_nmall00_int", "cs4_02_nmall00_fiz", "cs4_02_nmall02", "cs4_02_nmall04_g", "cs4_02_nmall05", "cs4_02_roofdetails", "cs4_02_glue_ytool",
			"cs4_02_ladder_det", "cs4_02_youtool_flag01_s", "cs4_02_youtool_flag02_s", "cs4_02_youtool_flag03_s", "cs4_02_youtool_flag04_s", "cs4_02_youtool_flag05_s", "cs4_02_youtool_flag06_s", "cs4_02_youtool_flag07_s", "cs4_02_youtool_flag08_s", "cs4_02_youtool_flag09_s",
			"cs4_02_youtool_flag10_s", "cs4_02_youtool_flag11_s", "cs4_02_youtool_flag12_s"
		},
		Signature = new Regex("^(cs4_02_(nmall0[0-5][a-z0-9_]*|roofdetails|glue_ytool|ladder_det)(\\.ydr|\\+hidr\\.ytd)|cs4_02_youtool_flag[0-9]+_s(\\.yft|\\+hifr\\.ytd)|cs4_02_utool(_fizz)?(\\+hi)?\\.ytd)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
		Sites = new MappingSite[1]
		{
			new MappingSite
			{
				Id = "youtool",
				Center = new Vector3(2725f, 3478f, 60f),
				Radius = 95f,
				OverlayRadius = 115f,
				Eye = new Vector3(2805f, 3420f, 78f),
				Look = new Vector3(2722f, 3480f, 62f)
			}
		}
	};

	public static readonly MappingLocation Bank = new MappingLocation
	{
		Id = "bank",
		ShipKey = "bank",
		Lods = true,
		TexturesOnly = true,
		PackOverVanilla = true,
		Mlo = "hei_heist_ornate_bank",
		ViewTokens = new (string, string)[7]
		{
			("hw1_02", "front"),
			("hei_obank", "hall"),
			("hei_dlc_ornt", "hall"),
			("v_5_", "hall"),
			("v_ilev_bk", "hall"),
			("v_corp_bk", "hall"),
			("hei_heist_ornate_bank", "hall")
		},
		Core = new string[14]
		{
			"hw1_02_bld1", "hw1_02_bld1_fnce", "hw1_02_detail1b", "hw1_02_emissive_02", "hw1_02_windows_noshad", "hw1_02_flow", "hw1_02_flw01", "hw1_02_flw02", "hw1_02_flw03", "hw1_02_flw03b",
			"hw1_02_door_blocker", "hw1_02_ld005", "hw1_02_ld006", "hw1_02_wood2"
		},
		Signature = new Regex("^(hw1_02_(bld1|bld1_fnce|detail1b|emissive_02|windows_noshad|flow|door_blocker|ld00[56]|wood2)(\\.ydr|\\+hidr\\.ytd)|hw1_02_flw0(1|2|3|3b)(\\.yft|\\+hifr\\.ytd)|hw1_02_(build|detail|emissive)(\\+hi)?\\.ytd|(hei_obank[a-z0-9_]*|v_5_[a-z0-9_]+)(\\.ydr|\\.yft|\\+hidr\\.ytd|\\+hifr\\.ytd)|hei_dlc_orn?t_?bankb?_txd(\\+hi)?\\.ytd|v_ilev_bk_[a-z0-9_]+(\\.ydr|\\.yft)|v_int_5\\.ytyp|hei_heist_ornate_bank\\.ytyp)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
		Sites = new MappingSite[1]
		{
			new MappingSite
			{
				Id = "bank",
				Center = new Vector3(258f, 230f, 118f),
				Radius = 75f,
				OverlayRadius = 95f,
				Eye = new Vector3(205f, 168f, 112f),
				Look = new Vector3(245f, 220f, 125f)
			}
		}
	};

	public static readonly MappingLocation Atms = new MappingLocation
	{
		Id = "atms",
		ShipKey = "atms",
		View = "studio",
		Lods = true,
		Core = new string[4] { "prop_atm_01", "prop_atm_02", "prop_atm_03", "prop_fleeca_atm" },
		Signature = new Regex("^(prop_atm_0[123](\\.yft|\\.ydr|\\+hifr\\.ytd|\\+hidr\\.ytd)|prop_fleeca_atm(\\.ydr|\\.yft|\\+hidr\\.ytd|\\+hifr\\.ytd)|prop_atm(\\+hi)?\\.ytd)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
	};

	public static readonly IReadOnlyList<MappingLocation> All = new MappingLocation[12]
	{
		Stops, Banners, GgHangar, GgLift, ArenaGta5rp, Lamps, MegaMall, Gunshop, Booths, Auchan,
		Bank, Atms
	};

	public static readonly IReadOnlyList<MappingLocation> Sections = new MappingLocation[2] { BannersMall, BannersDowntown };

	public static MappingLocation? ById(string id)
	{
		return All.FirstOrDefault((MappingLocation l) => l.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? Sections.FirstOrDefault((MappingLocation l) => l.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
	}

	public static IReadOnlyList<MappingLocation> SectionsOf(MappingLocation place)
	{
		if (place.SiteId == null)
		{
			return Sections.Where((MappingLocation s) => s.R2Id.Equals(place.Id, StringComparison.OrdinalIgnoreCase)).ToArray();
		}
		return Array.Empty<MappingLocation>();
	}

	public static MappingLocation PlaceOf(MappingLocation loc)
	{
		if (loc.SiteId != null)
		{
			return All.First((MappingLocation l) => l.Id.Equals(loc.R2Id, StringComparison.OrdinalIgnoreCase));
		}
		return loc;
	}

	public static IEnumerable<MappingLocation> Others(MappingLocation loc)
	{
		if (loc.SiteId != null)
		{
			return All.Where((MappingLocation l) => !l.Id.Equals(loc.R2Id, StringComparison.OrdinalIgnoreCase)).Concat(Sections.Where((MappingLocation s) => s != loc && s.R2Id.Equals(loc.R2Id, StringComparison.OrdinalIgnoreCase)));
		}
		return All.Where((MappingLocation l) => l != loc);
	}

	public static MappingLocation? ByShipKey(string key)
	{
		return All.FirstOrDefault((MappingLocation l) => l.ShipKey.Equals(key, StringComparison.OrdinalIgnoreCase));
	}

	public static string? ViewHint(MappingLocation loc, IEnumerable<string> notes)
	{
		return ViewsTouched(loc, notes).FirstOrDefault();
	}

	public static IReadOnlyList<string> ViewsTouched(MappingLocation loc, IEnumerable<string> notes)
	{
		if (loc.ViewTokens.Length == 0)
		{
			return Array.Empty<string>();
		}
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (string note in notes)
		{
			int num = note.IndexOf(": ", StringComparison.Ordinal);
			if (num < 0 || (!note.StartsWith("модель") && !note.StartsWith("текстура") && !note.StartsWith("новый предмет") && !note.StartsWith("анимация") && !note.StartsWith("свет")))
			{
				continue;
			}
			string text = note;
			int num2 = num + 2;
			string text2 = text.Substring(num2, text.Length - num2).Split(' ')[0];
			(string, string)[] viewTokens = loc.ViewTokens;
			for (num2 = 0; num2 < viewTokens.Length; num2++)
			{
				var (value, key) = viewTokens[num2];
				if (text2.Contains(value, StringComparison.OrdinalIgnoreCase))
				{
					dictionary[key] = dictionary.GetValueOrDefault(key) + 1;
					break;
				}
			}
		}
		return (from kv in dictionary
			orderby kv.Value descending
			select kv.Key).ToArray();
	}
}
