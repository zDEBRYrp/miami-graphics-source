using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class CoreReduxState
{
	private static string? _rootOverride;

	private static readonly string[] SideSuffixes = new string[4] { ".mgc-stage", ".mgc-swap", ".mgc-old", ".mgc-prestage" };

	public static string Root => _rootOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "core", "redux");

	internal static void UseRootForTests(string? root)
	{
		_rootOverride = root;
	}

	public static string DirFor(string target)
	{
		string s = Path.GetFullPath(target).ToLowerInvariant();
		string path = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).Substring(0, 16).ToLowerInvariant();
		return Path.Combine(Root, path);
	}

	public static string JournalFor(string target)
	{
		return Path.Combine(DirFor(target), Path.GetFileName(target).ToLowerInvariant() + ".mgcundo");
	}

	public static bool HasLeftovers(string target)
	{
		string[] sideSuffixes = SideSuffixes;
		foreach (string text in sideSuffixes)
		{
			if (File.Exists(target + text))
			{
				return true;
			}
		}
		return false;
	}

	public static bool HasState(string target)
	{
		try
		{
			return Directory.Exists(DirFor(target));
		}
		catch
		{
			return false;
		}
	}

	public static string? Reset(string target)
	{
		string text = null;
		string path = target + ".mgc-stage";
		string path2 = target + ".mgc-swap";
		string text2 = target + ".mgc-old";
		if (HasLeftovers(target))
		{
			if (!File.Exists(target) && File.Exists(text2))
			{
				File.Move(text2, target);
				text = "прежний файл возвращён на место";
			}
			else
			{
				text = ((File.Exists(path2) && !File.Exists(path)) ? "подмена была закончена" : "хвосты убраны");
			}
			DeleteQuiet(path);
			DeleteQuiet(path2);
			if (File.Exists(target))
			{
				DeleteQuiet(text2);
			}
			DeleteQuiet(target + ".mgc-prestage");
		}
		if (HasState(target))
		{
			try
			{
				Directory.Delete(DirFor(target), recursive: true);
				text = ((text == null) ? "состояние ядра стёрто" : (text + ", состояние ядра стёрто"));
			}
			catch (Exception ex)
			{
				DeleteQuiet(JournalFor(target));
				text = ((text == null) ? "" : (text + ", ")) + "состояние ядра стёрто не полностью (" + ex.GetType().Name + ")";
			}
		}
		return text;
	}

	public static void BeforeLegacyReplace(string target)
	{
		try
		{
			if (HasLeftovers(target) || HasState(target))
			{
				string text = Reset(target);
				if (text != null)
				{
					Console.WriteLine("[MgCore] " + Path.GetFileName(target) + ": перед записью прежним путём - " + text);
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[MgCore] {Path.GetFileName(target)}: уборка состояния ядра не удалась ({ex.GetType().Name}: {ex.Message})");
		}
	}

	private static void DeleteQuiet(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				FileAttributes attributes = File.GetAttributes(path);
				if (attributes.HasFlag(FileAttributes.ReadOnly))
				{
					File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
				}
				File.Delete(path);
			}
		}
		catch
		{
		}
	}
}
