using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Flags;

public static class FlagCatalog
{
	public sealed record Place(float X, float Y, float Z, string Model, string Ymap);

	public sealed record Kind(string Id, string Sheet, string Group, int Count, bool Big, IReadOnlyList<Place> Places);

	public const string GroupCountries = "countries";

	public const string GroupCity = "city";

	public const string GroupServices = "services";

	private static readonly (string Id, string Sheet, string Group, bool Big, string[] Models)[] Table = new (string, string, string, bool, string[])[17]
	{
		("us", "prop_flag_us", "city", false, new string[5] { "prop_flag_us", "prop_flag_us_s", "prop_flag_usboat", "prop_flagpole_2b", "prop_flag_us_r" }),
		("sa", "prop_flag_sanandreas", "city", false, new string[2] { "prop_flag_sa", "prop_flag_sa_s" }),
		("ls", "prop_flag_lossantos", "city", false, new string[3] { "prop_flag_ls", "prop_flag_ls_s", "prop_flagpole_2c" }),
		("lsservices", "prop_flag_lossantosservices", "services", false, new string[2] { "prop_flag_lsservices", "prop_flag_lsservices_s" }),
		("lsfd", "prop_flag_lsfd", "services", false, new string[2] { "prop_flag_lsfd", "prop_flag_lsfd_s" }),
		("sapd", "prop_flag_sapd", "services", false, new string[2] { "prop_flag_sapd", "prop_flag_sapd_s" }),
		("sheriff", "prop_flag_sheriff", "services", false, new string[2] { "prop_flag_sheriff", "prop_flag_sheriff_s" }),
		("canada", "prop_flag_canada", "countries", false, new string[2] { "prop_flag_canada", "prop_flag_canada_s" }),
		("uk", "prop_flag_uk", "countries", false, new string[2] { "prop_flag_uk", "prop_flag_uk_s" }),
		("scotland", "prop_flag_scotland", "countries", false, new string[2] { "prop_flag_scotland", "prop_flag_scotland_s" }),
		("russia", "prop_flag_russia", "countries", false, new string[2] { "prop_flag_russia", "prop_flag_russia_s" }),
		("mexico", "prop_flag_mexico", "countries", true, new string[3] { "prop_flag_mexico", "prop_flag_mexico_s", "prop_flag_s" }),
		("ireland", "prop_flag_ireland", "countries", true, new string[2] { "prop_flag_ireland", "prop_flag_ireland_s" }),
		("france", "prop_flag_france", "countries", true, new string[2] { "prop_flag_france", "prop_flag_france_s" }),
		("eu", "prop_flag_eu", "countries", false, new string[2] { "prop_flag_eu", "prop_flag_eu_s" }),
		("japan", "prop_flag_japan", "countries", false, new string[2] { "prop_flag_japan", "prop_flag_japan_s" }),
		("germany", "prop_flag_germany", "countries", false, new string[2] { "prop_flag_german", "prop_flag_german_s" })
	};

	private static readonly Lazy<IReadOnlyList<Kind>> LazyKinds = new Lazy<IReadOnlyList<Kind>>(() =>
	{
		Dictionary<string, IReadOnlyList<Place>> byKind = PlaceRows.GroupBy(((string Kind, float X, float Y, float Z, string Model, string Ymap) p) => p.Kind, StringComparer.OrdinalIgnoreCase).ToDictionary((Func<IGrouping<string, (string, float, float, float, string, string)>, string>)((IGrouping<string, (string Kind, float X, float Y, float Z, string Model, string Ymap)> g) => g.Key), (Func<IGrouping<string, (string, float, float, float, string, string)>, IReadOnlyList<Place>>)((IGrouping<string, (string Kind, float X, float Y, float Z, string Model, string Ymap)> g) => g.Select(((string Kind, float X, float Y, float Z, string Model, string Ymap) p) => new Place(p.X, p.Y, p.Z, p.Model, p.Ymap)).ToList()), (IEqualityComparer<string>?)StringComparer.OrdinalIgnoreCase);
		return Table.Select(((string Id, string Sheet, string Group, bool Big, string[] Models) t) =>
		{
			IReadOnlyList<Place> readOnlyList2;
			if (!byKind.TryGetValue(t.Id, out var value))
			{
				IReadOnlyList<Place> readOnlyList = Array.Empty<Place>();
				readOnlyList2 = readOnlyList;
			}
			else
			{
				readOnlyList2 = value;
			}
			IReadOnlyList<Place> readOnlyList3 = readOnlyList2;
			return new Kind(t.Id, t.Sheet, t.Group, readOnlyList3.Count, t.Big, readOnlyList3);
		}).ToList();
	});

