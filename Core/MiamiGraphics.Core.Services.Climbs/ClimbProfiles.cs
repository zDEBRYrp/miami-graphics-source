using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Climbs;

public static class ClimbProfiles
{
	public const string Climbs = "climbs";

	public const string Mirz5Rp = "mirz5rp";

	public static (string Ytyp, string Ymap)? Files(string profile)
	{
		if (!(profile == "climbs"))
		{
			if (profile == "mirz5rp")
			{
				return ("mirz5rp.ytyp", "mirzus.ymap");
			}
			return null;
		}
		return ("climbs.ytyp", "climbs.ymap");
	}

	public static string? Of(IEnumerable<string> names)
	{
		HashSet<string> hashSet = new HashSet<string>(names.Select((string n) => n.ToLowerInvariant()));
		if (hashSet.Contains("climbs.ytyp") && hashSet.Contains("climbs.ymap"))
		{
			return "climbs";
		}
		if (hashSet.Contains("mirz5rp.ytyp") && hashSet.Contains("mirzus.ymap"))
		{
			return "mirz5rp";
		}
		return null;
	}
}
