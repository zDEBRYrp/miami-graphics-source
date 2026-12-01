using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MiamiGraphics.Core.GameCrash;

public static class ForeignModScan
{
	private static readonly string[] KnownFiles = new string[12]
	{
		"dinput8.dll", "ScriptHookV.dll", "ScriptHookVDotNet.asi", "ScriptHookVDotNet2.dll", "ScriptHookVDotNet3.dll", "dxgi.dll", "d3d11.dll", "d3d9.dll", "version.dll", "winmm.dll",
		"OpenIV.asi", "RagePluginHook.exe"
	};

	public static List<GameChange> Scan(string? gameRoot)
	{
		List<GameChange> list = new List<GameChange>();
		if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot))
		{
			return list;
		}
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (FileInfo item in new DirectoryInfo(gameRoot).EnumerateFiles("*.asi"))
		{
			Add(item, item.Name);
		}
		string[] knownFiles = KnownFiles;
		foreach (string path in knownFiles)
		{
			FileInfo fileInfo = new FileInfo(Path.Combine(gameRoot, path));
			if (fileInfo.Exists)
			{
				Add(fileInfo, fileInfo.Name);
			}
		}
		knownFiles = new string[4] { "mods", "scripts", "enbseries", "reshade-shaders" };
		foreach (string text in knownFiles)
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(Path.Combine(gameRoot, text));
			if (!directoryInfo.Exists)
			{
				continue;
			}
			DateTime lastWriteTimeUtc = directoryInfo.LastWriteTimeUtc;
			try
			{
				foreach (FileSystemInfo item2 in directoryInfo.EnumerateFileSystemInfos().Take(500))
				{
					if (item2.LastWriteTimeUtc > lastWriteTimeUtc)
					{
						lastWriteTimeUtc = item2.LastWriteTimeUtc;
					}
				}
			}
			catch
			{
			}
			if (seen.Add(text + "\\"))
			{
				list.Add(new GameChange(lastWriteTimeUtc, "foreign-file", "foreign", text + "\\", "", Removal: false));
			}
		}
		return list.OrderBy((GameChange c) => c.AtUtc).ToList();
		void Add(FileSystemInfo f, string name)
		{
			if (seen.Add(name))
			{
				list.Add(new GameChange(f.LastWriteTimeUtc, "foreign-file", "foreign", name, "", Removal: false));
			}
		}
	}
}
