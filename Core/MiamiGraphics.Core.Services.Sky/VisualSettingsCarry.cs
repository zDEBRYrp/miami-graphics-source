using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Sky;

public static class VisualSettingsCarry
{
	private sealed record Kv(string Key, string Value, int ValueStart, int ValueEnd);

	public const string Path = "common/data/visualsettings.dat";

	public static readonly Regex CameraBlurKey = new Regex("^cam\\.[a-z.]*(?:blur|sniperinitime)", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static bool IsTarget(string targetPath)
	{
		return targetPath.Replace('\\', '/').TrimStart('/').EndsWith("common/data/visualsettings.dat", StringComparison.OrdinalIgnoreCase);
	}

	public static byte[] KeepFromLive(byte[] donor, byte[]? live, Regex key, out int carried)
	{
		carried = 0;
		if (live == null)
		{
			return donor;
		}
		string text = Encoding.Latin1.GetString(live);
		string text2 = Encoding.Latin1.GetString(donor);
		Dictionary<string, (string, string)> dictionary = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
		List<string> list = new List<string>();
		foreach (string item in Lines(text))
		{
			Kv kv = Parse(item);
			if ((object)kv != null && key.IsMatch(kv.Key))
			{
				if (!dictionary.ContainsKey(kv.Key))
				{
					list.Add(kv.Key);
				}
				dictionary[kv.Key] = (kv.Value, Body(item));
			}
		}
		if (dictionary.Count == 0)
		{
			return donor;
		}
		StringBuilder stringBuilder = new StringBuilder(text2.Length + 256);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (string item2 in Lines(text2))
		{
			Kv kv2 = Parse(item2);
			if ((object)kv2 != null && key.IsMatch(kv2.Key) && dictionary.TryGetValue(kv2.Key, out var value))
			{
				hashSet.Add(kv2.Key);
				if (kv2.Value != value.Item1)
				{
					stringBuilder.Append(item2, 0, kv2.ValueStart).Append(value.Item1).Append(item2, kv2.ValueEnd, item2.Length - kv2.ValueEnd);
					carried++;
					continue;
				}
			}
			stringBuilder.Append(item2);
		}
		string value2 = (text2.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n");
		foreach (string item3 in list)
		{
			if (hashSet.Contains(item3))
			{
				continue;
			}
			if (stringBuilder.Length > 0)
			{
				if (stringBuilder[stringBuilder.Length - 1] != '\n')
				{
					stringBuilder.Append(value2);
				}
			}
			stringBuilder.Append(dictionary[item3].Item2).Append(value2);
			carried++;
		}
		if (carried != 0)
		{
			return Encoding.Latin1.GetBytes(stringBuilder.ToString());
		}
		return donor;
	}

	private static IEnumerable<string> Lines(string text)
	{
		int num = 0;
		while (num < text.Length)
		{
			int num2 = text.IndexOf('\n', num);
			int end = ((num2 < 0) ? text.Length : (num2 + 1));
			int num3 = num;
			yield return text.Substring(num3, end - num3);
			num = end;
		}
	}

	private static string Body(string line)
	{
		return line.TrimEnd('\r', '\n');
	}

	private static Kv? Parse(string line)
	{
		string text = Body(line);
		int num = text.IndexOf('#');
		string text2 = ((num < 0) ? text : text.Substring(0, num));
		List<(int, int)> list = new List<(int, int)>();
		int i = 0;
		while (i < text2.Length)
		{
			for (; i < text2.Length && char.IsWhiteSpace(text2[i]); i++)
			{
			}
			int num2 = i;
			for (; i < text2.Length && !char.IsWhiteSpace(text2[i]); i++)
			{
			}
			if (i > num2)
			{
				list.Add((num2, i));
			}
		}
		if (list.Count < 2)
		{
			return null;
		}
		int item = list[0].Item1;
		string text3 = text2.Substring(item, list[0].Item2 - item);
		if (!char.IsAsciiLetter(text3[0]) && text3[0] != '_')
		{
			return null;
		}
		int item2 = list[1].Item1;
		int item3 = list[list.Count - 1].Item2;
		item = item2;
		return new Kv(text3, text2.Substring(item, item3 - item), item2, item3);
	}
}
