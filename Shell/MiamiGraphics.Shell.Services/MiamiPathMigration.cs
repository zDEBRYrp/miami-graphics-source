using System;
using System.IO;

namespace MiamiGraphics.Shell.Services;

internal static class MiamiPathMigration
{
	private const string LegacyName = "MiamiGraphics";

	private const string ModernName = "MiamiGraphics";

	public static void EnsureMiamiLayout()
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		string tempPath = Path.GetTempPath();
		TryRenameOne(folderPath);
		TryRenameOne(tempPath);
	}

	private static void TryRenameOne(string parent)
	{
		if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent))
		{
			return;
		}
		string text = Path.Combine(parent, "MiamiGraphics");
		string text2 = Path.Combine(parent, "MiamiGraphics");
		try
		{
			bool flag = Directory.Exists(text);
			bool num = flag && IsReparsePoint(text);
			bool flag2 = Directory.Exists(text2);
			if (num)
			{
				try
				{
					Directory.Delete(text, recursive: false);
					return;
				}
				catch (Exception)
				{
					return;
				}
			}
			if (flag && !flag2)
			{
				Directory.Move(text, text2);
			}
			else
			{
				_ = flag & flag2;
			}
		}
		catch (Exception)
		{
		}
	}

	private static bool IsReparsePoint(string path)
	{
		try
		{
			return (File.GetAttributes(path) & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint;
		}
		catch
		{
			return false;
		}
	}
}
