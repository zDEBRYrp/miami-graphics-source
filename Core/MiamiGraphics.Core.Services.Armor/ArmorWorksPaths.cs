using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Armor;

public static class ArmorWorksPaths
{
	public static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "armor_works");

	public static string BodyDir(string root, char gender)
	{
		return Path.Combine(root, "_shared", "body_" + CheckGender(gender));
	}

	public static string AnimDir(string root, char gender)
	{
		return Path.Combine(root, "_shared", "anim_" + CheckGender(gender));
	}

	public static string OutfitDir(string root, char gender)
	{
		return Path.Combine(root, "_shared", "outfit_" + CheckGender(gender));
	}

	public static string SourceDir(string root, string sourceKey)
	{
		return Path.Combine(root, "sources", sourceKey);
	}

	public static string Rel(string root, string fullPath)
	{
		return Path.GetRelativePath(root, fullPath).Replace('\\', '/');
	}

	public static char CheckGender(char g)
	{
		if ((g != 'f' && g != 'm') || 1 == 0)
		{
			throw new ArgumentException($"Пол педа: 'm' или 'f', а не '{g}'");
		}
		return g;
	}

	public static string PedName(char g)
	{
		if (CheckGender(g) != 'm')
		{
			return "mp_f_freemode_01";
		}
		return "mp_m_freemode_01";
	}

	public static char? GenderOfFolder(string? folder)
	{
		if (string.IsNullOrEmpty(folder))
		{
			return null;
		}
		if (folder.StartsWith("mp_m_freemode_01", StringComparison.OrdinalIgnoreCase))
		{
			return 'm';
		}
		if (folder.StartsWith("mp_f_freemode_01", StringComparison.OrdinalIgnoreCase))
		{
			return 'f';
		}
		return null;
	}

	public static string SafeKey(string s)
	{
		string text = Regex.Replace(new string(s.Trim().ToLowerInvariant().Select((char c) =>
		{
			bool flag;
			switch (c)
			{
			case '-':
			case '0':
			case '1':
			case '2':
			case '3':
			case '4':
			case '5':
			case '6':
			case '7':
			case '8':
			case '9':
			case '_':
			case 'a':
			case 'b':
			case 'c':
			case 'd':
			case 'e':
			case 'f':
			case 'g':
			case 'h':
			case 'i':
			case 'j':
			case 'k':
			case 'l':
			case 'm':
			case 'n':
			case 'o':
			case 'p':
			case 'q':
			case 'r':
			case 's':
			case 't':
			case 'u':
			case 'v':
			case 'w':
			case 'x':
			case 'y':
			case 'z':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			return (!flag) ? '-' : c;
		})
			.ToArray()), "-{2,}", "-").Trim('-');
		if (text.Length == 0)
		{
			throw new ArgumentException("Пустой ключ из «" + s + "»");
		}
		if (text.Length <= 64)
		{
			return text;
		}
		return text.Substring(0, 64);
	}
}
