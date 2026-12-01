using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.SvoyRedux;

public static class SvoyLayerReapply
{
	private static readonly Dictionary<string, string> Map = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["otherSetFastJoin"] = "fastjoin",
		["otherSetGreenZone"] = "greenzone",
		["otherSetCarLogos"] = "carlogos",
		["otherSetRukzak"] = "rukzak",
		["otherSetMcl"] = "mcl",
		["otherSetMatkaZones"] = "matka",
		["otherSetCaptZones"] = "capt",
		["captZonesEditorApply"] = "capt",
		["otherSetZalazy"] = "zalazy",
		["otherSetZapretki"] = "zalazy",
		["climbsApply"] = "climbs"
	};

	public const string ZalazyPacks = "zalazy";

	public static IReadOnlyCollection<string> Names => Map.Values.Distinct(StringComparer.Ordinal).ToArray();

	public static IReadOnlyCollection<string> Methods => Map.Keys.ToArray();

	public static bool Skips(string reapply, IReadOnlyCollection<string> layeredMethods, bool climbsWanted, bool bansWanted)
	{
		if (!layeredMethods.Any((string m) => For(m) == reapply))
		{
			return false;
		}
		if (reapply != "zalazy")
		{
			return true;
		}
		if (!climbsWanted || layeredMethods.Contains("otherSetZalazy"))
		{
			if (bansWanted)
			{
				return layeredMethods.Contains("otherSetZapretki");
			}
			return true;
		}
		return false;
	}

	public static string? For(string method)
	{
		if (!Map.TryGetValue(method, out string value))
		{
			return null;
		}
		return value;
	}
}
