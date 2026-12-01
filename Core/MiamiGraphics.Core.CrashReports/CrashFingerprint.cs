using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.CrashReports;

public static class CrashFingerprint
{
	private static readonly Regex InPath = new Regex("\\s+in\\s+.*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex Args = new Regex("\\(.*\\)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex LineCol = new Regex("[:@]\\d+(:\\d+)?\\)?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex Hash = new Regex("[0-9a-f]{8,}", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static string Compute(string kind, string type, string stack, int frames = 6)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append(kind).Append('|').Append(type)
			.Append('|');
		int num = 0;
		string[] array = (stack ?? "").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].Trim();
			if (text.Length != 0)
			{
				if (text.StartsWith("at ", StringComparison.Ordinal))
				{
					string text2 = text;
					text = text2.Substring(3, text2.Length - 3);
				}
				else if (kind != "hang" && !text.Contains('(') && !text.Contains('@'))
				{
					continue;
				}
				text = InPath.Replace(text, "");
				text = LineCol.Replace(text, "");
				text = Args.Replace(text, "");
				text = Hash.Replace(text, "#");
				stringBuilder.Append(text.Trim()).Append(';');
				if (++num >= frames)
				{
					break;
				}
			}
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString()))).Substring(0, 16).ToLowerInvariant();
	}
}
