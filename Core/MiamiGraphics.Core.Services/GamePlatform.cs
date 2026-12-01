using System;
using System.IO;

namespace MiamiGraphics.Core.Services;

public static class GamePlatform
{
	public static GamePlatformKind Detect(string? gtaRoot)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(gtaRoot) || !Directory.Exists(gtaRoot))
			{
				return GamePlatformKind.Unknown;
			}
			if (File.Exists(Path.Combine(gtaRoot, "steam_api64.dll")))
			{
				return GamePlatformKind.Steam;
			}
			bool flag = gtaRoot.IndexOf("\\Epic Games\\", StringComparison.OrdinalIgnoreCase) >= 0;
			if (File.Exists(Path.Combine(gtaRoot, "EOSSDK-Win64-Shipping.dll")) && (flag || Directory.Exists(Path.Combine(gtaRoot, ".egstore"))))
			{
				return GamePlatformKind.Epic;
			}
			if (gtaRoot.IndexOf("\\steamapps\\", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return GamePlatformKind.Steam;
			}
			if (flag)
			{
				return GamePlatformKind.Epic;
			}
			if (File.Exists(Path.Combine(gtaRoot, "GTA5.exe")) || File.Exists(Path.Combine(gtaRoot, "PlayGTAV.exe")))
			{
				return GamePlatformKind.Rockstar;
			}
			return GamePlatformKind.Unknown;
		}
		catch
		{
			return GamePlatformKind.Unknown;
		}
	}

	public static string Name(GamePlatformKind kind)
	{
		return kind switch
		{
			GamePlatformKind.Steam => "steam", 
			GamePlatformKind.Epic => "epic", 
			GamePlatformKind.Rockstar => "rockstar", 
			_ => "unknown", 
		};
	}
}
