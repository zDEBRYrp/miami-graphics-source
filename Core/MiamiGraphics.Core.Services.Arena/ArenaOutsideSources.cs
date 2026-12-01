using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace MiamiGraphics.Core.Services.Arena;

public static class ArenaOutsideSources
{
	public const string Mark = "outside.v";

	public static readonly TimeSpan MissTtl = TimeSpan.FromDays(1.0);

	public static int VersionOf(string dir)
	{
		if (!Directory.Exists(dir))
		{
			return 0;
		}
		try
		{
			string path = Path.Combine(dir, "outside.v");
			int result;
			return (!File.Exists(path) || !int.TryParse(File.ReadAllText(path).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out result)) ? 1 : result;
		}
		catch
		{
			return 1;
		}
	}

	public static void WriteVersion(string dir, int version)
	{
		File.WriteAllText(Path.Combine(dir, "outside.v"), version.ToString(CultureInfo.InvariantCulture));
	}

	public static string MissPath(string baseDir, int version)
	{
		return Path.Combine(baseDir, $"outside_v{version}.missing");
	}

	public static bool MissFresh(string path, DateTime nowUtc)
	{
		try
		{
			if (!File.Exists(path))
			{
				return false;
			}
			if (!DateTime.TryParse(File.ReadAllText(path).Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result))
			{
				return false;
			}
			TimeSpan timeSpan = nowUtc - result;
			return timeSpan >= TimeSpan.Zero && timeSpan < MissTtl;
		}
		catch
		{
			return false;
		}
	}

	public static void WriteMiss(string path, DateTime nowUtc)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllText(path, nowUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
		}
		catch
		{
		}
	}

	public static void ClearMiss(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch
		{
		}
	}

	public static IReadOnlyList<(string key, int version)> Plan(int have, int latest, bool latestMissing, string latestKey, string firstKey)
	{
		List<(string, int)> list = new List<(string, int)>();
		if (have >= latest)
		{
			return list;
		}
		if (!latestMissing)
		{
			list.Add((latestKey, latest));
		}
		if (have == 0)
		{
			list.Add((firstKey, 1));
		}
		return list;
	}

	public static void Install(string tmp, string dir)
	{
		Recover(dir);
		string text = dir + ".old";
		if (Directory.Exists(text))
		{
			Directory.Delete(text, recursive: true);
		}
		bool flag = false;
		if (Directory.Exists(dir))
		{
			Directory.Move(dir, text);
			flag = true;
		}
		try
		{
			Directory.Move(tmp, dir);
		}
		catch
		{
			if (flag && !Directory.Exists(dir))
			{
				try
				{
					Directory.Move(text, dir);
				}
				catch
				{
				}
			}
			throw;
		}
		if (flag)
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	public static void Recover(string dir)
	{
		string text = dir + ".old";
		try
		{
			if (!Directory.Exists(dir) && Directory.Exists(text))
			{
				Directory.Move(text, dir);
			}
		}
		catch
		{
		}
	}
}
