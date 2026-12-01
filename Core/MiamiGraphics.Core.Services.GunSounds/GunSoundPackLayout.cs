using System;
using System.IO;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundPackLayout
{
	public static readonly GunSoundGroupLayout Streaming = new GunSoundGroupLayout("streaming", "mgsnd", "dlc_mgsnd");

	public static readonly GunSoundGroupLayout Startup = new GunSoundGroupLayout("startup", "mgsnd_s", "dlc_mgsnd_s");

	public const int BankMaxBytes = 383588;

	public const int MaxCustomMs = 2000;

	public const int CustomRate = 32000;

	private static readonly Regex KeyRx = new Regex("^[a-z0-9_]{1,40}$", RegexOptions.Compiled);

	private static readonly Regex AwcRx = new Regex("^mg_[a-z0-9_]{1,40}\\.awc$", RegexOptions.Compiled);

	public static GunSoundGroupLayout For(string group)
	{
		if (!(group == "startup"))
		{
			return Streaming;
		}
		return Startup;
	}

	public static bool IsValidKey(string key)
	{
		return KeyRx.IsMatch(key);
	}

	public static bool IsValidAwcName(string name)
	{
		return AwcRx.IsMatch(name);
	}

	public static string AwcFileName(string key)
	{
		return "mg_" + key + ".awc";
	}

	public static string NewSettingsName(string key)
	{
		return "mgsnd_" + key + "_player";
	}

	public static string? KeyOfAwc(string fileName)
	{
		string text = Path.GetFileName(fileName).ToLowerInvariant();
		if (!IsValidAwcName(text))
		{
			return null;
		}
		string text2 = text;
		return text2.Substring(3, text2.Length - 4 - 3);
	}

	public static bool IsOurDataFile(string? file)
	{
		string text = (file ?? "").Trim().Replace('\\', '/').ToLowerInvariant();
		int num = text.LastIndexOf("/audio/", StringComparison.Ordinal);
		if (num < 0)
		{
			return false;
		}
		string text2 = text;
		int num2 = num + "/audio/".Length;
		string text3 = text2.Substring(num2, text2.Length - num2);
		if (!text3.StartsWith("sfx/dlc_mgsnd", StringComparison.Ordinal))
		{
			if (!text3.Contains('/'))
			{
				return text3.StartsWith("mgsnd", StringComparison.Ordinal);
			}
			return false;
		}
		return true;
	}

	public static bool IsOurChangeSet(string? name)
	{
		return (name ?? "").Contains("MGSND", StringComparison.OrdinalIgnoreCase);
	}

	public static bool IsOurArchivePath(string? path)
	{
		string text = (path ?? "").Replace('\\', '/').TrimStart('/').ToLowerInvariant();
		if (!text.StartsWith("x64/audio/", StringComparison.Ordinal))
		{
			return false;
		}
		string text2 = text;
		int length = "x64/audio/".Length;
		string text3 = text2.Substring(length, text2.Length - length);
		if (!text3.Contains('/'))
		{
			return GunSoundGameIndex.IsOwnRelName(text3);
		}
		return text3.StartsWith("sfx/dlc_mgsnd", StringComparison.Ordinal);
	}
}