	private static readonly Lazy<IReadOnlyDictionary<string, string>> LazySha = new Lazy<IReadOnlyDictionary<string, string>>(() => VanillaShaRows.ToDictionary(((string File, string Sha) r) => r.File, ((string File, string Sha) r) => r.Sha, StringComparer.OrdinalIgnoreCase));

	public const string Dictionary = "prop_flags.ytd";

	private static readonly (string Kind, float X, float Y, float Z, string Model, string Ymap)[] PlaceRows = new (string, float, float, float, string, string)[142]
	{
		("us", -3149.87f, 1110.98f, 28.82f, "prop_flag_us", "ch1_11_strm_1"),
		("us", -3041.9f, 484.82f, 15.3f, "prop_flag_us", "ch1_02_strm_2"),
		("us", -3023.9f, 55.57f, 20.71f, "prop_flag_us", "ch1_01_strm_1"),
		("us", -2332.25f, 3275.64f, 38.29f, "prop_flag_us", "cs3_07_strm_4"),
		("us", -2321.03f, 3269f, 38.25f, "prop_flag_us", "cs3_07_strm_4"),
		("us", -2306.91f, 3390.27f, 39.42f, "prop_flag_us", "cs3_07_strm_5"),
		("us", -2259.31f, 3315.66f, 38.39f, "prop_flag_us", "cs3_07_strm_5"),
		("us", -2253.06f, 3326.6f, 38.39f, "prop_flag_us", "cs3_07_strm_5"),
		("us", -1860.8f, 3223.87f, 38.4f, "prop_flag_us", "cs3_07_strm_12"),
		("us", -1833.96f, 3297.05f, 38.4f, "prop_flag_us", "cs3_07_strm_12"),
		("us", -1808.42f, -1205.86f, 41f, "prop_flag_us", "sm_22_long_0"),
		("us", -1796.1f, 3158.03f, 38.3f, "prop_flag_us", "cs3_07_strm_8"),
		("us", -1785.19f, 3151.78f, 38.3f, "prop_flag_us", "cs3_07_strm_8"),
		("us", -1777.66f, 3175.87f, 38.38f, "prop_flag_us", "cs3_07_strm_8"),
		("us", -1750.82f, 3249.05f, 38.38f, "prop_flag_us", "cs3_07_strm_13"),
		("us", -1707.53f, 3004.94f, 38.17f, "prop_flag_us", "cs3_07_strm_14"),
		("us", -1696.57f, -1095.13f, 26.73f, "prop_flag_us", "sm_22_strm_0"),
		("us", -1655.33f, -997.71f, 21.74f, "prop_flag_us", "sm_22_strm_2"),
		("us", -1646.52f, -987.26f, 21.74f, "prop_flag_us", "sm_22_strm_3"),
		("us", -1616.24f, -1089.09f, 35.85f, "prop_flag_us", "sm_22_strm_4"),
		("us", -1589.01f, 2794.11f, 25.06f, "prop_flag_us", "cs3_07_strm_17"),
		("us", -1490.55f, -1022.63f, 15.44f, "prop_flag_us", "vb_35_strm_0"),
		("us", -1382.6f, -977.11f, 19.15f, "prop_flag_us", "vb_01_strm_0"),
		("us", -1379.96f, 55.55f, 65.7f, "prop_flag_us", "bh1_43_strm_0"),
		("us", -1320.28f, 78.96f, 66.09f, "prop_flag_us", "bh1_43_strm_0"),
		("us", -1317.29f, 2506.25f, 33.3f, "prop_flag_us", "ch1_04b_strm_1"),
		("us", -1309.45f, -1532.29f, 12.82f, "prop_flag_us", "vb_34_strm_1"),
		("us", -1271.64f, 319.99f, 101.72f, "prop_flag_us", "bh1_44_strm_0"),
		("us", -1203.89f, -140.92f, 59.17f, "prop_flag_us", "bh1_40_strm_0"),
		("us", -1203.1f, -1793.46f, 21.37f, "prop_flag_us", "vb_34_strm_0"),
		("us", -1188.23f, -1418.08f, 21.55f, "prop_flag_us", "vb_27_strm_0"),
		("us", -1182.64f, -1414.16f, 21.55f, "prop_flag_us", "vb_27_strm_0"),
		("us", -1176.84f, -1410.21f, 21.55f, "prop_flag_us", "vb_27_strm_0"),
		("us", -1112.55f, -841.95f, 27.64f, "prop_flag_us", "vb_04_strm_0"),
		("us", -1106.55f, -849.5f, 27.64f, "prop_flag_us", "vb_04_strm_0"),
		("us", -1081.24f, -793.04f, 25.52f, "prop_flag_us", "vb_04_strm_0"),
		("us", -955.82f, -1339.9f, 12.76f, "prop_flag_us", "vb_38_strm_0"),
		("us", -953.3f, -1182.87f, 12.43f, "prop_flag_us", "vb_24_strm_0"),
		("us", -936.65f, -1188.83f, 12.43f, "prop_flag_us", "vb_24_strm_0"),
		("us", -934.52f, -269.72f, 58.1f, "prop_flag_us", "bh1_07_long_0"),
		("us", -930.41f, -271.79f, 58.23f, "prop_flag_us", "bh1_07_long_0"),
		("us", -926.84f, -1183.28f, 12.43f, "prop_flag_us", "vb_24_strm_0"),
		("us", -926.01f, -274.05f, 58.1f, "prop_flag_us", "bh1_07_long_0"),
		("us", -923.24f, -276.84f, 58.36f, "prop_flag_us", "bh1_07_long_0"),
		("us", -917.23f, -1177.84f, 12.43f, "prop_flag_us", "vb_24_strm_0"),
		("us", -834.49f, -1206.22f, 19.62f, "prop_flag_us", "vb_38_strm_1"),
		("us", -830.27f, -344.16f, 47.09f, "prop_flag_us", "bh1_08_strm_0"),
		("us", -809.84f, -1391.12f, 12.69f, "prop_flag_us", "vb_38_strm_3"),
		("us", -781.42f, 300.68f, 92.88f, "prop_flag_us", "ss1_11_strm_0"),
		("us", -780.91f, -36.57f, 50.93f, "prop_flag_us", "bh1_49_strm_0"),
		("us", -603.46f, 25.5f, 50.79f, "prop_flag_us", "ss1_02_strm_0"),
		("us", -555.41f, -252.57f, 45.22f, "prop_flag_us", "bh1_21_strm_0"),
		("us", -430.94f, 5993.07f, 40.29f, "prop_flag_us", "cs1_16_strm_2"),
		("us", -387.65f, 6131.83f, 43.54f, "prop_flag_us", "cs1_06_strm_0"),
		("us", -328.82f, 6072.71f, 37.44f, "prop_flag_us", "cs1_06_strm_2"),
		("us", -306.06f, 634.73f, 181.93f, "prop_flag_us", "ch2_08_strm_2"),
		("us", -133.34f, 6455.59f, 40.72f, "prop_flag_us", "cs1_04_strm_0"),
		("us", -8.22f, 6552.72f, 36.03f, "prop_flag_us", "cs1_03_strm_0"),
		("us", 1.18f, 6617.06f, 35.05f, "prop_flag_us", "cs1_03_strm_1"),
		("us", 34.78f, 6599.79f, 37.7f, "prop_flag_us", "cs1_03_long_0"),
		("us", 122.27f, 6395.48f, 41.85f, "prop_flag_us", "cs1_02_strm_1"),
		("us", 225f, -1647.82f, 41.39f, "prop_flag_us", "sc1_23_strm_1"),
		("us", 228.8f, 3183.24f, 51.38f, "prop_flag_us", "cs4_13_long_0"),
		("us", 233.46f, -1081.63f, 48.15f, "prop_flag_us", "dt1_24_strm_0"),
		("us", 421.14f, -970.79f, 39.82f, "prop_flag_us", "dt1_19_strm_0"),
		("us", 421.22f, -1007.51f, 39.83f, "prop_flag_us", "dt1_19_strm_0"),
		("us", 468.11f, -97.61f, 129.09f, "prop_flag_us", "hw1_09_strm_0"),
		("us", 485.28f, -970.83f, 38.16f, "prop_flag_us", "dt1_19_strm_0"),
		("us", 577.13f, 2717.15f, 50.49f, "prop_flag_us", "cs4_13_strm_1"),
		("us", 628.68f, 2720.87f, 50.49f, "prop_flag_us", "cs4_13_strm_1"),
		("us", 644.01f, 7.81f, 90.31f, "prop_flag_us", "hw1_09_strm_0"),
		("us", 801.63f, -2998.63f, 35.15f, "prop_flag_us", "po1_06_strm_3"),
		("us", 805.72f, -2135.68f, 37.25f, "prop_flag_us", "bkr_id1_09_strm_0"),
		("us", 823.34f, -1283.99f, 34.71f, "prop_flag_us", "id2_07_strm_0"),
		("us", 835.57f, -1023.72f, 38.46f, "prop_flag_us", "id2_13_strm_0"),
		("us", 892.59f, 2324.67f, 55.55f, "prop_flag_us", "cs6_02_strm_0"),
		("us", 905.94f, 2319.93f, 54.71f, "prop_flag_us", "cs6_02_strm_0"),
		("us", 969.33f, 2234.48f, 52.34f, "prop_flag_us", "cs6_02_strm_0"),
		("us", 974.88f, 2236.6f, 52.33f, "prop_flag_us", "cs6_02_strm_0"),
		("us", 1057.17f, -777.39f, 64.32f, "prop_flag_us", "id2_21_strm_1"),
		("us", 1080.87f, 2102.78f, 59.49f, "prop_flag_us", "cs6_02_strm_2"),
		("us", 1094.29f, 2139.39f, 60.89f, "prop_flag_us", "cs6_02_strm_2"),
		("us", 1126.99f, 2153.12f, 77.84f, "prop_flag_us", "cs6_02_strm_2"),
		("us", 1201.85f, -580.99f, 73.02f, "prop_flag_us", "id2_21_f_strm_0"),
		("us", 1399.35f, 2155.48f, 102.74f, "prop_flag_us", "cs6_05_strm_1"),
		("us", 1821.64f, 3898.32f, 38.82f, "prop_flag_us", "cs4_08_long_0"),
		("us", 1851.01f, 2589.67f, 51.07f, "prop_flag_us", "cs6_04_strm_3"),
		("us", 1851.05f, 2582.08f, 51f, "prop_flag_us", "cs6_04_strm_3"),
		("us", 1868.55f, 3689.63f, 42.15f, "prop_flag_us", "cs4_10_long_0"),
		("us", 1875.87f, 3909.42f, 38.44f, "prop_flag_us", "cs4_08_strm_1"),
		("us", 1908.47f, 3933.37f, 37.69f, "prop_flag_us", "cs4_08_strm_1"),
		("us", 2750.21f, 3471.79f, 79.51f, "prop_flag_us", "cs4_02_strm_7"),
		("us", -3257.7f, 3923.53f, 45.99f, "prop_flag_us_s", "m24_1_carrier"),
		("us", 100.49f, -702.51f, 56.4f, "prop_flag_us_s", "dt1_05_strm_0"),
		("us", 3087.52f, -4702.33f, 45.99f, "prop_flag_us_s", "carrier"),
		("us", -2018.54f, -1039.71f, 6.93f, "prop_flag_usboat", "smboat"),
		("us", -1363.81f, 6734.26f, 6.93f, "prop_flag_usboat", "gr_heist_yacht2"),
		("us", -2969.42f, 481.34f, 28.03f, "prop_flagpole_2b", "ch1_01_strm_5"),
		("us", -690.46f, -383.97f, 67.56f, "prop_flagpole_2b", "bh1_09_strm_0"),
		("us", -567.83f, -388.96f, 43.46f, "prop_flagpole_2b", "bh1_18_strm_0"),
		("us", 377.77f, -2145.3f, 26.14f, "prop_flagpole_2b", "sc1_33_strm_2"),
		("us", 1694.73f, 3579.11f, 43.96f, "prop_flagpole_2b", "cs4_09_strm_0"),
		("us", 2532.88f, -319.47f, 120.73f, "prop_flagpole_2b", "ch3_04_strm_2"),
		("us", 2532.91f, -448.56f, 120.71f, "prop_flagpole_2b", "ch3_04_strm_2"),
		("us", 3320.69f, 5165.85f, 26.63f, "prop_flagpole_2b", "cs2_08_strm_2"),
		("sa", -1610.56f, 181.34f, 68.3f, "prop_flag_sa", "bh1_35_strm_0"),
		("sa", -1385.06f, -973.58f, 19.16f, "prop_flag_sa", "vb_01_strm_0"),
		("sa", -1316.95f, 2509.32f, 31.76f, "prop_flag_sa", "ch1_04b_strm_1"),
		("sa", -555.71f, -257.72f, 44.84f, "prop_flag_sa", "bh1_21_strm_0"),
		("sa", 620.01f, -2674.1f, 61.93f, "prop_flag_sa", "po1_05_strm_5"),
		("sa", 964.7f, -2613.39f, 63.53f, "prop_flag_sa", "po1_05_strm_6"),
		("sa", 1127.22f, 2144.6f, 77.84f, "prop_flag_sa", "cs6_02_strm_2"),
		("sa", 2750.21f, 3471.79f, 77.23f, "prop_flag_sa", "cs4_02_strm_7"),
		("ls", -838.03f, -1210.32f, 19.72f, "prop_flag_ls", "vb_38_strm_0"),
		("lsservices", 823.34f, -1279.75f, 34.71f, "prop_flag_lsservices", "id2_07_strm_0"),
		("lsservices", 89.75f, -714.24f, 56.17f, "prop_flag_lsservices_s", "dt1_05_strm_0"),
		("lsservices", 121.31f, -699.52f, 56.33f, "prop_flag_lsservices_s", "dt1_05_strm_0"),
		("lsfd", -667.45f, -75.1f, 46.65f, "prop_flag_lsfd", "bh1_20_strm_0"),
		("lsfd", -387.65f, 6131.83f, 41.21f, "prop_flag_lsfd", "cs1_06_strm_0"),
		("sapd", -1634.12f, -1014.25f, 22.78f, "prop_flag_sapd", "sm_22_strm_2"),
		("sapd", 1125.94f, 2147.14f, 77.84f, "prop_flag_sapd", "cs6_02_strm_2"),
		("sheriff", -558.62f, -139.23f, 47.31f, "prop_flag_sheriff", "bh1_20_strm_0"),
		("sheriff", -433.07f, 5991.28f, 40.29f, "prop_flag_sheriff", "cs1_16_strm_2"),
		("sheriff", 1858.57f, 3681.88f, 39.31f, "prop_flag_sheriff_s", "cs4_10_strm_0"),
		("canada", -1337.12f, 45.98f, 64.49f, "prop_flag_canada", "bh1_43_strm_0"),
		("canada", -572.66f, -388.96f, 43.47f, "prop_flag_canada", "bh1_18_strm_0"),
		("canada", 789.86f, -3016.25f, 14.37f, "prop_flag_canada", "po1_06_strm_2"),
		("uk", -3018.2f, 52.23f, 20.71f, "prop_flag_uk", "ch1_01_strm_1"),
		("uk", -1337.98f, 56.48f, 64.49f, "prop_flag_uk", "bh1_43_strm_0"),
		("uk", 779.57f, -3003.21f, 14.37f, "prop_flag_uk", "po1_06_strm_3"),
		("scotland", -3012.41f, 48.79f, 20.71f, "prop_flag_scotland", "ch1_01_strm_1"),
		("scotland", -1368.65f, -1082.1f, 11.16f, "prop_flag_scotland", "vb_08_strm_0"),
		("scotland", -1211.25f, -137.86f, 59.54f, "prop_flag_scotland", "bh1_40_strm_0"),
		("russia", -1337.48f, 51.23f, 64.5f, "prop_flag_russia", "bh1_43_strm_0"),
		("russia", 818.93f, -3015.57f, 14.37f, "prop_flag_russia", "po1_06_strm_2"),
		("mexico", -1338.91f, 66.94f, 64.48f, "prop_flag_mexico", "bh1_43_strm_0"),
		("mexico", 785.96f, -3009.83f, 14.37f, "prop_flag_mexico", "po1_06_strm_2"),
		("ireland", 807.68f, -3015.52f, 14.37f, "prop_flag_ireland", "po1_06_strm_2"),
		("france", 796.83f, -3015.25f, 14.37f, "prop_flag_france", "po1_06_strm_2"),
		("eu", -1338.46f, 61.72f, 64.48f, "prop_flag_eu", "bh1_43_strm_0"),
		("japan", -1339.41f, 72.17f, 64.49f, "prop_flag_japan", "bh1_43_strm_0"),
		("germany", -841.4f, -1214.51f, 19.54f, "prop_flag_german", "vb_38_strm_0")
	};

