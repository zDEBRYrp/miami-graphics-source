using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxHitCatalog
{
	public const string Blood = "blood";

	public const string Sparks = "sparks";

	public const string Fire = "fire";

	public const string Items = "items";

	public const string Shards = "shards";

	public const string Liquid = "liquid";

	public const string Nature = "nature";

	public const string Flash = "flash";

	public static readonly IReadOnlyList<string> Groups = new string[8] { "blood", "sparks", "fire", "items", "shards", "liquid", "nature", "flash" };

	public const double DurationCap = 2.0;

	public static readonly IReadOnlyList<FxHitCatalogItem> All = new FxHitCatalogItem[53]
	{
		new FxHitCatalogItem("blood_entry", "blood", 5, 1.0),
		new FxHitCatalogItem("blood_exit", "blood", 3, 1.0),
		new FxHitCatalogItem("blood_mist", "blood", 1, 1.0),
		new FxHitCatalogItem("blood_entry_shotgun", "blood", 4, 1.0),
		new FxHitCatalogItem("blood_stab", "blood", 4, 1.0),
		new FxHitCatalogItem("blood_melee_punch", "blood", 2, 1.0),
		new FxHitCatalogItem("blood_throat", "blood", 3, 1.0),
		new FxHitCatalogItem("liquid_splash_blood", "blood", 1, 0.2),
		new FxHitCatalogItem("ent_brk_blood", "blood", 3, 0.5),
		new FxHitCatalogItem("blood_nose", "blood", 1, 1.2),
		new FxHitCatalogItem("ent_col_electrical", "sparks", 1, 1.0),
		new FxHitCatalogItem("ent_brk_sparking_wires", "sparks", 3, 1.0),
		new FxHitCatalogItem("sp_foundry_sparks", "sparks", 2, 1.0),
		new FxHitCatalogItem("bul_stungun", "sparks", 1, 1.0),
		new FxHitCatalogItem("bul_stungun_metal", "sparks", 3, 0.5),
		new FxHitCatalogItem("blood_stungun", "sparks", 3, 3.0),
		new FxHitCatalogItem("bul_carmetal", "sparks", 4, 0.1),
		new FxHitCatalogItem("exp_arc_grd_flashbang_lod", "sparks", 3, 1.0),
		new FxHitCatalogItem("ent_sht_flame", "fire", 2, 8.0),
		new FxHitCatalogItem("ent_sht_molten_liquid", "fire", 3, 1.0),
		new FxHitCatalogItem("ent_dst_elec_fire", "fire", 3, 25.0),
		new FxHitCatalogItem("fire_ped_smoulder", "fire", 1, 50.0),
		new FxHitCatalogItem("ent_brk_banknotes", "items", 1, 0.1),
		new FxHitCatalogItem("ent_brk_coins", "items", 2, 0.1),
		new FxHitCatalogItem("ent_dst_casino_chips", "items", 2, 1.0),
		new FxHitCatalogItem("ent_dst_donuts", "items", 3, 1.0),
		new FxHitCatalogItem("ent_sht_feathers", "items", 3, 1.0),
		new FxHitCatalogItem("ent_dst_mail", "items", 4, 1.0),
		new FxHitCatalogItem("ent_dst_newspaper", "items", 4, 1.0),
		new FxHitCatalogItem("ent_dst_cig_packets", "items", 3, 1.0),
		new FxHitCatalogItem("ent_dst_pineapple", "items", 3, 1.0),
		new FxHitCatalogItem("ent_dst_pumpkin", "items", 4, 1.0),
		new FxHitCatalogItem("ent_dst_inflate_ball", "items", 3, 1.0),
		new FxHitCatalogItem("ent_dst_xt_snowman", "items", 4, 2.0),
		new FxHitCatalogItem("exp_grd_snowball", "items", 2, 2.0),
		new FxHitCatalogItem("glass_shards", "shards", 3, 0.1),
		new FxHitCatalogItem("bul_glass", "shards", 4, 0.1),
		new FxHitCatalogItem("ent_dst_glass_bulb", "shards", 4, 1.0),
		new FxHitCatalogItem("bul_wood_splinter", "shards", 4, 0.1),
		new FxHitCatalogItem("ent_dst_rocks_small", "shards", 3, 1.0),
		new FxHitCatalogItem("bul_sb_hal_skel_bone", "shards", 3, 0.1),
		new FxHitCatalogItem("ent_sht_steam", "liquid", 3, 14.0),
		new FxHitCatalogItem("ent_sht_water", "liquid", 3, 6.0),
		new FxHitCatalogItem("liquid_splash_paint", "liquid", 1, 0.2),
		new FxHitCatalogItem("liquid_splash_oil", "liquid", 1, 0.2),
		new FxHitCatalogItem("ent_sht_dust", "liquid", 3, 0.1),
		new FxHitCatalogItem("ent_sht_extinguisher", "liquid", 4, 5.0),
		new FxHitCatalogItem("veh_respray_smoke", "liquid", 1, 10.0),
		new FxHitCatalogItem("ent_sht_gloopy_liquid", "liquid", 3, 6.0),
		new FxHitCatalogItem("ent_brk_tree_leaves", "nature", 4, 1.0),
		new FxHitCatalogItem("ent_sht_bush_foliage", "nature", 3, 1.0),
		new FxHitCatalogItem("ent_dst_plant_leaves", "nature", 3, 1.0),
		new FxHitCatalogItem("ent_anim_paparazzi_flash", "flash", 1, 0.1)
	};

	private static readonly Dictionary<string, FxHitCatalogItem> ByName = All.ToDictionary((FxHitCatalogItem i) => i.Effect, StringComparer.OrdinalIgnoreCase);

	public static FxHitCatalogItem? Get(string? effect)
	{
		if (effect == null || !ByName.TryGetValue(effect, out FxHitCatalogItem value))
		{
			return null;
		}
		return value;
	}

	public static string? Canon(string? effect)
	{
		return Get(effect)?.Effect;
	}
}
