using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.WorldLook;

public static class WorldLookCatalog
{
	public const string Animals = "animals";

	public const string Airships = "airships";

	public static readonly IReadOnlyList<string> Kinds = new string[2] { "animals", "airships" };

	private const string Component = "x64e.rpf/models/cdimages/componentpeds_a_c.rpf/";

	private const string Streamed = "x64e.rpf/models/cdimages/streamedpeds_a_c.rpf/";

	private const string PedDiffuse = "_diff_";

	private static readonly WorldLookTarget[] AnimalTargets = new WorldLookTarget[33]
	{
		Comp("a_c_boar", "land", "boar"),
		Comp("a_c_deer", "land", "deer"),
		Comp("a_c_coyote", "land", "dog"),
		Strm("a_c_mtlion", "land", "cat"),
		Comp("a_c_rabbit_01", "land", "rabbit"),
		Comp("a_c_cow", "land", "cow"),
		Comp("a_c_pig", "land", "pig"),
		Comp("a_c_rat", "land", "paw"),
		Comp("a_c_cat_01", "land", "cat"),
		Strm("a_c_chop", "land", "dog"),
		Strm("a_c_rottweiler", "land", "dog"),
		Strm("a_c_shepherd", "land", "dog"),
		Strm("a_c_husky", "land", "dog"),
		Strm("a_c_retriever", "land", "dog"),
		Comp("a_c_poodle", "land", "dog"),
		Comp("a_c_pug", "land", "dog"),
		Comp("a_c_westy", "land", "dog"),
		Comp("a_c_chimp", "land", "paw"),
		Comp("a_c_rhesus", "land", "paw"),
		Comp("a_c_hen", "birds", "bird"),
		Comp("a_c_pigeon", "birds", "bird"),
		Comp("a_c_crow", "birds", "bird"),
		Comp("a_c_seagull", "birds", "bird"),
		Comp("a_c_cormorant", "birds", "bird"),
		Comp("a_c_chickenhawk", "birds", "bird"),
		Comp("a_c_fish", "water", "fish"),
		Comp("a_c_dolphin", "water", "whale"),
		Comp("a_c_killerwhale", "water", "whale"),
		Comp("a_c_humpback", "water", "whale"),
		Comp("a_c_whalegrey", "water", "whale"),
		Comp("a_c_sharkhammer", "water", "fish"),
		Strm("a_c_sharktiger", "water", "fish"),
		Comp("a_c_stingray", "water", "fish")
	};

	private const string Vehicles = "x64e.rpf/levels/gta5/vehicles.rpf/";

	private const string SpUpgrade = "update/x64/dlcpacks/spupgrade/dlc.rpf/x64/levels/gta5/vehicles/upgradevehicles.rpf/";

	private const string SpUpgradeEpic = "x64w.rpf/dlcpacks/spupgrade/dlc.rpf/x64/levels/gta5/vehicles/upgradevehicles.rpf/";

	private const string VehicleSheets = "^(blimp_sign_1|blimp2|blimp_interior_hd|blimp_interior_door|velum_interior_seat_hd)$";

	private static readonly string[] VehicleShared = new string[2] { "x64e.rpf/levels/gta5/vehicles.rpf/vehshare.ytd", "x64e.rpf/levels/gta5/vehicles.rpf/vehicles_flyer_interior.ytd" };

	private static readonly WorldLookTarget[] AirshipTargets = new WorldLookTarget[2]
	{
		new WorldLookTarget("airships", "blimp", "sky", "blimp", new string[1] { "x64e.rpf/levels/gta5/vehicles.rpf/blimp.yft" }, new string[2] { "x64e.rpf/levels/gta5/vehicles.rpf/blimp.ytd", "x64e.rpf/levels/gta5/vehicles.rpf/blimp+hi.ytd" }, "^(blimp_sign_1|blimp2|blimp_interior_hd|blimp_interior_door|velum_interior_seat_hd)$", null, Dlc: false, VehicleShared),
		new WorldLookTarget("airships", "blimp2", "sky", "blimp", new string[1] { "update/x64/dlcpacks/spupgrade/dlc.rpf/x64/levels/gta5/vehicles/upgradevehicles.rpf/blimp2.yft|x64w.rpf/dlcpacks/spupgrade/dlc.rpf/x64/levels/gta5/vehicles/upgradevehicles.rpf/blimp2.yft" }, new string[2] { "update/x64/dlcpacks/spupgrade/dlc.rpf/x64/levels/gta5/vehicles/upgradevehicles.rpf/blimp2.ytd|x64w.rpf/dlcpacks/spupgrade/dlc.rpf/x64/levels/gta5/vehicles/upgradevehicles.rpf/blimp2.ytd", "update/x64/dlcpacks/spupgrade/dlc.rpf/x64/levels/gta5/vehicles/upgradevehicles.rpf/blimp2+hi.ytd|x64w.rpf/dlcpacks/spupgrade/dlc.rpf/x64/levels/gta5/vehicles/upgradevehicles.rpf/blimp2+hi.ytd" }, "^(blimp_sign_1|blimp2|blimp_interior_hd|blimp_interior_door|velum_interior_seat_hd)$", null, Dlc: true, VehicleShared)
	};

	public static string PlaceOf(string kind)
	{
		return "world_" + kind;
	}

	public static string? KindOfPlace(string? place)
	{
		if (place != null && place.StartsWith("world_", StringComparison.OrdinalIgnoreCase))
		{
			IReadOnlyList<string> kinds = Kinds;
			string text = place;
			if (kinds.Contains(text.Substring(6, text.Length - 6), StringComparer.OrdinalIgnoreCase))
			{
				text = place;
				return text.Substring(6, text.Length - 6).ToLowerInvariant();
			}
		}
		return null;
	}

	public static bool IsPlace(string? place)
	{
		return KindOfPlace(place) != null;
	}

	private static WorldLookTarget Comp(string id, string group, string icon)
	{
		return new WorldLookTarget("animals", id, group, icon, new string[1] { "x64e.rpf/models/cdimages/componentpeds_a_c.rpf/" + id + ".ydd" }, new string[1] { "x64e.rpf/models/cdimages/componentpeds_a_c.rpf/" + id + ".ytd" }, "_diff_");
	}

	private static WorldLookTarget Strm(string id, string group, string icon)
	{
		return new WorldLookTarget("animals", id, group, icon, new string[1] { "x64e.rpf/models/cdimages/streamedpeds_a_c.rpf/" + id + "/*.ydd" }, new string[1] { "x64e.rpf/models/cdimages/streamedpeds_a_c.rpf/" + id + "/*.ytd" }, "_diff_", id);
	}

	public static IReadOnlyList<WorldLookTarget> Targets(string kind)
	{
		string text = (kind ?? "").ToLowerInvariant();
		if (!(text == "animals"))
		{
			if (text == "airships")
			{
				return AirshipTargets;
			}
			return Array.Empty<WorldLookTarget>();
		}
		return AnimalTargets;
	}

	public static WorldLookTarget? Target(string kind, string id)
	{
		return Targets(kind).FirstOrDefault((WorldLookTarget t) => t.Id.Equals(id ?? "", StringComparison.OrdinalIgnoreCase));
	}
}
