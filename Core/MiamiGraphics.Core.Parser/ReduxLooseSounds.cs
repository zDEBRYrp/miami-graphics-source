using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MiamiGraphics.Core.Parser;

public static class ReduxLooseSounds
{
	public static string LibraryId(string reduxId)
	{
		return "libsnd_rdx_" + reduxId;
	}

	public static List<(string FullPath, string PackPath)> Find(string sourcePath, string updateRpfPath)
	{
		foreach (string item in Roots(sourcePath, updateRpfPath))
		{
			List<(string, string)> list = FindIn(item, updateRpfPath);
			if (list.Count > 0)
			{
				return list;
			}
		}
		return new List<(string, string)>();
	}

	private static List<(string FullPath, string PackPath)> FindIn(string root, string updateRpfPath)
	{
		List<(string, string)> list = new List<(string, string)>();
		IEnumerable<string> enumerable;
		try
		{
			enumerable = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToList();
		}
		catch (Exception)
		{
			return list;
		}
		string fullPath = Path.GetFullPath(updateRpfPath);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in enumerable)
		{
			if (string.Equals(Path.GetFullPath(item), fullPath, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text = Path.GetRelativePath(root, item).Replace('\\', '/');
			string fileName = Path.GetFileName(item);
			string text2 = null;
			if (fileName.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				int num = text.IndexOf("audio/sfx/", StringComparison.OrdinalIgnoreCase);
				if (num >= 0 && text.IndexOf('/', num + "audio/sfx/".Length) < 0)
				{
					text2 = "x64/audio/sfx/" + fileName;
				}
			}
			else if (fileName.EndsWith(".awc", StringComparison.OrdinalIgnoreCase))
			{
				text2 = fileName;
			}
			if (text2 != null && hashSet.Add(text2))
			{
				list.Add((item, text2));
			}
		}
		return list;
	}

	public static List<string> Stage(string sourcePath, string updateRpfPath, string destDir)
	{
		List<(string, string)> list = Find(sourcePath, updateRpfPath);
		if (list.Count == 0)
		{
			return new List<string>();
		}
		if (Directory.Exists(destDir))
		{
			Directory.Delete(destDir, recursive: true);
		}
		foreach (var item3 in list)
		{
			string item = item3.Item1;
			string item2 = item3.Item2;
			string text = Path.Combine(destDir, item2.Replace('/', Path.DirectorySeparatorChar));
			Directory.CreateDirectory(Path.GetDirectoryName(text));
			File.Copy(item, text, overwrite: true);
		}
		return list.Select(((string FullPath, string PackPath) x) => x.PackPath).ToList();
	}

	private static IEnumerable<string> Roots(string sourcePath, string updateRpfPath)
	{
		string path = (sourcePath ?? string.Empty).Trim().Trim('"');
		string dir;
		if (Directory.Exists(path))
		{
			dir = Path.GetFullPath(path);
		}
		else
		{
			dir = Path.GetDirectoryName(Path.GetFullPath(updateRpfPath));
			if (dir != null && string.Equals(Path.GetFileName(dir), "update", StringComparison.OrdinalIgnoreCase))
			{
				dir = Path.GetDirectoryName(dir);
			}
		}
		for (int level = 0; level < 2; level++)
		{
			if (dir == null)
			{
				break;
			}
			if (Path.GetPathRoot(dir) == dir)
			{
				break;
			}
			if (IsGameInstall(dir))
			{
				break;
			}
			if (UpdateRpfCount(dir) > 3)
			{
				break;
			}
			yield return dir;
			dir = Path.GetDirectoryName(dir);
		}
	}

	private static int UpdateRpfCount(string dir)
	{
		try
		{
			return Directory.EnumerateFiles(dir, "update.rpf", SearchOption.AllDirectories).Take(4).Count();
		}
		catch (Exception)
		{
			return int.MaxValue;
		}
	}

	private static bool IsGameInstall(string dir)
	{
		if (!File.Exists(Path.Combine(dir, "GTA5.exe")) && !File.Exists(Path.Combine(dir, "PlayGTAV.exe")))
		{
			return File.Exists(Path.Combine(dir, "GTA5_Enhanced.exe"));
		}
		return true;
	}
}
