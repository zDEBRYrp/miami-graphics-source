using System;
using System.Collections.Generic;
using System.IO;
using System.Management;
using System.Text.Json;
using System.Threading.Tasks;
using System.Xml;
using Microsoft.Win32;

namespace MiamiGraphics.Core.System;

public class HardwareLocator
{
	public static Func<string> OverrideProvider { get; set; }

	public string FindGtaPath()
	{
		try
		{
			string text = OverrideProvider?.Invoke();
			if (!string.IsNullOrWhiteSpace(text) && Directory.Exists(text) && File.Exists(Path.Combine(text, "GTA5.exe")))
			{
				return text;
			}
		}
		catch
		{
		}
		return FindGtaPathAuto();
	}

	public string FindGtaPathAuto()
	{
		using (IEnumerator<GtaCandidate> enumerator = EnumerateGtaCandidates().GetEnumerator())
		{
			if (enumerator.MoveNext())
			{
				return enumerator.Current.Path;
			}
		}
		return null;
	}

	public List<GtaCopy> FindGtaCopies()
	{
		try
		{
			return GtaCopyScanner.Merge(EnumerateGtaCandidates());
		}
		catch
		{
			return new List<GtaCopy>();
		}
	}

	private IEnumerable<GtaCandidate> EnumerateGtaCandidates()
	{
		string path = SafeRegistry("SOFTWARE\\Majestic\\LauncherX", "InstallPath");
		if (IsValidGtaPath(path))
		{
			yield return new GtaCandidate(path, "majestic");
		}
		path = SafeRegistry("SOFTWARE\\RAGE-MP\\Client", "gtapath");
		if (IsValidGtaPath(path))
		{
			yield return new GtaCandidate(path, "ragemp");
		}
		foreach (string item in SafeList(FindSteamGtaPaths))
		{
			yield return new GtaCandidate(item, "steam");
		}
		foreach (string item2 in SafeList(FindEpicGtaPaths))
		{
			yield return new GtaCandidate(item2, "epic");
		}
		string[] array = new string[3] { "SOFTWARE\\WOW6432Node\\Rockstar Games\\Grand Theft Auto V Legacy", "SOFTWARE\\WOW6432Node\\Rockstar Games\\Grand Theft Auto V", "SOFTWARE\\WOW6432Node\\Rockstar Games\\GTAV" };
		foreach (string keyPath in array)
		{
			path = SafeRegistry(keyPath, "InstallFolder");
			if (IsValidGtaPath(path))
			{
				yield return new GtaCandidate(path, "rockstar");
			}
		}
		foreach (string item3 in SafeList(FallbackDiskSearchAll))
		{
			yield return new GtaCandidate(item3, "disk");
		}
	}

	private static List<string> SafeList(Func<List<string>> f)
	{
		try
		{
			return f();
		}
		catch
		{
			return new List<string>();
		}
	}

	private string SafeRegistry(string keyPath, string valueName)
	{
		try
		{
			return GetPathFromRegistry(keyPath, valueName);
		}
		catch
		{
			return null;
		}
	}

	public string FindGpuName()
	{
		try
		{
			Task<string> task = Task.Run(() => FindGpuNameCore());
			return task.Wait(TimeSpan.FromSeconds(10.0)) ? task.Result : "Unknown GPU";
		}
		catch
		{
			return "Unknown GPU";
		}
	}

