using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MiamiGraphics.Core.Services.Arena;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingStickers
{
	public static int Graft(IEnumerable<ArenaSticker>? stickers, string coreDir, string outDir, Func<string, byte[]?> image, List<string> files, List<string> warnings)
	{
		int num = 0;
		foreach (IGrouping<string, ArenaSticker> item in (stickers ?? Enumerable.Empty<ArenaSticker>()).Where((ArenaSticker s) => !string.IsNullOrEmpty(s.Host) && !string.IsNullOrEmpty(s.Mesh) && !string.IsNullOrEmpty(s.Image)).Take(80).GroupBy((ArenaSticker s) => s.Host, StringComparer.OrdinalIgnoreCase))
		{
			string key = item.Key;
			if (key.Any((char ch) => !char.IsAsciiLetterOrDigit(ch) && ch != '_'))
			{
				warnings.Add("наклейки: кривое имя модели " + key);
				continue;
			}
			string text = null;
			string[] array = new string[4]
			{
				Path.Combine(outDir, key + ".ydr"),
				Path.Combine(outDir, key + ".yft"),
				Path.Combine(coreDir, key + ".yft"),
				Path.Combine(coreDir, key + ".ydr")
			};
			foreach (string text2 in array)
			{
				if (File.Exists(text2))
				{
					text = text2;
					break;
				}
			}
			if (text == null)
			{
				warnings.Add("наклейки: нет модели " + key);
				continue;
			}
			List<(ArenaBuilder.ModelMesh, byte[], string)> list = new List<(ArenaBuilder.ModelMesh, byte[], string)>();
			foreach (ArenaSticker item2 in item)
			{
				string text3 = ((item2.Kind == "text" && !string.IsNullOrWhiteSpace(item2.Text?.Text)) ? ("«" + item2.Text.Text + "»") : item2.Name);
				try
				{
					if (!string.IsNullOrWhiteSpace(item2.Name) && !item2.Name.Any((char ch) => !char.IsAsciiLetterOrDigit(ch) && ch != '_'))
					{
						byte[] array2 = image(item2.Mesh);
						ArenaBuilder.ModelMesh modelMesh = ((array2 != null) ? ArenaBuilder.ReadModelMesh(array2) : null);
						byte[] array3 = image(item2.Image);
						if (modelMesh == null || array3 == null)
						{
							warnings.Add("наклейка " + text3 + ": нет сетки или картинки");
						}
						else
						{
							list.Add((modelMesh, array3, item2.Name));
						}
					}
				}
				catch (Exception ex)
				{
					warnings.Add("наклейка " + text3 + ": " + ex.Message);
				}
			}
			if (list.Count == 0)
			{
				continue;
			}
			try
			{
				bool flag = text.EndsWith(".yft", StringComparison.OrdinalIgnoreCase);
				byte[] bytes = ArenaBuilder.GraftStickers(File.ReadAllBytes(text), flag, list);
				string text4 = key + (flag ? ".yft" : ".ydr");
				File.WriteAllBytes(Path.Combine(outDir, text4), bytes);
				if (!files.Contains(text4, StringComparer.OrdinalIgnoreCase))
				{
					files.Add(text4);
				}
				num += list.Count;
			}
			catch (Exception ex2)
			{
				warnings.Add("наклейки на " + key + ": " + ex2.Message);
			}
		}
		return num;
	}
}
