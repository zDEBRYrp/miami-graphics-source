using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MiamiGraphics.Core.System;

public sealed class MajesticLocator
{
	private static readonly string AppDataBase = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "majestic-launcher");

	public string? AppDataPath { get; }

	public string? ModsGraphicsPath { get; }

	public IReadOnlyList<string> PrefsFilePaths { get; }

	public string? PrefsFilePath
	{
		get
		{
			if (PrefsFilePaths.Count <= 0)
			{
				return null;
			}
			return PrefsFilePaths[0];
		}
	}

	public bool IsInstalled
	{
		get
		{
			if (AppDataPath != null)
			{
				return Directory.Exists(AppDataPath);
			}
			return false;
		}
	}

	private MajesticLocator(string? appData, string? modsGraphics, IReadOnlyList<string> prefs)
	{
		AppDataPath = appData;
		ModsGraphicsPath = modsGraphics;
		PrefsFilePaths = prefs;
	}

	public static MajesticLocator Locate()
	{
		if (!Directory.Exists(AppDataBase))
		{
			return new MajesticLocator(null, null, Array.Empty<string>());
		}
		string modsGraphics = Path.Combine(AppDataBase, "Multiplayer", "mods", "graphics");
		return new MajesticLocator(AppDataBase, modsGraphics, FindPrefsFiles(AppDataBase));
	}

	private static IReadOnlyList<string> FindPrefsFiles(string dir)
	{
		try
		{
			return (from p in Directory.EnumerateFiles(dir, "prefs*.json")
				where !p.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
				select p).OrderByDescending(File.GetLastWriteTimeUtc).ToList();
		}
		catch
		{
			return Array.Empty<string>();
		}
	}

	public (bool? Value, DateTime WrittenAt) ReadPrefsModSupport()
	{
		foreach (string prefsFilePath in PrefsFilePaths)
		{
			try
			{
				bool? flag = JsonNode.Parse(File.ReadAllText(prefsFilePath))?["settings"]?["enableModSupport"]?.GetValue<bool>();
				if (flag.HasValue)
				{
					bool valueOrDefault = flag == true;
					return (Value: valueOrDefault, WrittenAt: File.GetLastWriteTime(prefsFilePath));
				}
			}
			catch
			{
			}
		}
		return (Value: null, WrittenAt: DateTime.MinValue);
	}

	public bool IsModSupportEnabled()
	{
		(bool? Value, DateTime WrittenAt) tuple = ReadPrefsModSupport();
		bool? item = tuple.Value;
		DateTime item2 = tuple.WrittenAt;
		MajesticLaunchInfo majesticLaunchInfo = MajesticLauncherLog.ReadLastLaunch();
		if (item.HasValue)
		{
			bool valueOrDefault = item == true;
			if (!(majesticLaunchInfo?.ModSupport).HasValue || item2 > majesticLaunchInfo.At)
			{
				return valueOrDefault;
			}
		}
		return majesticLaunchInfo?.ModSupport ?? (item == true);
	}

	public IReadOnlyList<string> SetModSupportEnabled(bool enabled)
	{
		List<string> list = new List<string>();
		foreach (string prefsFilePath in PrefsFilePaths)
		{
			try
			{
				if (JsonNode.Parse(File.ReadAllText(prefsFilePath)) is JsonObject jsonObject)
				{
					JsonObject jsonObject2 = jsonObject["settings"] as JsonObject;
					if (jsonObject2 == null)
					{
						jsonObject2 = (JsonObject)(jsonObject["settings"] = new JsonObject());
					}
					jsonObject2["enableModSupport"] = enabled;
					jsonObject2["skipModVersionCheck"] = enabled;
					JsonSerializerOptions options = new JsonSerializerOptions
					{
						WriteIndented = true
					};
					string text = prefsFilePath + ".tmp";
					File.WriteAllText(text, jsonObject.ToJsonString(options));
					File.Move(text, prefsFilePath, overwrite: true);
					list.Add(prefsFilePath);
				}
			}
			catch (Exception)
			{
			}
		}
		return list;
	}

	public void EnsureModsGraphicsDir()
	{
		if (ModsGraphicsPath != null)
		{
			Directory.CreateDirectory(ModsGraphicsPath);
		}
	}

	public static string? ReadGamePath()
	{
		string source;
		return ReadGamePath(out source);
	}

	public static string? ReadGamePath(out string source)
	{
		return ChooseGamePath(Path.Combine(AppDataBase, "Multiplayer", "majestic.json"), FindPrefsFiles(AppDataBase), Path.Combine(AppDataBase, "logs"), out source);
	}

	internal static string? ChooseGamePath(string majesticJson, IEnumerable<string> prefsFiles, string? logsDir, out string source)
	{
		source = "majestic.json";
		string text = GamePathFrom(majesticJson);
		try
		{
			if (text != null && !IsPlainGtaFolder(text))
			{
				return text;
			}
			DateTime dateTime = (File.Exists(majesticJson) ? File.GetLastWriteTimeUtc(majesticJson) : DateTime.MinValue);
			(string, DateTime, string)? tuple = ReadPersistedGameInstall(prefsFiles, logsDir);
			if (tuple.HasValue)
			{
				(string, DateTime, string) valueOrDefault = tuple.GetValueOrDefault();
				if (valueOrDefault.Item2 > dateTime && IsPlainGtaFolder(valueOrDefault.Item1) && !SameFolder(valueOrDefault.Item1, text))
				{
					source = valueOrDefault.Item3;
					return valueOrDefault.Item1;
				}
			}
		}
		catch (Exception)
		{
		}
		return text;
	}

	internal static (string Path, DateTime AtUtc, string From)? ReadPersistedGameInstall(IEnumerable<string> prefsFiles, string? logsDir)
	{
		foreach (string prefsFile in prefsFiles)
		{
			try
			{
				string text = JsonNode.Parse(File.ReadAllText(prefsFile))?["gameInstall"]?["persisted"]?["path"]?.GetValue<string>();
				if (!string.IsNullOrWhiteSpace(text))
				{
					return (text, File.GetLastWriteTimeUtc(prefsFile), "выбор в лаунчере Majestic, " + Path.GetFileName(prefsFile));
				}
			}
			catch
			{
			}
		}
		if (logsDir == null)
		{
			return null;
		}
		MajesticGameInstallPersisted majesticGameInstallPersisted = MajesticLauncherLog.ReadLastGameInstallPersisted(logsDir);
		if ((object)majesticGameInstallPersisted != null)
		{
			return (majesticGameInstallPersisted.Path, majesticGameInstallPersisted.At.ToUniversalTime(), "выбор в лаунчере Majestic, main.log");
		}
		return null;
	}

	internal static string? GamePathFrom(string file)
	{
		try
		{
			if (!File.Exists(file))
			{
				return null;
			}
			string text = JsonNode.Parse(File.ReadAllText(file))?["gtapath"]?.GetValue<string>();
			if (string.IsNullOrWhiteSpace(text))
			{
				return null;
			}
			return Directory.Exists(text) ? text : null;
		}
		catch
		{
			return null;
		}
	}

	public static bool IsPlainGtaFolder(string? path)
	{
		try
		{
			return !string.IsNullOrWhiteSpace(path) && File.Exists(Path.Combine(path, "GTA5.exe"));
		}
		catch
		{
			return false;
		}
	}

	public static bool SameFolder(string? a, string? b)
	{
		if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
		{
			return false;
		}
		try
		{
			return string.Equals(Norm(a), Norm(b), StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
		}
		static string Norm(string p)
		{
			return Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
		}
	}

	public static bool IsLauncherRunning()
	{
		try
		{
			return Process.GetProcessesByName("majestic-launcher").Length != 0 || Process.GetProcessesByName("Majestic Launcher").Length != 0;
		}
		catch
		{
			return false;
		}
	}
}