	private string FindGpuNameCore()
	{
		string gpuFromSettingsXml = GetGpuFromSettingsXml();
		if (!string.IsNullOrEmpty(gpuFromSettingsXml) && IsGpuPhysicallyPresent(gpuFromSettingsXml))
		{
			return gpuFromSettingsXml;
		}
		string text = null;
		string text2 = null;
		string text3 = null;
		using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("select Name from Win32_VideoController"))
		{
			foreach (ManagementObject item in managementObjectSearcher.Get())
			{
				string text4 = item["Name"]?.ToString();
				if (!string.IsNullOrEmpty(text4) && !text4.Contains("Intel") && !text4.Contains("HD Graphics") && !text4.Contains("UHD"))
				{
					if (text4.Contains("NVIDIA"))
					{
						text = text4;
					}
					else if (text4.Contains("AMD") || text4.Contains("Radeon"))
					{
						text2 = text4;
					}
					else
					{
						text3 = text4;
					}
				}
			}
		}
		return text ?? text2 ?? text3 ?? "Unknown GPU";
	}

	private List<string> FindSteamGtaPaths()
	{
		List<string> list = new List<string>();
		string text = GetPathFromRegistry("SOFTWARE\\WOW6432Node\\Valve\\Steam", "InstallPath") ?? GetPathFromRegistry("SOFTWARE\\Valve\\Steam", "InstallPath");
		if (string.IsNullOrEmpty(text))
		{
			return list;
		}
		string path = Path.Combine(text, "steamapps\\libraryfolders.vdf");
		if (!File.Exists(path))
		{
			return list;
		}
		foreach (string item in GtaCopyScanner.ParseSteamLibraries(File.ReadAllText(path)))
		{
			string[] array = new string[2] { "steamapps\\common\\Grand Theft Auto V Legacy", "steamapps\\common\\Grand Theft Auto V" };
			foreach (string path2 in array)
			{
				string text2 = Path.Combine(item, path2);
				if (IsValidGtaPath(text2))
				{
					list.Add(text2);
				}
			}
		}
		return list;
	}

	private List<string> FindEpicGtaPaths()
	{
		List<string> list = new List<string>();
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic\\EpicGamesLauncher\\Data\\Manifests");
		if (!Directory.Exists(path))
		{
			return list;
		}
		string[] files = Directory.GetFiles(path, "*.item");
		foreach (string path2 in files)
		{
			try
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(path2));
				if (jsonDocument.RootElement.TryGetProperty("InstallLocation", out var value))
				{
					string text = value.GetString();
					if (IsValidGtaPath(text))
					{
						list.Add(text);
					}
				}
			}
			catch
			{
			}
		}
		return list;
	}

	private string GetPathFromRegistry(string keyPath, string valueName)
	{
		using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey(keyPath);
		return registryKey?.GetValue(valueName)?.ToString();
	}

	private bool IsValidGtaPath(string path)
	{
		if (!string.IsNullOrEmpty(path))
		{
			return File.Exists(Path.Combine(path, "GTA5.exe"));
		}
		return false;
	}

	private List<string> FallbackDiskSearchAll()
	{
		List<string> list = new List<string>();
		string[] array = new string[45]
		{
			"Program Files\\Rockstar Games\\Grand Theft Auto V Legacy", "Program Files (x86)\\Rockstar Games\\Grand Theft Auto V Legacy", "Program Files (x86)\\Steam\\steamapps\\common\\Grand Theft Auto V Legacy", "Steam\\steamapps\\common\\Grand Theft Auto V Legacy", "SteamLibrary\\steamapps\\common\\Grand Theft Auto V Legacy", "Rockstar Games\\Grand Theft Auto V Legacy", "Games\\Grand Theft Auto V Legacy", "Grand Theft Auto V Legacy", "Program Files\\Rockstar Games\\Grand Theft Auto V", "Program Files (x86)\\Rockstar Games\\Grand Theft Auto V",
			"Program Files (x86)\\Steam\\steamapps\\common\\Grand Theft Auto V", "Steam\\steamapps\\common\\Grand Theft Auto V", "SteamLibrary\\steamapps\\common\\Grand Theft Auto V", "SteamLibrary\\steamapps\\common\\GTAV", "Program Files\\Epic Games\\GTAV", "Program Files\\Epic Games\\Grand Theft Auto V", "Epic Games\\GTAV", "Epic Games\\Grand Theft Auto V", "Games\\GTA V", "Games\\Grand Theft Auto V",
			"Games\\GTAV", "Games\\GTA5", "GTA V", "Grand Theft Auto V", "GTAV", "GTA5", "Rockstar\\GTA V", "Rockstar\\Grand Theft Auto V", "Rockstar Games\\GTA V", "Rockstar Games\\GTAV",
			"Repack\\GTA V", "Repack\\Grand Theft Auto V", "Games\\Repack\\GTA V", "Games\\Repack\\Grand Theft Auto V", "GTA5RP", "GTA RP", "GTARP", "Games\\GTA RP", "Games\\GTARP", "Majestic\\GTA V",
			"RAGEMP\\client_resources\\game", "RAGE Multiplayer\\client_resources\\game", "SteamLibrary1\\steamapps\\common\\Grand Theft Auto V", "SteamLibrary2\\steamapps\\common\\Grand Theft Auto V", "SteamLibrary3\\steamapps\\common\\Grand Theft Auto V"
		};
		DriveInfo[] drives = DriveInfo.GetDrives();
		foreach (DriveInfo driveInfo in drives)
		{
			try
			{
				if (driveInfo.DriveType != DriveType.Fixed || !driveInfo.IsReady)
				{
					continue;
				}
				goto IL_01c5;
			}
			catch
			{
			}
			continue;
			IL_01c5:
			string[] array2 = array;
			foreach (string path in array2)
			{
				try
				{
					string text = Path.Combine(driveInfo.RootDirectory.FullName, path);
					if (IsValidGtaPath(text))
					{
						list.Add(text);
					}
				}
				catch
				{
				}
			}
		}
		return list;
	}

	private string GetGpuFromSettingsXml()
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Rockstar Games\\GTA V\\settings.xml");
		if (!File.Exists(text))
		{
			return null;
		}
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.Load(text);
			return xmlDocument.SelectSingleNode("//GraphicsAdapter")?.InnerText?.Trim();
		}
		catch
		{
			return null;
		}
	}

	private bool IsGpuPhysicallyPresent(string gpuName)
	{
		using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("select Name from Win32_VideoController"))
		{
			foreach (ManagementObject item in managementObjectSearcher.Get())
			{
				if (item["Name"]?.ToString() == gpuName)
				{
					return true;
				}
			}
		}
		return false;
	}
}
