using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Clothing;

public static class ClothingRawName
{
	private static readonly Regex TexRx = new Regex("^(.*_diff_\\d{3}_)(.)(.*)$", RegexOptions.Singleline | RegexOptions.CultureInvariant);

	private static readonly Regex CutRx = new Regex("^.*_diff_\\d{3}_$", RegexOptions.Singleline | RegexOptions.CultureInvariant);

	public static string Of(string file)
	{
		if (CutRx.IsMatch(file))
		{
			return file + "i159";
		}
		Match match = TexRx.Match(file);
		if (!match.Success)
		{
			return file;
		}
		char c = match.Groups[2].Value[0];
		if (c < 'a' || c > 'z')
		{
			return $"{match.Groups[1].Value}i{(c - 97) & 0xFF}{match.Groups[3].Value}";
		}
		return file;
	}
}
