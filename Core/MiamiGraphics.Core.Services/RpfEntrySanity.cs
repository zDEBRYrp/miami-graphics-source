using System;
using System.Linq;

namespace MiamiGraphics.Core.Services;

public static class RpfEntrySanity
{
	public static readonly string[] ResourceExtensions = new string[11]
	{
		".ydr", ".yft", ".ytd", ".ymap", ".ytyp", ".ycd", ".yld", ".ypt", ".ybn", ".yed",
		".ynv"
	};

	public static bool IsRsc7(byte[]? d)
	{
		if (d != null && d.Length >= 4 && d[0] == 82 && d[1] == 83 && d[2] == 67)
		{
			return d[3] == 55;
		}
		return false;
	}

	public static bool IsRpf7(byte[]? d)
	{
		if (d != null && d.Length >= 4 && d[0] == 55 && d[1] == 70 && d[2] == 80)
		{
			return d[3] == 82;
		}
		return false;
	}

	public static bool NameSaysResource(string? name)
	{
		if (!string.IsNullOrEmpty(name))
		{
			return ResourceExtensions.Any((string e) => name.EndsWith(e, StringComparison.OrdinalIgnoreCase));
		}
		return false;
	}

	public static bool NameSaysNestedRpf(string? name)
	{
		if (!string.IsNullOrEmpty(name))
		{
			return name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static bool NameIsGarbage(string? name)
	{
		if (!string.IsNullOrEmpty(name))
		{
			return name.Any((char ch) => ch < ' ');
		}
		return true;
	}

	public static bool NameIsNonAscii(string? name)
	{
		if (!string.IsNullOrEmpty(name))
		{
			return name.Any((char ch) => ch > '~');
		}
		return false;
	}

	public static string? RejectReason(string? name, byte[]? bytes)
	{
		if (NameIsGarbage(name))
		{
			return "непечатное имя (мусор обфускации)";
		}
		if (NameSaysNestedRpf(name))
		{
			if (!IsRpf7(bytes))
			{
				return "вложенный rpf без заголовка RPF7 (" + Magic(bytes) + ")";
			}
			return null;
		}
		if (!NameSaysResource(name))
		{
			return null;
		}
		if (!IsRsc7(bytes))
		{
			return "ресурсное имя, а содержимое не RSC7 (" + Magic(bytes) + ")";
		}
		return null;
	}

	public static string Magic(byte[]? d)
	{
		if (d == null || d.Length == 0)
		{
			return "пусто";
		}
		return "magic='" + new string((from b in d.Take(4)
			select (char)((b < 32 || b >= 127) ? 46 : b)).ToArray()) + "'";
	}
}
