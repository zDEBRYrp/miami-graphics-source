using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.GasSigns;

public static class GasSignCatalog
{
	public sealed record Brand(string Id, string Name);

	public sealed record SheetFile(string Archive, string Inner, string File);

	public sealed record Area(string Id, double[] Uv, double Aspect, string Bg, string Fg, string Label, bool Far = false);

	public sealed record Sheet(string Id, string Texture, string Brand, IReadOnlyList<Area> Areas, IReadOnlyList<SheetFile> Files);

	public sealed record Station(string Id, string Brand, float X, float Y, float Z, IReadOnlyList<string> Sheets);

	public static IReadOnlyList<Brand> Brands { get; } = new Brand[4]
	{
		new Brand("ltd", "LTD Gasoline"),
		new Brand("ron", "RON"),
		new Brand("xero", "Xero Gas"),
		new Brand("globe", "Globe Oil")
	};

	public static IEnumerable<SheetFile> AllFiles => Sheets.SelectMany((Sheet s) => s.Files).DistinctBy((SheetFile f) => f.File.ToLowerInvariant());

	public static IReadOnlyList<Sheet> Sheets { get; } = new Sheet[14]
	{
		new Sheet("tf_ltd_gas_sign", "tf_ltd_gas_sign", "ltd", new Area[4]
		{
			new Area("pylon", new double[4] { 0.0, 0.0, 1.0, 0.255 }, 2.44, "#e8e8e8", "#c8102e", "pylon"),
			new Area("pylon2", new double[4] { 0.0, 0.255, 1.0, 0.505 }, 2.45, "#e8e8e8", "#c8102e", "pylonBack"),
			new Area("board", new double[4] { 0.0, 0.505, 1.0, 0.71 }, 3.08, "#232a5c", "#ffffff", "board"),
			new Area("square", new double[4] { 0.0, 0.755, 0.5, 1.0 }, 1.02, "#d42a2a", "#2a3270", "square")
		}, new SheetFile[2]
		{
			new SheetFile("x64n.rpf", "levels/gta5/_hills/cityhills_01/ch1_06c.rpf", "ch1_06c_petrol+hidr.ytd"),
			new SheetFile("x64n.rpf", "levels/gta5/_hills/cityhills_01/ch1_06c.rpf", "ch1_06c_petrol.ydr")
		}),
		new Sheet("tf_ltd_gas_sign_sc", "tf_ltd_gas_sign_sc", "ltd", new Area[2]
		{
			new Area("board", new double[4] { 0.0, 0.0, 1.0, 0.41 }, 3.08, "#232a5c", "#ffffff", "board"),
			new Area("square", new double[4] { 0.0, 0.5, 0.5, 1.0 }, 1.0, "#d42a2a", "#2a3270", "square")
		}, new SheetFile[2]
		{
			new SheetFile("x64k.rpf", "levels/gta5/_citye/scentral_01/sc1_21.rpf", "sc1_21_gas+hidr.ytd"),
			new SheetFile("x64k.rpf", "levels/gta5/_citye/scentral_01/sc1_21.rpf", "sc1_21_gas.ydr")
		}),
		new Sheet("tf_ltd_gas_main", "tf_ltd_gas_main", "ltd", new Area[1]
		{
			new Area("canopy", new double[4] { 0.05, 0.08, 0.45, 0.36 }, 1.43, "#283070", "#e0202a", "wall")
		}, new SheetFile[3]
		{
			new SheetFile("x64n.rpf", "levels/gta5/_hills/cityhills_01/ch1_06c.rpf", "ch1_06c_petrol+hidr.ytd"),
			new SheetFile("x64n.rpf", "levels/gta5/_hills/cityhills_01/ch1_06c.rpf", "ch1_06c_petrol.ydr"),
			new SheetFile("x64k.rpf", "levels/gta5/_citye/scentral_01/sc1_21.rpf", "sc1_21_gas.ydr")
		}),
		new Sheet("tf_ltd_gas_cs", "tf_ltd_gas_cs", "ltd", new Area[1]
		{
			new Area("board", new double[4] { 0.0, 0.0, 0.5, 0.47 }, 1.06, "#c8282e", "#ffffff", "board")
		}, new SheetFile[4]
		{
			new SheetFile("x64r.rpf", "levels/gta5/_hills/country_02/cs2_01.rpf", "cs2_01_props_lod.ytd"),
			new SheetFile("x64c.rpf", "levels/gta5/props/lev_des/lev_des.rpf", "prop_grapeseed_sign.ytd"),
			new SheetFile("x64r.rpf", "levels/gta5/_hills/country_02/cs2_01.rpf", "cs2_01_clothshop_obja+hidr.ytd"),
			new SheetFile("x64r.rpf", "levels/gta5/_hills/country_02/cs2_01.rpf", "cs2_01_clothshop_obja.ydr")
		}),
		new Sheet("sc1_ltd_decal", "sc1_ltd_decalsc1_ltd_decal_a", "ltd", new Area[1]
		{
			new Area("canopy", new double[4] { 0.0, 0.0, 1.0, 1.0 }, 1.7, "#2a3270", "#ffffff", "canopy")
		}, new SheetFile[6]
		{
			new SheetFile("x64j.rpf", "levels/gta5/_citye/indust_02/id2_21_b.rpf", "id2_21_b_build01.ydr"),
			new SheetFile("x64j.rpf", "levels/gta5/_citye/indust_02/id2_21_b.rpf", "id2_21_b_lod.ytd"),
			new SheetFile("x64l.rpf", "levels/gta5/_cityw/koreatown_01/kt1_11.rpf", "kt1_11_gas.ydr"),
			new SheetFile("x64l.rpf", "levels/gta5/_cityw/koreatown_01/kt1_11.rpf", "kt1_11_lod.ytd"),
			new SheetFile("x64k.rpf", "levels/gta5/_citye/scentral_01/sc1_21.rpf", "sc1_21_gas.ydr"),
			new SheetFile("x64k.rpf", "levels/gta5/_citye/scentral_01/sc1_21.rpf", "sc1_21_lod.ytd")
		}),
		new Sheet("am_gasstation_emissive", "am_gasstation_emissive", "ron", new Area[2]
		{
			new Area("neon", new double[4] { 0.01, 0.25, 0.67, 0.46 }, 2.95, "#0a0a0a", "#ff8a1c", "neon"),
			new Area("sign", new double[4] { 0.68, 0.235, 0.995, 0.355 }, 2.62, "#f4f4f4", "#111111", "sign")
		}, new SheetFile[2]
		{
			new SheetFile("x64l.rpf", "levels/gta5/_cityw/beverly_01/bh1_33.rpf", "bh1_33+hi.ytd"),
			new SheetFile("x64l.rpf", "levels/gta5/_cityw/beverly_01/bh1_33.rpf", "bh1_33.ytd")
		}),
		new Sheet("am_gasstation_emissive_sc1", "am_gasstation_emissiveam_gasstation_emissive", "ron", new Area[2]
		{
			new Area("neon", new double[4] { 0.01, 0.25, 0.67, 0.46 }, 2.95, "#0a0a0a", "#ff8a1c", "neon"),
			new Area("sign", new double[4] { 0.68, 0.235, 0.995, 0.355 }, 2.62, "#f4f4f4", "#111111", "sign")
		}, new SheetFile[1]
		{
			new SheetFile("x64k.rpf", "levels/gta5/_citye/scentral_01/sc1_13.rpf", "sc1_13_build04_em1.ydr")
		}),
		new Sheet("ch1_04_branding", "ch1_04_branding", "ron", new Area[2]
		{
			new Area("pylon", new double[4] { 0.0, 0.0, 0.245, 0.17 }, 2.88, "#f28c1c", "#1a1a1a", "pylon"),
			new Area("canopy", new double[4] { 0.575, 0.005, 0.87, 0.195 }, 3.07, "#f28c1c", "#1a1a1a", "canopy")
		}, new SheetFile[2]
		{
			new SheetFile("x64n.rpf", "levels/gta5/_hills/cityhills_01/ch1_04.rpf", "ch1_04_land+hi.ytd"),
			new SheetFile("x64n.rpf", "levels/gta5/_hills/cityhills_01/ch1_04.rpf", "ch1_04_land.ytd")
		}),
		new Sheet("sc01_5_rsn_os_xerogass_001_big", "sc01_5_rsn_os_xerogass_001_big", "xero", new Area[2]
		{
			new Area("mark", new double[4] { 0.0, 0.0, 0.5, 0.5 }, 1.07, "#ffffff", "#e3262d", "mark"),
			new Area("logo", new double[4] { 0.5, 0.0, 1.0, 0.25 }, 2.06, "#ffffff", "#e3262d", "wall")
		}, new SheetFile[2]
		{
			new SheetFile("x64k.rpf", "levels/gta5/_citye/scentral_01/sc1_05.rpf", "sc1_05_build_4+hidr.ytd"),
			new SheetFile("x64k.rpf", "levels/gta5/_citye/scentral_01/sc1_05.rpf", "sc1_05_build_4.ydr")
		}),
		new Sheet("sc01_5_rsn_os_xerogass_em", "sc01_5_rsn_os_xerogass_em", "xero", new Area[2]
		{
			new Area("mark", new double[4] { 0.0, 0.0, 0.5, 0.5 }, 1.07, "#ffffff", "#e3262d", "mark"),
			new Area("logo", new double[4] { 0.5, 0.0, 1.0, 0.25 }, 2.0, "#ffffff", "#e3262d", "canopy")
		}, new SheetFile[2]
		{
			new SheetFile("x64k.rpf", "levels/gta5/_citye/scentral_01/sc1_05.rpf", "sc1_05_build4_em.ydr"),
			new SheetFile("x64k.rpf", "levels/gta5/_citye/scentral_01/sc1_05.rpf", "sc1_05_stripes.ytd")
		}),
		new Sheet("kt1_16_rss_hc_xerogass_001", "kt1_16_rss_hc_xerogass_001", "xero", new Area[2]
		{
			new Area("mark", new double[4] { 0.0, 0.0, 0.5, 0.5 }, 1.07, "#e9e9e9", "#1aa0b8", "mark"),
			new Area("logo", new double[4] { 0.5, 0.0, 1.0, 0.28 }, 1.79, "#e9e9e9", "#1aa0b8", "wall")
		}, new SheetFile[2]
		{
			new SheetFile("x64l.rpf", "levels/gta5/_cityw/koreatown_01/kt1_16.rpf", "kt1_16_petrol+hidr.ytd"),
			new SheetFile("x64l.rpf", "levels/gta5/_cityw/koreatown_01/kt1_16.rpf", "kt1_16_petrol.ydr")
		}),
		new Sheet("sm_26_garage_sign_0001", "sm_26_garage_sign_0001", "xero", new Area[2]
		{
			new Area("mark", new double[4] { 0.0, 0.0, 0.5, 0.5 }, 1.07, "#ffffff", "#e3262d", "mark"),
			new Area("logo", new double[4] { 0.5, 0.0, 1.0, 0.25 }, 2.06, "#ffffff", "#e3262d", "wall")
		}, new SheetFile[2]
		{
			new SheetFile("x64m.rpf", "levels/gta5/_cityw/santamon_01/sm_26.rpf", "sm_26_gas+hidr.ytd"),
			new SheetFile("x64m.rpf", "levels/gta5/_cityw/santamon_01/sm_26.rpf", "sm_26_gas.ydr")
		}),
		new Sheet("cs1_04_rsl_rb_xero_sign_0001", "cs1_04_rsl_rb_xero_sign_0001", "xero", new Area[1]
		{
			new Area("oval", new double[4] { 0.03, 0.04, 0.97, 0.56 }, 1.56, "#f2f4f6", "#d23a3a", "sign")
		}, new SheetFile[3]
		{
			new SheetFile("x64q.rpf", "levels/gta5/_hills/country_01/cs1_04.rpf", "cs1_04_buildbank.ytd"),
			new SheetFile("x64t.rpf", "levels/gta5/_hills/country_04/cs4_10.rpf", "cs4_10_decal_gas_station001.ydr"),
			new SheetFile("x64u.rpf", "levels/gta5/_hills/country_06/cs6_10.rpf", "cs6_10_details.ydr")
		}),
		new Sheet("sc1_09_rsn_ns_gas02", "sc1_09_rsn_ns_gas02", "globe", new Area[1]
		{
			new Area("band", new double[4] { 0.03, 0.395, 0.97, 0.605 }, 4.48, "#e8e8e8", "#1a1a1a", "sign")
		}, new SheetFile[2]
		{
			new SheetFile("x64o.rpf", "levels/gta5/_hills/cityhills_02/ch2_04.rpf", "ch2_04_pstat.ydr"),
			new SheetFile("x64r.rpf", "levels/gta5/_hills/country_02/cs2_11.rpf", "cs2_11_gasstation_b.ydr")
		})
	};