	private static readonly (string File, string Sha)[] VanillaShaRows = new (string, string)[40]
	{
		("prop_flagpole_2b.yft", "688e6a8b4802b4cc5c7db982775bc24b6cedbd7e01f6b1177abeecd35437cb78"),
		("prop_flagpole_2c.yft", "e5791d0c3765d4095e79f53fc757d6185ff00ad9dd15e691a5278ff3e005101a"),
		("prop_flags.ytd", "cc0b04f113c9bfcec28cfede7a37bd95329f7855ee9f1bb72418ed503f588b59"),
		("prop_flag_canada.yft", "b0a406da20208454096a26586b11f1af5d09c790c1ee379171e6dbeedc04b76b"),
		("prop_flag_canada_s.yft", "ef1deab3549115558983bc6babbaf350b3ef29b5b725b479999acca35adf06e8"),
		("prop_flag_eu.yft", "5ae9cd2ec6b8c394b5472ce7a2482644f8d0d90da74e22d95edfecd16f3bba74"),
		("prop_flag_eu_s.yft", "4b812c93bf718b0c2172e6fdf429633bf4a2e60ea6434ba778132fb3526fde9c"),
		("prop_flag_france.yft", "fecc2c9867cf64ce53c36d649e503788d40d2b0d66ca5d23e47ddf7e1005b427"),
		("prop_flag_france_s.yft", "4f883ab4d287090b513f6c0a5e1e0687a6b6c2db36e30439780c401cb5110630"),
		("prop_flag_german.yft", "88aaf4850351aa20773d0c1f342a6a7a2bb71d23924f2ee67b15ba8d40e2427f"),
		("prop_flag_german_s.yft", "ffa6643f40f4b72d5518a28f37498571c4ba2e88b29f9fc04ff589dc316168ab"),
		("prop_flag_ireland.yft", "9cf4d40fb5bea7b1971b6587e411cbd3ad0e15722a87c5eb3a35f3f909902dda"),
		("prop_flag_ireland_s.yft", "1a4caeecad831f8804d628d635c5f523a2e48f3eb0ad825326e1b3e7249b9c85"),
		("prop_flag_japan.yft", "cfdb4dcf5a2161abbe1221ef1444fd6764d4e0242c3688a15df502c3c5ddfc66"),
		("prop_flag_japan_s.yft", "d1493781c54cac08ccdc6fc8627fa6927992b16ec9f7f373517157693acb320f"),
		("prop_flag_ls.yft", "daadbc0c5151e154befd817f0710a950e56379593d7af6cdf5021d21ffdf78a1"),
		("prop_flag_lsfd.yft", "6ba6cd3baf32da9afb1a5c6772246c527799385d1189441a84bf9b68181663f0"),
		("prop_flag_lsfd_s.yft", "41815aa03ee99c5f0cc49d45f7c6e724f49134d4a74ba75017c42201fd17b03f"),
		("prop_flag_lsservices.yft", "f2624dd3ec471892751eda0a4729c3a1574aa21795d8a3f309349a27447fbb16"),
		("prop_flag_lsservices_s.yft", "8947e4b46a68d3d0cf6958e84294c87b0109e4487965c9e3947b85c1baeeef7d"),
		("prop_flag_ls_s.yft", "5516c773a3743324e210138d004f069b9d6ec8a6a6101aaaa276a50d51ebd93a"),
		("prop_flag_mexico.yft", "8c61bcec9dce84341eb019165799024be900194e58b1c776e5b49588e87c6790"),
		("prop_flag_mexico_s.yft", "5bdc9562bd2dfb28fde6c0a162ec530381913d53b5bbe2a073e5a04602a287d9"),
		("prop_flag_russia.yft", "ca66c3a6a775f2434676affde3622378f9383d1d65ec43efd9b6529867a2530c"),
		("prop_flag_russia_s.yft", "0e7d44c7d96c88ecc5fddeda23e1b332bbd2fc9a9d566bf513f38ee1570fede5"),
		("prop_flag_s.yft", "e9ed9bec1f966dde637614397a2b249086208b64147a484282e2499c8e181772"),
		("prop_flag_sa.yft", "8d836e191e64e2dd88a74d705a29982e8c45db2fce4a6e35088d3f629cc99a14"),
		("prop_flag_sapd.yft", "70e23d93b256531003db7628b188bdea9c6df222828da86229b5ec2a90bb318d"),
		("prop_flag_sapd_s.yft", "c4a8759f97d099db4c232a6aa3cfb8153fc8eb397a32fed2e2ff3a73f644f080"),
		("prop_flag_sa_s.yft", "67f5a9dace33b7256cd56ed119b4730fa2abedb916f2c6ffc3f5473b17a28b16"),
		("prop_flag_scotland.yft", "2eb4e82e6fd33997379cf1720843e5138205e5f9ec8746d7ae1cff4d74be089a"),
		("prop_flag_scotland_s.yft", "26aa1c10d76046ad8ed23ebaad319851b1a375dedcad47608b2ed9fcfb40efd7"),
		("prop_flag_sheriff.yft", "e26d43fcc644a75a93c92a860d8d943bbb13b6c7c8d27e04767342badc0fb326"),
		("prop_flag_sheriff_s.yft", "6e3335fd971af377bc7f516d7cd0d5f750682ebff19f0e65a71bce0c74bfa8a5"),
		("prop_flag_uk.yft", "25d8d4428bbe30ebce8315306f940733a374d765ebb69dac69abd9e1045ea389"),
		("prop_flag_uk_s.yft", "e10ad7945ededc187d565b7e826098630f213b84eb5e9ea7537bdc7be77ed56b"),
		("prop_flag_us.yft", "af5f74ff512cc959b776504c041e904c41f34b814053d927c8d156c6799bf3a3"),
		("prop_flag_usboat.yft", "8bae373b662ca4c636095b57bbec1f8ce335803ffbc20108769a2e45b7998fc4"),
		("prop_flag_us_r.yft", "266a852a17bdde5e37f592ef305a29e2802698218fb318b00610eb95a34be45e"),
		("prop_flag_us_s.yft", "6b7d6066d5cb5dee53ec6b32957e8df317defbbbc2c74d511f9d2ff2dcc03439")
	};

