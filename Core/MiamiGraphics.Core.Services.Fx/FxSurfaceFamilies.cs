using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxSurfaceFamilies
{
	public static readonly IReadOnlyDictionary<string, string[]> All = new Dictionary<string, string[]>(StringComparer.Ordinal)
	{
		["metal"] = new string[2] { "METAL", "CAR_METAL" },
		["concrete"] = new string[10] { "CONCRETE", "CONCRETE_DUSTY", "STONE", "MARBLE", "PAVING", "CERAMIC", "LINOLEUM", "TARMAC", "TARMAC_BRITTLE", "BRICK" },
		["wood"] = new string[4] { "WOOD", "WOOD_DUSTY", "WOOD_SPLINTER", "TREE_BARK" },
		["glass"] = new string[4] { "GLASS", "CAR_GLASS", "TVSCREEN", "GLASS_BULLETPROOF" },
		["water"] = new string[2] { "PUDDLE", "LIQUID_WATER" },
		["ground"] = new string[12]
		{
			"DIRT_DRY", "SAND_LOOSE", "SAND_COMPACT", "SAND_WET", "SAND_DEEP", "SAND_WET_DEEP", "GRAVEL", "GRAVEL_DEEP", "MUD_SOFT", "MUD_DEEP",
			"SANDSTONE", "SANDSTONE_BRITTLE"
		},
		["grass"] = new string[5] { "GRASS", "GRASS_SHORT", "BUSHES", "LEAVES", "HAY" },
		["fabric"] = new string[3] { "CARPET_FABRIC", "CARPET_FABRIC_DUSTY", "FOAM" },
		["plastic"] = new string[4] { "PLASTIC", "PLASTIC_HOLLOW", "CAR_PLASTIC", "RUBBER" }
	};
}
