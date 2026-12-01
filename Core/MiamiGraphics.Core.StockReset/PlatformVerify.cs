using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.StockReset;

public static class PlatformVerify
{
	public static readonly IReadOnlyDictionary<string, string> SteamApps = new Dictionary<string, string>
	{
		["Legacy"] = "271590",
		["Enhanced"] = "3240220"
	};

	private static readonly Regex AppName = new Regex("^[A-Za-z0-9._-]{1,80}$", RegexOptions.Compiled);

	private static readonly Regex AcfName = new Regex("^appmanifest_(\\d{3,10})\\.acf$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex AcfInstallDir = new Regex("\"installdir\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public static string DetectEdition(string gameRoot)
	{
		if (!File.Exists(Path.Combine(gameRoot, "GTA5_Enhanced.exe")) || File.Exists(Path.Combine(gameRoot, "GTA5.exe")))
		{
			return "Legacy";
		}
		return "Enhanced";
	}

	public static string DetectStore(string gameRoot)
	{
		if (File.Exists(Path.Combine(gameRoot, "steam_api64.dll")))
		{
			return "Steam";
		}
		if (gameRoot.Replace('/', '\\').Contains("\\steamapps\\common\\", StringComparison.OrdinalIgnoreCase))
		{
			return "Steam";
		}
		if (Directory.Exists(Path.Combine(gameRoot, ".egstore")))
		{
			return "Epic";
		}
		return "Rockstar";
	}

	public static string? SteamAppIdFor(string gameRoot)
	{
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(gameRoot);
			DirectoryInfo parent = directoryInfo.Parent;
			DirectoryInfo directoryInfo2 = parent?.Parent;
			if (parent == null || directoryInfo2 == null || !string.Equals(parent.Name, "common", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			foreach (FileInfo item in directoryInfo2.EnumerateFiles("appmanifest_*.acf"))
			{
				Match match = AcfName.Match(item.Name);
				if (match.Success)
				{
					string input;
					try
					{
						input = File.ReadAllText(item.FullName);
					}
					catch
					{
						continue;
					}
					Match match2 = AcfInstallDir.Match(input);
					if (match2.Success && string.Equals(match2.Groups[1].Value, directoryInfo.Name, StringComparison.OrdinalIgnoreCase))
					{
						return match.Groups[1].Value;
					}
				}
			}
		}
		catch
		{
		}
		return null;
	}

	public static (string AppName, string? Namespace, string? ItemId)? EpicIdentity(string gameRoot)
	{
		string path = Path.Combine(gameRoot, ".egstore");
		if (!Directory.Exists(path))
		{
			return null;
		}
		foreach (string item in Directory.EnumerateFiles(path, "*.mancpn"))
		{
			try
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(item));
				JsonElement root = jsonDocument.RootElement;
				string text = Get("AppName") ?? Get("appName");
				if (text == null || !AppName.IsMatch(text))
				{
					continue;
				}
				string text2 = Get("CatalogNamespace");
				string text3 = Get("CatalogItemId");
				return (text, (text2 != null && AppName.IsMatch(text2)) ? text2 : null, (text3 != null && AppName.IsMatch(text3)) ? text3 : null);
				string? Get(string name)
				{
					if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
					{
						return null;
					}
					return value.GetString();
				}
			}
			catch
			{
			}
		}
		return null;
	}

	public static PlatformVerifyAction ActionFor(string gameRoot)
	{
		string text = DetectStore(gameRoot);
		if (text == "Steam")
		{
			string text2 = SteamAppIdFor(gameRoot) ?? SteamApps[DetectEdition(gameRoot)];
			return new PlatformVerifyAction(text, "url", "steam://validate/" + text2, "steam");
		}
		if (text == "Epic")
		{
			(string, string, string)? tuple = EpicIdentity(gameRoot);
			if (!tuple.HasValue)
			{
				return new PlatformVerifyAction(text, "manual", null, "epic");
			}
			(string, string, string) value = tuple.Value;
			string item = value.Item1;
			string item2 = value.Item2;
			string item3 = value.Item3;
			string text3 = ((item2 != null && item3 != null) ? $"{item2}%3A{item3}%3A{item}" : Uri.EscapeDataString(item));
			return new PlatformVerifyAction(text, "url", "com.epicgames.launcher://apps/" + text3 + "?action=verify", "epic");
		}
		return new PlatformVerifyAction("Rockstar", "manual", null, "rockstar");
	}

	public static bool IsVerifyUrl(string? url)
	{
		if (url != null)
		{
			if (!Regex.IsMatch(url, "^steam://validate/\\d{3,10}$"))
			{
				return Regex.IsMatch(url, "^com\\.epicgames\\.launcher://apps/[A-Za-z0-9._%-]{1,260}\\?action=verify$");
			}
			return true;
		}
		return false;
	}
}
