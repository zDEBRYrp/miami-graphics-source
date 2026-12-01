using System.IO;
using Microsoft.Win32;

namespace MiamiGraphics.Core.System;

public static class RageMpLocator
{
	private static readonly string[] ClientFiles = new string[2] { "ragemp_v.exe", "updater.exe" };

	public static bool IsInstalled()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\RAGE-MP");
			if (registryKey?.GetValue("rage_path") is string dir && LooksLikeClient(dir))
			{
				return true;
			}
		}
		catch
		{
		}
		try
		{
			DriveInfo[] drives = DriveInfo.GetDrives();
			foreach (DriveInfo driveInfo in drives)
			{
				try
				{
					if (driveInfo.DriveType != DriveType.Fixed || !driveInfo.IsReady)
					{
						continue;
					}
					string[] array = new string[3] { "RAGEMP", "RAGE Multiplayer", "Games\\RAGEMP" };
					foreach (string path in array)
					{
						if (LooksLikeClient(Path.Combine(driveInfo.RootDirectory.FullName, path)))
						{
							return true;
						}
					}
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
		return false;
	}

	private static bool LooksLikeClient(string dir)
	{
		if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
		{
			return false;
		}
		string[] clientFiles = ClientFiles;
		foreach (string path in clientFiles)
		{
			if (File.Exists(Path.Combine(dir, path)))
			{
				return true;
			}
		}
		return false;
	}
}
