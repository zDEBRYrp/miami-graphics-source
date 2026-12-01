using System;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Roads;

public static class RoadGroups
{
	public const string Road = "road";

	public const string Crossing = "crossing";

	public const string Freeway = "freeway";

	public const string Parking = "parking";

	public const string Country = "country";

	public const string Patch = "patch";

	public const string Tiles = "tiles";

	public const string Kerbs = "kerbs";

	public const string Dirt = "dirt";

	public const string City = "city";

	public static readonly (RoadPart Part, string Id)[] All = new (RoadPart, string)[13]
	{
		(RoadPart.Asphalt, "road"),
		(RoadPart.Asphalt, "crossing"),
		(RoadPart.Asphalt, "freeway"),
		(RoadPart.Asphalt, "parking"),
		(RoadPart.Asphalt, "country"),
		(RoadPart.Asphalt, "patch"),
		(RoadPart.Sidewalk, "tiles"),
		(RoadPart.Sidewalk, "kerbs"),
		(RoadPart.Dirt, "dirt"),
		(RoadPart.Markings, "city"),
		(RoadPart.Markings, "crossing"),
		(RoadPart.Markings, "freeway"),
		(RoadPart.Markings, "country")
	};

	private const RegexOptions Rx = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

	private static readonly Regex CrossingRx = new Regex("crossing|crosswalk|zebra", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex ParkingRx = new Regex("parking|carpark", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex FreewayRx = new Regex("freeway|fwy|rumble|^mw_", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex PatchRx = new Regex("damage|blend|stain|crack|busted|patch|repair", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex CountryRx = new Regex("^(cs|ch\\d|og|et|ja|cls|plg|rnos)_|tarmactrack|agrtarmac", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex KerbRx = new Regex("kerb|curb", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static string Of(RoadPart part, string family)
	{
		return part switch
		{
			RoadPart.Asphalt => CrossingRx.IsMatch(family) ? "crossing" : (ParkingRx.IsMatch(family) ? "parking" : (FreewayRx.IsMatch(family) ? "freeway" : (PatchRx.IsMatch(family) ? "patch" : (CountryRx.IsMatch(family) ? "country" : "road")))), 
			RoadPart.Sidewalk => KerbRx.IsMatch(family) ? "kerbs" : "tiles", 
			RoadPart.Dirt => "dirt", 
			_ => MarkingOf(part, family), 
		};
	}

	public static string MarkingOf(RoadPart part, string family)
	{
		switch (part)
		{
		case RoadPart.Asphalt:
		{
			string text = Of(RoadPart.Asphalt, family);
			bool flag;
			switch (text)
			{
			case "crossing":
			case "freeway":
			case "country":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				return "city";
			}
			return text;
		}
		case RoadPart.Markings:
			if (!FreewayRx.IsMatch(family))
			{
				if (!CountryRx.IsMatch(family))
				{
					return "city";
				}
				return "country";
			}
			return "freeway";
		default:
			return "city";
		}
	}

	public static string Key(RoadPart part, string group)
	{
		return part.ToString().ToLowerInvariant() + "." + group;
	}

	public static bool IsGroup(RoadPart part, string group)
	{
		return Array.Exists(All, ((RoadPart Part, string Id) g) => g.Part == part && g.Id == group);
	}
}