	public static IReadOnlyList<Station> Stations { get; } = new Station[16]
	{
		new Station("banham", "ltd", -1799.8f, 803.2f, 137.7f, new string[2] { "tf_ltd_gas_sign", "tf_ltd_gas_main" }),
		new Station("calais", "xero", -525.4f, -1211.1f, 17.3f, new string[1] { "kt1_16_rss_hc_xerogass_001" }),
		new Station("chumash", "ron", -2555.3f, 2334.3f, 32.2f, new string[1] { "ch1_04_branding" }),
		new Station("davis", "ron", 175.5f, -1562.1f, 28.3f, new string[1] { "am_gasstation_emissive_sc1" }),
		new Station("grapeseed", "ltd", 1687.3f, 4929.7f, 41.2f, new string[1] { "tf_ltd_gas_cs" }),
		new Station("grove", "ltd", -70.7f, -1761.5f, 28.5f, new string[3] { "tf_ltd_gas_sign_sc", "tf_ltd_gas_main", "sc1_ltd_decal" }),
		new Station("littleSeoul", "ltd", -724f, -935.9f, 18.2f, new string[1] { "sc1_ltd_decal" }),
		new Station("mirrorPark", "ltd", 1181.1f, -330.3f, 68.3f, new string[1] { "sc1_ltd_decal" }),
		new Station("morningwood", "ron", -1436.8f, -276.7f, 45.4f, new string[1] { "am_gasstation_emissive" }),
		new Station("pacificBluffs", "xero", -2096.7f, -319.5f, 12.2f, new string[1] { "sm_26_garage_sign_0001" }),
		new Station("paleto", "xero", -94.2f, 6419.7f, 30.6f, new string[1] { "cs1_04_rsl_rb_xero_sign_0001" }),
		new Station("procopio", "globe", 1701.7f, 6416.5f, 31.8f, new string[1] { "sc1_09_rsn_ns_gas02" }),
		new Station("route68", "xero", 49.6f, 2779.1f, 57f, new string[1] { "cs1_04_rsl_rb_xero_sign_0001" }),
		new Station("sandyShores", "xero", 2005.2f, 3774.4f, 31.4f, new string[1] { "cs1_04_rsl_rb_xero_sign_0001" }),
		new Station("strawberry", "xero", 265.1f, -1261.1f, 28.3f, new string[2] { "sc01_5_rsn_os_xerogass_001_big", "sc01_5_rsn_os_xerogass_em" }),
		new Station("vinewood", "globe", 621f, 268.9f, 102.3f, new string[1] { "sc1_09_rsn_ns_gas02" })
	};

