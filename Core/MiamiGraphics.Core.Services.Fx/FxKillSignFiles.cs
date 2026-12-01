using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxKillSignFiles
{
	private static readonly Dictionary<string, (string Key, List<string> Paths)> _found = new Dictionary<string, (string, List<string>)>(StringComparer.Ordinal);

	private static readonly object Gate = new object();

	private static (string Stamp, Dictionary<string, byte[]?> Files)? _bytes;

	public static List<string> FindReticles(string updateRpf)
	{
		return Find(updateRpf, "reticle", ReticleBuilderService.LooksLikeReticleGfx);
	}

	public static List<string> FindHuds(string updateRpf)
	{
		return Find(updateRpf, "hud", FxAmmoHud.LooksLikeHudGfx);
	}

	private static List<string> Find(string updateRpf, string kind, Func<byte[], bool> match)
	{
		string text;
		try
		{
			FileInfo fileInfo = new FileInfo(updateRpf);
			text = $"{fileInfo.FullName}|{fileInfo.Length}|{fileInfo.LastWriteTimeUtc.Ticks}";
		}
		catch
		{
			return new List<string>();
		}
		lock (Gate)
		{
			if (_found.TryGetValue(kind, out (string, List<string>) value) && value.Item1 == text)
			{
				return value.Item2.ToList();
			}
		}
		List<string> list = PatchCustomizationSupport.FindFilesByContentInLiveArchive(updateRpf, (string n) => n.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase), match).Select(FxLiveBase.Norm).Distinct(StringComparer.OrdinalIgnoreCase)
			.OrderBy((string x) => x, StringComparer.Ordinal)
			.ToList();
		lock (Gate)
		{
			_found[kind] = (text, list);
		}
		return list.ToList();
	}

	public static byte[]? Extract(string updateRpf, string path)
	{
		string text;
		try
		{
			FileInfo fileInfo = new FileInfo(updateRpf);
			text = $"{fileInfo.FullName}|{fileInfo.Length}|{fileInfo.LastWriteTimeUtc.Ticks}";
		}
		catch
		{
			return null;
		}
		path = FxLiveBase.Norm(path);
		lock (Gate)
		{
			(string, Dictionary<string, byte[]>)? bytes = _bytes;
			(string, Dictionary<string, byte[]>) tuple;
			if (bytes.HasValue)
			{
				tuple = bytes.GetValueOrDefault();
				if (!(tuple.Item1 != text))
				{
					goto IL_00ca;
				}
			}
			_bytes = (tuple = (text, new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)));
			goto IL_00ca;
			IL_00ca:
			if (tuple.Item2.TryGetValue(path, out var value))
			{
				return value;
			}
		}
		byte[] array = PatchCustomizationSupport.TryExtractLiveFileBytes(updateRpf, path);
		lock (Gate)
		{
			(string, Dictionary<string, byte[]>)? bytes = _bytes;
			if (bytes.HasValue)
			{
				(string, Dictionary<string, byte[]>) valueOrDefault = bytes.GetValueOrDefault();
				if (valueOrDefault.Item1 == text)
				{
					valueOrDefault.Item2[path] = array;
				}
			}
		}
		return array;
	}

	private static string CachePath(string key)
	{
		return Path.Combine(FxState.CacheDir, "ks_" + key + ".gfx");
	}

	public static byte[]? LoadBuilt(string key)
	{
		try
		{
			string path = CachePath(key);
			if (!File.Exists(path))
			{
				return null;
			}
			byte[] array = File.ReadAllBytes(path);
			if (!ReticleBuilderService.LooksLikeReticleGfx(array) && !FxAmmoHud.LooksLikeHudGfx(array))
			{
				return null;
			}
			File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
			return array;
		}
		catch
		{
			return null;
		}
	}

	public static void SaveBuilt(string key, byte[] gfx)
	{
		try
		{
			Directory.CreateDirectory(FxState.CacheDir);
			File.WriteAllBytes(CachePath(key), gfx);
			foreach (FileInfo item in (from f in new DirectoryInfo(FxState.CacheDir).GetFiles("ks_*.gfx")
				orderby f.LastWriteTimeUtc descending
				select f).Skip(12))
			{
				try
				{
					item.Delete();
				}
				catch
				{
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[FxKillSign] кеш не сохранён: " + ex.Message);
		}
	}
}
