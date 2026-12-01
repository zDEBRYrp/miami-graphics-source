using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MiamiGraphics.Core.Services.Mapping;

public static class LampGameBase
{
	public static int Ensure(string gtaRoot, IEnumerable<string> files, string dir, string? cacheDir = null)
	{
		Directory.CreateDirectory(dir);
		List<string> list = files.Where((string f) => !File.Exists(Path.Combine(dir, f))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		if (list.Count > 0)
		{
			VanillaGameIndex.EnsureKeys();
			foreach (var (path, bytes) in InteriorVanillaSource.Find(gtaRoot, list, cacheDir))
			{
				string text2 = Path.Combine(dir, Path.GetFileName(path));
				string text3 = text2 + ".tmp";
				File.WriteAllBytes(text3, bytes);
				File.Move(text3, text2, overwrite: true);
			}
		}
		return files.Count((string f) => File.Exists(Path.Combine(dir, f)));
	}
}