	public static IReadOnlyDictionary<string, string> VanillaSha { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["bh1_33+hi.ytd"] = "0e2c05a18fcf45760f47713925db8209917cb557fad50eee7a2ce14869b0603c",
		["bh1_33.ytd"] = "3623de1d0744586c5815d015c1bd3eb93dac00d7dd624101753f3e381da36468",
		["ch1_04_land+hi.ytd"] = "ce3d8bf24c6b1a9c7edb8659351c5f6e68e9524aae1e451c42850c929360d4ca",
		["ch1_04_land.ytd"] = "47af1bfd920fc44e8be442308d0e943880e50958bc5e03946a7d96f3f7bb32d8",
		["ch1_06c_petrol+hidr.ytd"] = "a0acbd6c34e7934e07b79df1ce91171aecff9dc63cc50506b8da3f7e8255155f",
		["ch1_06c_petrol.ydr"] = "3441e71afbb5925dc69f4b15d4d1d46b8ffc2c26b4c84d2bbbdf009376735bed",
		["ch2_04_pstat.ydr"] = "f27abc2d700b886d7c756206ee0e80ae08772211b2e7eefb67b477bf0645b3c5",
		["cs1_04_buildbank.ytd"] = "136d00cfb132714f56c75326b9cd4b7ae1080b3fbaa488920d2d16e8c969c25d",
		["cs2_01_props_lod.ytd"] = "fea87ac0b993145537917511ce0e7c81922eaf4884776d7d2e7053197bb29ec7",
		["cs2_11_gasstation_b.ydr"] = "cb9402d2f1233fc1acbcf2601dad4ac70c9a95cfedbec5d9ffc8f5d5cf09097b",
		["cs4_10_decal_gas_station001.ydr"] = "06161f93efd1cba05677da4eabdd5b194310fc322f2c832ea1dc2255133cd8cb",
		["cs6_10_details.ydr"] = "943ab856e5bfa9e5f65d81f31e86187432ed8774f66461e1ca21260ec70a468d",
		["id2_21_b_build01.ydr"] = "4dfb4282608c9523dcbee2e34deb90e03b626e7ce3289741e59d8c9ad0e93eb4",
		["id2_21_b_lod.ytd"] = "f58cd44e1da793f34eb0f9377f6be9660f98e9247be2ab52599b59b3264bb166",
		["kt1_11_gas.ydr"] = "cfff826b17ad3eddb78dd3ac96997c3dc9ba061c20994e3efc0830be71ab5f6d",
		["kt1_11_lod.ytd"] = "bb43a5d76964e38e5869ea67b8ceab5e22e94724c8f0a1b035279e00da82a763",
		["kt1_16_petrol+hidr.ytd"] = "34fca0522b51ccc327f9b099505b5b97b53c164b068f0232d31562d19821853c",
		["kt1_16_petrol.ydr"] = "d8ec0e0664f56821eca80a7bffa205950c93de502abb57d949989706a76d6207",
		["prop_grapeseed_sign.ytd"] = "fd3d401f1aca74793976aa9b0e070f065df0e494044fb255e9b1089536287205",
		["sc1_05_build4_em.ydr"] = "cecdab5e7dd7d7f2f74ed1115854cd5063ac5965fbdd94301358f7ccd35da03d",
		["sc1_05_build_4+hidr.ytd"] = "6068a464cbb189d2f509efda3964ee2842b9bee9fa7845255af6b5c223cfe267",
		["sc1_05_build_4.ydr"] = "d4aacfb66bf91bb2c454c5f0e8fe38e9d7df80a2dce0034ce93fc22ead8532fc",
		["sc1_05_stripes.ytd"] = "a8aa07d89e1cb3d7c77eadf4c3fe44456956e9bf828b5fdbaf26d18338404c17",
		["sc1_13_build04_em1.ydr"] = "2dec133d4a0974d396411f557c47f9326f3e80bc390660ceedc663878c5b3213",
		["sc1_21_gas+hidr.ytd"] = "5e2338498c143ae23bb250633410fcfb5d39b7473f14c3fc7a8c02ba396be3e7",
		["sc1_21_gas.ydr"] = "dee80ece44d4e2c90e0729c9a79fd54d8fb2f67a97defa202f0748a0e26cbd95",
		["sc1_21_lod.ytd"] = "66a88126336e404856ab6c8715596bf25ecefb7ab494c2f95b90f1531d9ac400",
		["sm_26_gas+hidr.ytd"] = "aa0358a15c8a64bfca74fc1925295bc319a2e6a61ffe07e71fcfa81daf673be8",
		["sm_26_gas.ydr"] = "023a05d0c52de62d9526123f0e10d5b4904082f02e2b05c2328d4fc63cb64aec"
	};

	public static Brand? BrandById(string? id)
	{
		return Brands.FirstOrDefault((Brand b) => string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase));
	}

	public static Sheet? SheetById(string? id)
	{
		return Sheets.FirstOrDefault((Sheet s) => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
	}

	public static (Sheet Sheet, Area Area)? AreaById(string? id)
	{
		if (string.IsNullOrEmpty(id))
		{
			return null;
		}
		foreach (Sheet sheet in Sheets)
		{
			foreach (Area area in sheet.Areas)
			{
				if (string.Equals(AreaKey(sheet, area), id, StringComparison.OrdinalIgnoreCase))
				{
					return (sheet, area);
				}
			}
		}
		return null;
	}

	public static string AreaKey(Sheet s, Area a)
	{
		return s.Id + "#" + a.Id;
	}

	public static IEnumerable<Sheet> SheetsOf(string brand)
	{
		return Sheets.Where((Sheet s) => string.Equals(s.Brand, brand, StringComparison.OrdinalIgnoreCase));
	}

	public static IEnumerable<Station> StationsOf(string brand)
	{
		return Stations.Where((Station s) => string.Equals(s.Brand, brand, StringComparison.OrdinalIgnoreCase));
	}
}
