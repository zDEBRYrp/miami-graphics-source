using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MiamiGraphics.Core.Services.Flags;

public static class FlagsBuilder
{
	public sealed record Item(string Sheet, byte[]? Rgba, string? CopyFrom);

	public sealed record Result(byte[] Rpf, IReadOnlyList<string> Files, IReadOnlyList<string> Notes);

	public sealed record Encoded(string Name, int Width, int Height, int Levels, byte[] Dxt, FlagEncodeStats Stats, bool Changed);

	public static Encoded EncodeItem(FlagGame game, Item item)
	{
		if (item == null || string.IsNullOrWhiteSpace(item.Sheet))
		{
			throw new FlagException("bad_input", "лист не указан");
		}
		FlagCatalog.Kind kind = FlagCatalog.BySheet(item.Sheet) ?? throw new FlagException("bad_input", "лист " + item.Sheet + " не флаг города");
		FlagSheetInfo flagSheetInfo = game.Sheet("kind:" + kind.Id) ?? throw new FlagException("bad_input", "листа " + item.Sheet + " в игре нет");
		int width = flagSheetInfo.Width;
		int height = flagSheetInfo.Height;
		int levels = flagSheetInfo.Levels;
		bool flag = item.Rgba != null;
		bool flag2 = !string.IsNullOrWhiteSpace(item.CopyFrom);
		if (flag == flag2)
		{
			throw new FlagException("bad_input", item.Sheet + ": нужен ровно один источник (пиксели или копия)");
		}
		byte[] array;
		FlagEncodeStats stats;
		if (flag2)
		{
			FlagSheetInfo flagSheetInfo2 = game.Sheet(item.CopyFrom) ?? throw new FlagException("bad_input", item.Sheet + ": источника " + item.CopyFrom + " нет");
			if (flagSheetInfo2.Width != width || flagSheetInfo2.Height != height || flagSheetInfo2.Levels != levels)
			{
				throw new FlagException("bad_input", $"{item.Sheet}: источник {flagSheetInfo2.Width}×{flagSheetInfo2.Height} L{flagSheetInfo2.Levels}, лист вида {width}×{height} L{levels}");
			}
			array = FlagCodec.CopyWithSleeve(flagSheetInfo2.Dxt, flagSheetInfo.Dxt, width, height, levels);
			int num = 0;
			int num2 = array.Length / 8;
			for (int i = 0; i < num2; i++)
			{
				if (!array.AsSpan(i * 8, 8).SequenceEqual(flagSheetInfo.Dxt.AsSpan(i * 8, 8)))
				{
					num++;
				}
			}
			stats = new FlagEncodeStats(num, num2, null);
		}
		else
		{
			if (item.Rgba.Length != width * height * 4)
			{
				throw new FlagException("bad_input", $"{item.Sheet}: пикселей {item.Rgba.Length} байт, лист {width}×{height} ждёт {width * height * 4}");
			}
			array = FlagCodec.Encode(item.Rgba, width, height, levels, flagSheetInfo.Dxt, out stats);
		}
		bool changed = !array.AsSpan().SequenceEqual(flagSheetInfo.Dxt);
		return new Encoded(flagSheetInfo.Sheet, width, height, levels, array, stats, changed);
	}

	public static Result Build(FlagGame game, IReadOnlyList<Item> items, Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		if (game == null)
		{
			throw new FlagException("bad_input", "игра не открыта");
		}
		if (items == null || items.Count == 0)
		{
			throw new FlagException("bad_input", "пустой пакет");
		}
		IGrouping<string, Item> grouping = items.GroupBy((Item i) => i.Sheet ?? "", StringComparer.OrdinalIgnoreCase).FirstOrDefault((IGrouping<string, Item> g) => g.Count() > 1);
		if (grouping != null)
		{
			throw new FlagException("bad_input", "лист " + grouping.Key + " дважды");
		}
		List<string> list = new List<string>();
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (Item item in items)
		{
			Encoded encoded = EncodeItem(game, item);
			string text = ((item.CopyFrom != null) ? ("копия " + item.CopyFrom) : $"блоков {encoded.Stats.ChangedBlocks}/{encoded.Stats.TotalBlocks}, PSNR {encoded.Stats.Psnr?.ToString("0.0") ?? "∞"}");
			if (!encoded.Changed)
			{
				list.Add(encoded.Name + ": как в игре, не едет");
				log("[flags] " + encoded.Name + ": без изменений");
			}
			else
			{
				dictionary[encoded.Name] = encoded.Dxt;
				list.Add(encoded.Name + ": " + text);
				log("[flags] " + encoded.Name + ": " + text);
			}
		}
		if (dictionary.Count == 0)
		{
			throw new FlagException("bad_input", "все листы как в игре, ставить нечего");
		}
		SortedDictionary<string, Dictionary<string, byte[]>> sortedDictionary = new SortedDictionary<string, Dictionary<string, byte[]>>(StringComparer.OrdinalIgnoreCase);
		string key;
		foreach (KeyValuePair<string, byte[]> item2 in dictionary)
		{
			item2.Deconstruct(out key, out var value);
			string text2 = key;
			byte[] value2 = value;
			IReadOnlyList<string> readOnlyList = game.FilesOf(text2);
			if (readOnlyList.Count == 0)
			{
				throw new FlagException("sheet_not_found", "лист " + text2 + " не найден ни в одном файле игры");
			}
			foreach (string item3 in readOnlyList)
			{
				if (!sortedDictionary.TryGetValue(item3, out var value3))
				{
					value3 = (sortedDictionary[item3] = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase));
				}
				value3[text2] = value2;
			}
		}
		string text3 = Path.Combine(Path.GetTempPath(), "mg_flags_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text3);
		try
		{
			FlagPatchReport flagPatchReport = new FlagPatchReport();
			foreach (KeyValuePair<string, Dictionary<string, byte[]>> item4 in sortedDictionary)
			{
				item4.Deconstruct(out key, out var value4);
				string text4 = key;
				Dictionary<string, byte[]> dxtBySheet = value4;
				byte[] bytes = FlagSheetPatcher.Patch(text4, game.FileRsc(text4), dxtBySheet, flagPatchReport);
				File.WriteAllBytes(Path.Combine(text3, text4.ToLowerInvariant()), bytes);
			}
			list.AddRange(flagPatchReport.Notes);
			byte[] array = BigMapAnalyzer.RepackFolderToOpenRpf(text3);
			log($"[flags] пакет: листов {dictionary.Count}, файлов {sortedDictionary.Count}, {array.Length:N0} байт");
			return new Result(array, sortedDictionary.Keys.ToList(), list);
		}
		finally
		{
			try
			{
				Directory.Delete(text3, recursive: true);
			}
			catch
			{
			}
		}
	}
}
