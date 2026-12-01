using System.Globalization;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services;

public static class JavaRuntimeVersion
{
	public const int MinimumForFfdec = 8;

	private static readonly Regex VersionRx = new Regex("version\\s+\"(\\d+)(?:\\.(\\d+))?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static int? ParseMajor(string? versionOutput)
	{
		if (string.IsNullOrEmpty(versionOutput))
		{
			return null;
		}
		Match match = VersionRx.Match(versionOutput);
		if (!match.Success)
		{
			return null;
		}
		if (!int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		if (result != 1)
		{
			return result;
		}
		if (!match.Groups[2].Success || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var result2))
		{
			return null;
		}
		return result2;
	}

	public static bool RunsFfdec(string? versionOutput)
	{
		int? num = ParseMajor(versionOutput);
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			return valueOrDefault >= 8;
		}
		return true;
	}
}