	public static IReadOnlyList<Kind> Kinds => LazyKinds.Value;

	public static Regex FileSignature { get; } = new Regex("^(prop_flag_[a-z0-9_]+[.]yft|prop_flagpole_2[bc][.]yft|prop_flags[.]ytd)$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static IReadOnlyDictionary<string, string> VanillaSha => LazySha.Value;

	public static Kind? ById(string id)
	{
		return Kinds.FirstOrDefault((Kind k) => k.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
	}

	public static Kind? BySheet(string sheet)
	{
		return Kinds.FirstOrDefault((Kind k) => k.Sheet.Equals(sheet, StringComparison.OrdinalIgnoreCase));
	}

	public static IReadOnlyList<string> ModelsOf(string id)
	{
		return Table.FirstOrDefault(((string Id, string Sheet, string Group, bool Big, string[] Models) t) => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).Models ?? Array.Empty<string>();
	}

	public static string? KindOfModel(string model)
	{
		(string, string, string, bool, string[])[] table = Table;
		for (int i = 0; i < table.Length; i++)
		{
			(string, string, string, bool, string[]) tuple = table[i];
			if (tuple.Item5.Any((string m) => m.Equals(model, StringComparison.OrdinalIgnoreCase)))
			{
				return tuple.Item1;
			}
		}
		return null;
	}
}
