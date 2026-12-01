using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.GameCrash;

public static class CrashExceptionCodes
{
	private static readonly Dictionary<string, string> Table = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["c0000005"] = "access-violation",
		["c0000409"] = "fail-fast",
		["c000001d"] = "illegal-instruction",
		["c0000096"] = "illegal-instruction",
		["c00000fd"] = "stack-overflow",
		["c0000374"] = "heap-corruption",
		["c0000094"] = "divide-by-zero",
		["c000008e"] = "divide-by-zero",
		["c0000006"] = "in-page-error",
		["c0000017"] = "out-of-memory",
		["c000012d"] = "out-of-memory",
		["c0000142"] = "dll-init",
		["c0000135"] = "dll-missing",
		["c0000139"] = "dll-missing",
		["e06d7363"] = "cpp-exception",
		["80000003"] = "breakpoint",
		["c00000e5"] = "internal-error"
	};

	public static string Normalize(string? value)
	{
		string text = (value ?? "").Trim().ToLowerInvariant();
		if (text.StartsWith("0x", StringComparison.Ordinal))
		{
			string text2 = text;
			text = text2.Substring(2, text2.Length - 2);
		}
		int length = text.Length;
		bool flag = ((length > 8 || length == 0) ? true : false);
		if (flag || !text.All(Uri.IsHexDigit))
		{
			return "";
		}
		return text.PadLeft(8, '0');
	}

	public static string Describe(string? value)
	{
		string text = Normalize(value);
		if (text.Length <= 0 || !Table.TryGetValue(text, out string value2))
		{
			return "unknown";
		}
		return value2;
	}
}
