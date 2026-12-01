using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using ImageMagick;
using MiamiGraphics.Core.Services.Arena;

namespace MiamiGraphics.Core.Services.GasSigns;

public static class GasSignBuilder
{
	public sealed record Plaque(string Area, byte[] Png);

	public sealed record Result(byte[] Rpf, IReadOnlyList<string> Files, IReadOnlyList<string> Notes);

	public static Dictionary<string, byte[]> BuildFiles(GasSignGame game, IReadOnlyList<Plaque> plaques, List<string> notes, Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		if (game == null)
		{
			throw new GasSignException("bad_input", "игра не открыта");
		}
		if (plaques == null || plaques.Count == 0)
		{
			throw new GasSignException("bad_input", "нет плашек");
		}
		IGrouping<string, Plaque> grouping = plaques.GroupBy((Plaque p) => p.Area ?? "", StringComparer.OrdinalIgnoreCase).FirstOrDefault((IGrouping<string, Plaque> g) => g.Count() > 1);
		if (grouping != null)
		{
			throw new GasSignException("bad_input", "рамка " + grouping.Key + " дважды");
		}
		SortedDictionary<string, List<(GasSignCatalog.Sheet, GasSignCatalog.Area, MagickImage)>> sortedDictionary = new SortedDictionary<string, List<(GasSignCatalog.Sheet, GasSignCatalog.Area, MagickImage)>>(StringComparer.OrdinalIgnoreCase);
		List<MagickImage> list = new List<MagickImage>();
		try
		{
			foreach (Plaque plaque in plaques)
			{
				(GasSignCatalog.Sheet, GasSignCatalog.Area) tuple = GasSignCatalog.AreaById(plaque.Area) ?? throw new GasSignException("bad_input", "рамки " + plaque.Area + " нет в описи");
				if (plaque.Png == null || plaque.Png.Length == 0)
				{
					throw new GasSignException("bad_input", plaque.Area + ": пустая картинка");
				}
				MagickImage magickImage;
				try
				{
					magickImage = new MagickImage(plaque.Png);
				}
				catch (Exception ex)
				{
					throw new GasSignException("bad_input", plaque.Area + ": картинка не читается (" + ex.Message + ")");
				}
				if (magickImage.Width < 4 || magickImage.Height < 4 || magickImage.Width > 4096 || magickImage.Height > 4096)
				{
					magickImage.Dispose();
					throw new GasSignException("bad_input", $"{plaque.Area}: картинка {magickImage.Width}x{magickImage.Height}");
				}
				list.Add(magickImage);
				int num = 0;
				foreach (GasSignCatalog.SheetFile file in tuple.Item1.Files)
				{
					if (!game.Has(file.File))
					{
						notes.Add(file.File + ": нет в игре, пропуск");
						continue;
					}
					if (!sortedDictionary.TryGetValue(file.File, out var value))
					{
						value = (sortedDictionary[file.File] = new List<(GasSignCatalog.Sheet, GasSignCatalog.Area, MagickImage)>());
					}
					value.Add((tuple.Item1, tuple.Item2, magickImage));
					num++;
				}
				if (num == 0)
				{
					throw new GasSignException("sheet_not_found", "лист " + tuple.Item1.Texture + " не найден в игре");
				}
			}
			Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
			foreach (var (text2, source) in sortedDictionary)
			{
				GasSignGame.Res res = new GasSignGame.Res(text2, game.FileRsc(text2));
				int num2 = 0;
				foreach (IGrouping<string, (GasSignCatalog.Sheet, GasSignCatalog.Area, MagickImage)> item3 in source.GroupBy(((GasSignCatalog.Sheet s, GasSignCatalog.Area a, MagickImage img) e) => e.s.Texture, StringComparer.OrdinalIgnoreCase))
				{
					List<Texture> list4 = res.Find(item3.Key);
					if (list4.Count == 0)
					{
						notes.Add(text2 + ": листа " + item3.Key + " нет, пропуск");
						continue;
					}
					foreach (Texture item4 in list4)
					{
						int width = item4.Width;
						int height = item4.Height;
						byte[] array = ArenaBuilder.Pixels(item4);
						foreach (var item5 in item3)
						{
							GasSignCatalog.Area item = item5.Item2;
							MagickImage item2 = item5.Item3;
							PutPlaque(array, width, height, item.Uv, item2);
						}
						ArenaBuilder.Encode(item4, array, width, height);
						num2++;
						notes.Add($"{text2}: {item4.Name} {width}x{height} {item4.Format}, рамок {item3.Count()}");
					}
				}
				if (num2 != 0)
				{
					dictionary[text2] = res.Save();
					log($"[gassigns] {text2}: листов {num2}");
				}
			}
			if (dictionary.Count == 0)
			{
				throw new GasSignException("sheet_not_found", "ни одного листа не нашлось в игре");
			}
			return dictionary;
		}
		finally
		{
			foreach (MagickImage item6 in list)
			{
				item6.Dispose();
			}
		}
	}

