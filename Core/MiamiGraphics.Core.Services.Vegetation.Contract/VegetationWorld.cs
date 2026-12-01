using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public static class VegetationWorld
{
	public static readonly IReadOnlyList<string> AreaIds = new string[9] { "city", "vinewood", "chumash", "tataviam", "harmony", "zancudo", "desert", "grapeseed", "paleto" };

	public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> AreaCodes = new Dictionary<string, IReadOnlyList<string>>
	{
		["city"] = new string[14]
		{
			"ap1", "bh1", "bt1", "dt1", "hw1", "id1", "id2", "kt1", "po1", "sc1",
			"sm", "sp1", "ss1", "vb"
		},
		["vinewood"] = new string[1] { "ch2" },
		["chumash"] = new string[1] { "ch1" },
		["tataviam"] = new string[1] { "ch3" },
		["harmony"] = new string[1] { "cs6" },
		["zancudo"] = new string[1] { "cs3" },
		["desert"] = new string[2] { "cs4", "cs5" },
		["grapeseed"] = new string[1] { "cs2" },
		["paleto"] = new string[1] { "cs1" }
	};

	private static readonly Dictionary<string, string> AreaByCode = AreaIds.SelectMany((string id) => AreaCodes[id].Select((string code) => (code: code, id: id))).ToDictionary(((string code, string id) p) => p.code, ((string code, string id) p) => p.id, StringComparer.Ordinal);

	public static readonly IReadOnlyList<(string Id, Regex Pattern)> Species = new (string, Regex)[16]
	{
		("pine", Rx("pine|conifer")),
		("cedar", Rx("cedar")),
		("palm", Rx("palm")),
		("birch", Rx("birch")),
		("oak", Rx("oak")),
		("cypress", Rx("cypress")),
		("olive", Rx("olive")),
		("mesquite", Rx("mquite|mesquite")),
		("ficus", Rx("ficus")),
		("joshua", Rx("joshua|yucca")),
		("maple", Rx("maple")),
		("eucalyptus", Rx("eucalyp")),
		("willow", Rx("willow")),
		("bush", Rx("bush|shrub|hedge|scrub")),
		("plant", Rx("agave|aloe|cactus|plant|fern|ivy|flower|veg")),
		("tree", Rx("tree|forest|dead"))
	};

	public static readonly IReadOnlyList<string> AllSpecies = Species.Select(((string Id, Regex Pattern) s) => s.Id).ToArray();

	public static readonly IReadOnlyList<string> SortedSpecies = AllSpecies.OrderBy((string s) => s, StringComparer.Ordinal).ToList();

	public static readonly IReadOnlyList<string> PaintableSpecies = AllSpecies.Where((string id) => id != "bush").ToArray();

	public const int SaltFlower = 3856;

	public const int SaltFlowerKind = 3857;

	public static readonly IReadOnlyList<FlowerKindInfo> FlowerKinds = new FlowerKindInfo[9]
	{
		Flower("poppy", "proc_meadowpoppy_01", "nxg_proc_sl_meadowmix_poppy", "ng_ip_plants", "#f08a2a", new float[3] { 0.5f, 1.2f, 0.3f }, new byte[3] { 114, 114, 89 }),
		Flower("lupin", "proc_lupins_01", "nxg_proc_sl_lupins_01", "ng_ip_plants", "#8a63d2", new float[3] { 0.5f, 0.9f, 0.4f }, new byte[3] { 111, 110, 87 }),
		Flower("dandelion", "proc_grassdandelion01", "nxg_proc_sl_dandelion_01", "ng_ip_plants", "#f2cf2e", new float[3] { 0.6f, 0.9f, 0.2f }, new byte[3] { 122, 119, 96 }),
		Flower("meadow", "proc_meadowmix_01", "nxg_proc_sl_meadowmix_01", "ng_ip_plants", "#b765c9", new float[3] { 0.5f, 1.2f, 0.3f }, new byte[3] { 117, 115, 91 }),
		Flower("quinine", "proc_wildquinine", "nxg_proc_sl_wildquinine_01", "ng_ip_plants", "#f1f0e6", new float[3] { 0.5f, 0.9f, 0.2f }, new byte[3] { 115, 114, 90 }),
		Flower("daisy", "prop_flowerweed_005_a", "nxg_proc_sl_flowerweed_005", "ng_ip_forest", "#f4efd8", new float[3] { 0.8f, 1f, 0.2f }, new byte[3] { 104, 98, 75 }),
		Flower("paintbrush", "proc_indian_pbrush_01", "nxg_proc_sl_indianpaintbrush_01", "ng_ip_dry_bushes", "#e2462c", new float[3] { 0.6f, 1f, 0.2f }, new byte[3] { 144, 134, 112 }),
		Flower("brittlebush", "proc_brittlebush_01", "nxg_proc_sl_brittlebush_01", "ng_ip_dry_bushes", "#f4d02a", new float[3] { 0.6f, 1f, 0.2f }, new byte[3] { 132, 127, 104 }),
		Flower("sage", "proc_desert_sage_01", "nxg_proc_sl_desertsage_01", "ng_ip_dry_bushes", "#a07cc8", new float[3] { 0.7f, 1f, 0.2f }, new byte[3] { 143, 134, 113 })
	};

	public static readonly IReadOnlyList<string> FlowerKindIds = FlowerKinds.Select((FlowerKindInfo k) => k.Id).ToArray();

	private static readonly Dictionary<string, FlowerKindInfo> FlowerById = FlowerKinds.ToDictionary((FlowerKindInfo k) => k.Id, StringComparer.Ordinal);

	private static readonly HashSet<uint> FlowerHashes = FlowerKinds.Select((FlowerKindInfo k) => k.Hash).ToHashSet();

	public static readonly IReadOnlyList<string> SmallGrassModels = new string[20]
	{
		"proc_grasses01", "proc_grasses01b", "proc_grassplantmix_01", "proc_grassplantmix_02", "proc_grassfronds01", "proc_forest_grass01", "urbangrngrass_01", "urbangrnfrnds_01", "proc_drygrasses01", "proc_drygrasses01b",
		"proc_drygrassfronds01", "proc_dryplantsgrass_01", "proc_dryplantsgrass_02", "urbandrygrass_01", "urbandryfrnds_01", "prop_grass_ca", "prop_grass_da", "prop_tall_grass_ba", "prop_grass_001_a", "prop_tall_drygrass_aa"
	};

	private static readonly HashSet<uint> SmallGrass = SmallGrassModels.Select(VegetationColour.Joaat).ToHashSet();

	public static readonly FlowerChoice PlainGrass = new FlowerChoice("grass", VegetationColour.Joaat("proc_grasses01"), new float[3] { 0.4f, 0.8f, 0.2f }, new byte[3] { 110, 110, 86 });

	public static readonly IReadOnlyList<string> NonPlantBatchModels = new string[12]
	{
		"proc_stones_01", "proc_stones_02", "proc_stones_03", "proc_stones_04", "proc_stones_05", "proc_stones_06", "prop_log_aa", "prop_log_ab", "prop_log_ac", "prop_log_ad",
		"prop_log_ae", "prop_log_af"
	};

	private static readonly HashSet<uint> NonPlant = NonPlantBatchModels.Select(VegetationColour.Joaat).ToHashSet();

	public static readonly IReadOnlyList<TreeKindInfo> TreeKinds = new TreeKindInfo[15]
	{
		Tree("palm", "palm", "prop_palm_sm_01a", "prop_palm_sm_01d", "prop_palm_sm_01e", "prop_palm_sm_01f", "prop_palm_med_01a", "prop_palm_med_01b", "prop_palm_med_01c", "prop_palm_med_01d", "prop_palm_fan_02_a", "prop_palm_fan_02_b", "prop_palm_fan_03_a", "prop_palm_fan_03_b", "prop_palm_fan_03_c", "prop_palm_fan_03_d", "prop_palm_fan_04_a", "prop_palm_fan_04_b", "prop_palm_fan_04_c", "prop_palm_fan_04_d", "prop_palm_huge_01a", "prop_palm_huge_01b", "prop_fan_palm_01a"),
		Tree("fir", "cedar", "prop_tree_cedar_s_01", "prop_tree_cedar_s_02", "prop_tree_cedar_s_04", "prop_tree_cedar_s_05", "prop_tree_cedar_s_06", "prop_tree_cedar_02", "prop_tree_cedar_03", "prop_tree_cedar_04", "prop_w_r_cedar_01"),
		Tree("pine", "pine", "prop_tree_pine_01", "prop_tree_pine_02"),
		Tree("snowfir", "pine", "prop_snow_tree_03_h", "prop_snow_tree_03_i", "prop_snow_t_ml_03"),
		Tree("oak", "oak", "prop_tree_oak_01", "prop_tree_eng_oak_01"),
		Tree("birch", "birch", "prop_tree_birch_01", "prop_tree_birch_02", "prop_tree_birch_03", "prop_tree_birch_03b", "prop_tree_birch_04"),
		Tree("maple", "maple", "prop_tree_maple_02", "prop_tree_maple_03"),
		Tree("jacaranda", "tree", "prop_tree_jacada_01", "prop_tree_jacada_02"),
		Tree("ficus", "ficus", "prop_tree_lficus_02", "prop_tree_lficus_03", "prop_tree_lficus_05", "prop_tree_lficus_06"),
		Tree("eucalyptus", "eucalyptus", "prop_tree_eucalip_01"),
		Tree("olive", "olive", "prop_rus_olive", "prop_tree_olive_01"),
		Tree("cypress", "cypress", "prop_tree_cypress_01"),
		Tree("mesquite", "mesquite", "prop_tree_mquite_01"),
		Tree("joshua", "joshua", "prop_joshua_tree_01a", "prop_joshua_tree_01b", "prop_joshua_tree_01c", "prop_joshua_tree_01d", "prop_joshua_tree_01e", "prop_joshua_tree_02a", "prop_joshua_tree_02b", "prop_joshua_tree_02c", "prop_joshua_tree_02d", "prop_joshua_tree_02e"),
		Tree("dead", "tree", "prop_w_r_cedar_dead", "prop_s_pine_dead_01")
	};

	private static readonly Regex BushFile = Rx("^(prop_bush_|prop_skunk_bush|prop_snow_bush|prop_creosote|creator_bushes|veg_snow_bushes)");

	private static readonly Regex BushCard = Rx("(bush|hedge)");

	public static readonly Regex HedgeSheet = Rx("(hedge|ivy|leaf|leaves|foliage|branches_[0-9]+[a-z]?_tile|privet|topiary)");

	private static readonly Regex GroundCover = Rx("^(slod_)?prop_(plant_group_|plant_base_|plant_clover_|plant_fern_|plant_flower_|plant_cane_|veg_grass_|ground_cover_|weeds_|weeddry_)");

	internal static string StripExtension(string lower)
	{
		int num = lower.LastIndexOf('.');
		if (num < 0 || num == lower.Length - 1)
		{
			return lower;
		}
		for (int i = num + 1; i < lower.Length; i++)
		{
			char c = lower[i];
			if ((c < 'a' || c > 'z') && (c < '0' || c > '9'))
			{
				return lower;
			}
		}
		return lower.Substring(0, num);
	}

	public static string? AreaOfMapName(string name)
	{
		string[] array = StripExtension(name.ToLowerInvariant()).Split('_');
		for (int i = 0; i < Math.Min(3, array.Length); i++)
		{
			if (AreaByCode.TryGetValue(array[i], out string value))
			{
				return value;
			}
		}
		return null;
	}

	public static string SpeciesOf(string name)
	{
		string input = name.ToLowerInvariant();
		foreach (var item in Species)
		{
			var (result, _) = item;
			if (item.Pattern.IsMatch(input))
			{
				return result;
			}
		}
		return "tree";
	}

	private static Regex Rx(string pattern)
	{
		return new Regex(pattern, RegexOptions.CultureInvariant);
	}

	private static uint Mix32(int a, int b, int salt)
	{
		int num = (a * 668265261) ^ (b * 374761393) ^ (salt * -1640531535);
		int num2 = (num ^ (num >>> 16)) * -2048144789;
		int num3 = (num2 ^ (num2 >>> 13)) * -1028477387;
		return (uint)(num3 ^ (num3 >>> 16));
	}

	public static double PlaceShare(double x, double y, int salt)
	{
		return (double)Mix32(VegMath.ToInt32(VegMath.Round(x * 10.0)), VegMath.ToInt32(VegMath.Round(y * 10.0)), salt) / 4294967296.0;
	}

	private static FlowerKindInfo Flower(string id, string model, string texture, string dictionary, string colour, float[] scale, byte[] tint)
	{
		return new FlowerKindInfo(id, model, texture, dictionary, colour, scale, tint, VegetationColour.Joaat(model));
	}

	public static FlowerKindInfo? FlowerKindOf(string id)
	{
		if (!FlowerById.TryGetValue(id, out FlowerKindInfo value))
		{
			return null;
		}
		return value;
	}

	public static bool IsFlowerArchetype(uint hash)
	{
		return FlowerHashes.Contains(hash);
	}

	public static bool IsSmallGrass(uint hash)
	{
		return SmallGrass.Contains(hash);
	}

	public static bool IsNonPlantBatch(uint hash)
	{
		return NonPlant.Contains(hash);
	}

	public static Func<uint, double, double, FlowerChoice?> FlowerBatchChooser(VegFlowers flowers, string? area)
	{
		if (flowers.Mode == "game" || area == null || !flowers.Areas.Contains(area))
		{
			return (uint _, double _, double _) => (FlowerChoice?)null;
		}
		if (flowers.Mode == "none")
		{
			return (uint archetype, double _, double _) => (!IsFlowerArchetype(archetype)) ? null : PlainGrass;
		}
		FlowerKindInfo[] kinds = flowers.Kinds.Select((string id) => FlowerById[id]).ToArray();
		double share = (double)flowers.Share / 100.0;
		return (uint archetype, double x, double y) =>
		{
			if (!IsSmallGrass(archetype) || PlaceShare(x, y, 3856) >= share)
			{
				return (FlowerChoice?)null;
			}
			FlowerKindInfo flowerKindInfo = kinds[(int)Math.Min(kinds.Length - 1, Math.Floor(PlaceShare(x, y, 3857) * (double)kinds.Length))];
			return new FlowerChoice(flowerKindInfo.Id, flowerKindInfo.Hash, flowerKindInfo.Scale, flowerKindInfo.Tint);
		};
	}

	private static TreeKindInfo Tree(string id, string species, params string[] models)
	{
		return new TreeKindInfo(id, species, models, models.Select(VegetationColour.Joaat).ToArray());
	}

	public static bool IsBushFile(string name)
	{
		return BushFile.IsMatch(name.ToLowerInvariant());
	}

	public static bool IsBushCard(string texture)
	{
		return BushCard.IsMatch(texture.ToLowerInvariant());
	}

	public static bool IsHedgeSheet(string texture)
	{
		return HedgeSheet.IsMatch(texture.ToLowerInvariant());
	}

	public static bool IsGroundCover(string name)
	{
		return GroundCover.IsMatch(name.ToLowerInvariant());
	}
}
