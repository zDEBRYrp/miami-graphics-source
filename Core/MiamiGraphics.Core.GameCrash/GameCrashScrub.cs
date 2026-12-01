using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.CrashReports;

namespace MiamiGraphics.Core.GameCrash;

public static class GameCrashScrub
{
	public const int LineLimit = 300;

	private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(200.0);

	private const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;

	private static readonly Regex ModuleVersion = new Regex("(?<lead>\\.(?:dll|exe|asi|sys)\\s*[ :=v]*)(?<ver>\\d{1,5}(?:\\.\\d{1,5}){3})", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant, Budget);

	private static readonly Regex Header = new Regex("\\b(?<k>cookie|set-cookie|authorization|proxy-authorization|x-api-key)\\s*[:=]\\s*[^\\r\\n]+", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant, Budget);

	private static readonly Regex Host = new Regex("\\b(?<k>connect(?:ing|ed)?(?:\\s+to)?|server|host)(?<sep>\\s*[:=]\\s*|\\s+)(?<h>[a-z0-9-]+(?:\\.[a-z0-9-]+)*\\.[a-z]{2,}(?::\\d{2,5})?)(?![a-z0-9_])", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant, Budget);

	private static readonly Regex FileSuffix = new Regex("\\.(?:ydr|yft|ytd|ydd|ymap|ytyp|ycd|ybn|ypt|rpf|dll|asi|exe|log|txt|xml|meta|dat|gfx|awc|json|cfg|ini)$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant, Budget);

	private static readonly Regex Spaces = new Regex("\\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant, Budget);

	public static string Text(string? value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return "";
		}
		try
		{
			List<string> versions = new List<string>();
			string input = ModuleVersion.Replace(value, (Match m) =>
			{
				versions.Add(m.Groups["ver"].Value);
				return m.Groups["lead"].Value + "\u0001" + (versions.Count - 1) + "\u0002";
			});
			input = Header.Replace(input, (Match m) => m.Groups["k"].Value + ": <secret>");
			input = Host.Replace(input, (Match m) => (!FileSuffix.IsMatch(m.Groups["h"].Value)) ? (m.Groups["k"].Value + m.Groups["sep"].Value + "<host>") : m.Value);
			input = CrashScrubber.Scrub(input);
			for (int num = 0; num < versions.Count; num++)
			{
				input = input.Replace("\u0001" + num + "\u0002", versions[num]);
			}
			return input;
		}
		catch (RegexMatchTimeoutException)
		{
			return "<cut>";
		}
	}

	public static string Line(string? value)
	{
		string text = Text(value);
		try
		{
			text = Spaces.Replace(text, " ").Trim();
		}
		catch (RegexMatchTimeoutException)
		{
		}
		if (text.Length <= 300)
		{
			return text;
		}
		return text.Substring(0, 299) + "…";
	}
}