	public static Result Build(GasSignGame game, IReadOnlyList<Plaque> plaques, Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		List<string> notes = new List<string>();
		Dictionary<string, byte[]> dictionary = BuildFiles(game, plaques, notes, log);
		string text = Path.Combine(Path.GetTempPath(), "mg_gassigns_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			foreach (var (text3, bytes) in dictionary)
			{
				File.WriteAllBytes(Path.Combine(text, text3.ToLowerInvariant()), bytes);
			}
			byte[] array2 = BigMapAnalyzer.RepackFolderToOpenRpf(text);
			log($"[gassigns] пакет: плашек {plaques.Count}, файлов {dictionary.Count}, {array2.Length:N0} байт");
			return new Result(array2, dictionary.Keys.ToList(), notes);
		}
		finally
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

	public static void PutPlaque(byte[] px, int w, int h, double[] uv, MagickImage src)
	{
		int num = Math.Clamp((int)Math.Round(uv[0] * (double)w), 0, w - 1);
		int num2 = Math.Clamp((int)Math.Round(uv[1] * (double)h), 0, h - 1);
		int num3 = Math.Clamp((int)Math.Round(uv[2] * (double)w), num + 1, w);
		int num4 = Math.Clamp((int)Math.Round(uv[3] * (double)h), num2 + 1, h);
		int num5 = num3 - num;
		int num6 = num4 - num2;
		using MagickImage magickImage = (MagickImage)src.Clone();
		magickImage.FilterType = FilterType.Lanczos;
		magickImage.Resize(new MagickGeometry((uint)num5, (uint)num6)
		{
			IgnoreAspectRatio = true
		});
		magickImage.ColorSpace = ColorSpace.sRGB;
		using IPixelCollection<ushort> pixelCollection = magickImage.GetPixels();
		byte[] array = pixelCollection.ToByteArray(PixelMapping.RGBA) ?? throw new GasSignException("error", "плашка не читается");
		for (int i = 0; i < num6; i++)
		{
			for (int j = 0; j < num5; j++)
			{
				int num7 = (i * num5 + j) * 4;
				int num8 = ((num2 + i) * w + num + j) * 4;
				int num9 = array[num7 + 3];
				if (num9 != 0)
				{
					px[num8] = (byte)((array[num7 + 2] * num9 + px[num8] * (255 - num9)) / 255);
					px[num8 + 1] = (byte)((array[num7 + 1] * num9 + px[num8 + 1] * (255 - num9)) / 255);
					px[num8 + 2] = (byte)((array[num7] * num9 + px[num8 + 2] * (255 - num9)) / 255);
					px[num8 + 3] = (byte)(num9 + px[num8 + 3] * (255 - num9) / 255);
				}
			}
		}
		ArenaBuilder.Bleed(px, w, num, num2, num3, num4, Math.Max(0, num - 1), Math.Max(0, num2 - 1), Math.Min(w, num3 + 1), Math.Min(h, num4 + 1));
	}
}
