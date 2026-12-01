using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Sky;

public static class TimecycleParts
{
	public const string Weathers = "weathers";

	public const string Clouds = "clouds";

	public const string Mods = "mods";

	public const string Visual = "visual";

	public const string WeatherFx = "weatherfx";

	public const string SkyTex = "skytex";

	public static readonly IReadOnlyList<string> All = new string[6] { "weathers", "clouds", "mods", "visual", "weatherfx", "skytex" };

	public static string Of(string targetPath)
	{
		string text = targetPath.Replace('\\', '/').ToLowerInvariant();
		string text2 = text;
		int num = text.LastIndexOf('/') + 1;
		string text3 = text2.Substring(num, text2.Length - num);
		if (text3.StartsWith("timecycle_mods", StringComparison.Ordinal))
		{
			return "mods";
		}
		if ((text3 == "clouds.xml" || text3 == "cloudkeyframes.xml") ? true : false)
		{
			return "clouds";
		}
		if (text3 == "visualsettings.dat")
		{
			return "visual";
		}
		if (text3.EndsWith(".ytd", StringComparison.Ordinal))
		{
			return "skytex";
		}
		if (text.Contains("levels/gta5/weather") || text3 == "weather.xml")
		{
			return "weatherfx";
		}
		return "weathers";
	}

	public static Func<string, bool>? Filter(IReadOnlyCollection<string>? parts)
	{
		if (parts == null || parts.Count == 0)
		{
			return null;
		}
		HashSet<string> set = new HashSet<string>(parts.Where(((IEnumerable<string>)All).Contains<string>), StringComparer.Ordinal);
		if (set.Count == 0 || set.Count == All.Count)
		{
			return null;
		}
		return (string path) => set.Contains(Of(path));
	}
}
