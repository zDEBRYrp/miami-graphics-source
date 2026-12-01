using System;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services;

public static class MajesticAsiLoader
{
	private const int MaxLines = 3000;

	private static readonly Regex DllLine = new Regex("^\\[[0-9:.]+\\]\\s+(?<path>[A-Za-z]:\\\\.+\\.(?:dll|asi))\\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static string MultiplayerDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "majestic-launcher", "Multiplayer");

	public static bool IgnoresGameFolderAsi(string? gtaRoot)
	{
		return IgnoresGameFolderAsi(gtaRoot, MultiplayerDir);
	}

	internal static bool IgnoresGameFolderAsi(string? gtaRoot, string multiplayerDir)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(gtaRoot))
			{
				return false;
			}
			string text = Normalize(gtaRoot);
			string text2 = GamePath(Path.Combine(multiplayerDir, "majestic.json"));
			if (text2 == null || !string.Equals(Normalize(text2), text, StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			string path = Path.Combine(multiplayerDir, "logs");
			if (!Directory.Exists(path))
			{
				return false;
			}
			FileInfo fileInfo = null;
			FileInfo[] files = new DirectoryInfo(path).GetFiles("client_*.log");
			foreach (FileInfo fileInfo2 in files)
			{
				if (fileInfo == null || fileInfo2.LastWriteTimeUtc > fileInfo.LastWriteTimeUtc)
				{
					fileInfo = fileInfo2;
				}
			}
			if (fileInfo == null)
			{
				return false;
			}
			using FileStream stream = new FileStream(fileInfo.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			using StreamReader streamReader = new StreamReader(stream);
			bool result = false;
			for (int j = 0; j < 3000; j++)
			{
				string text3 = streamReader.ReadLine();
				if (text3 == null)
				{
					break;
				}
				Match match = DllLine.Match(text3);
				if (!match.Success)
				{
					continue;
				}
				string value = match.Groups["path"].Value;
				string fileName = Path.GetFileName(value);
				bool flag = value.EndsWith(".asi", StringComparison.OrdinalIgnoreCase);
				bool flag2 = string.Equals(fileName, "dinput8.dll", StringComparison.OrdinalIgnoreCase);
				if (flag || flag2)
				{
					if (flag || IsUnder(value, text))
					{
						return false;
					}
					result = true;
				}
			}
			return result;
		}
		catch
		{
			return false;
		}
	}

	private static string? GamePath(string majesticJson)
	{
		if (!File.Exists(majesticJson))
		{
			return null;
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(majesticJson));
		JsonElement value;
		return (jsonDocument.RootElement.ValueKind == JsonValueKind.Object && jsonDocument.RootElement.TryGetProperty("gtapath", out value) && value.ValueKind == JsonValueKind.String) ? value.GetString() : null;
	}

	private static string Normalize(string dir)
	{
		return Path.GetFullPath(dir.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
	}

	private static bool IsUnder(string file, string root)
	{
		string directoryName = Path.GetDirectoryName(Path.GetFullPath(file));
		if (directoryName != null)
		{
			return string.Equals(Normalize(directoryName), root, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}
}
