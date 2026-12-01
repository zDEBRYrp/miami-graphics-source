using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MiamiGraphics.Core.Services.WorldLook;

public static class WorldLookBuilder
{
	public sealed record Edit(string Target, string Sheet, byte[] Rgba, int Width, int Height);

	public sealed record Result(byte[] Rpf, IReadOnlyList<string> Files, IReadOnlyList<string> Notes);

	public static Result Build(string gameRoot, string kind, IReadOnlyList<Edit> edits, Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		if (edits == null || edits.Count == 0)
		{
			throw new WorldLookException("bad_input", "пустой пакет");
		}
		List<string> list = new List<string>();
		Dictionary<string, (WorldResource, string, Dictionary<string, byte[]>)> dictionary = new Dictionary<string, (WorldResource, string, Dictionary<string, byte[]>)>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (IGrouping<string, Edit> item in edits.GroupBy((Edit e) => e.Target, StringComparer.OrdinalIgnoreCase))
		{
			WorldLookTarget worldLookTarget = WorldLookCatalog.Target(kind, item.Key) ?? throw new WorldLookException("bad_input", $"цели {kind}/{item.Key} нет");
			if (!WorldLookReader.Present(gameRoot, worldLookTarget))
			{
				throw new WorldLookException("no_file", kind + "/" + worldLookTarget.Id + ": файлов цели в игре нет");
			}
			Dictionary<string, List<(WorldResource, WorldSheet)>> dictionary2 = WorldLookReader.SheetsOf(gameRoot, worldLookTarget);
			foreach (Edit item2 in item)
			{
				if (!hashSet.Add(worldLookTarget.Id + "|" + item2.Sheet))
				{
					throw new WorldLookException("bad_input", worldLookTarget.Id + ": лист " + item2.Sheet + " дважды");
				}
				if (!dictionary2.TryGetValue(item2.Sheet, out var value))
				{
					throw new WorldLookException("sheet_not_found", worldLookTarget.Id + ": листа " + item2.Sheet + " нет");
				}
				if (!WorldLookReader.Editable(worldLookTarget, value))
				{
					throw new WorldLookException("bad_input", worldLookTarget.Id + ": лист " + item2.Sheet + " не правится");
				}
				if (item2.Rgba == null || item2.Width <= 0 || item2.Height <= 0 || item2.Rgba.Length != item2.Width * item2.Height * 4)
				{
					throw new WorldLookException("bad_input", worldLookTarget.Id + "/" + item2.Sheet + ": пиксели не того размера");
				}
				foreach (var (worldResource, worldSheet) in value)
				{
					if (!WorldLookCodec.CanEncode(worldSheet.Format))
					{
						throw new WorldLookException("unsupported", $"{worldResource.Name}/{worldSheet.Name}: формат {worldSheet.Format} не записывается");
					}
					byte[] value2 = WorldLookCodec.Encode(WorldLookCodec.Resize(item2.Rgba, item2.Width, item2.Height, worldSheet.Width, worldSheet.Height), worldSheet.Width, worldSheet.Height, worldSheet.Levels, worldSheet.Format);
					if (!dictionary.TryGetValue(worldResource.Path, out var value3))
					{
						value3 = (dictionary[worldResource.Path] = (worldResource, worldLookTarget.OutFolder, new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)));
					}
					value3.Item3[worldSheet.Name] = value2;
					list.Add($"{worldResource.Name}/{worldSheet.Name}: {worldSheet.Width}x{worldSheet.Height} {worldSheet.Format} L{worldSheet.Levels}");
					log($"[world-{kind}] {worldResource.Name}/{worldSheet.Name}: {worldSheet.Width}x{worldSheet.Height} {worldSheet.Format}");
				}
			}
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_world_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			List<string> list2 = new List<string>();
			foreach (var (_, tuple4) in dictionary.OrderBy((KeyValuePair<string, (WorldResource Res, string Folder, Dictionary<string, byte[]> Sheets)> kv) => kv.Key, StringComparer.OrdinalIgnoreCase))
			{
				byte[] bytes = WorldLookSheets.Patch(tuple4.Item1, tuple4.Item3);
				string obj = ((tuple4.Item2 == null) ? text : Path.Combine(text, tuple4.Item2));
				Directory.CreateDirectory(obj);
				string text3 = tuple4.Item1.Name.ToLowerInvariant();
				if (File.Exists(Path.Combine(obj, text3)))
				{
					throw new WorldLookException("bad_input", "файл " + text3 + " дважды в пакете");
				}
				File.WriteAllBytes(Path.Combine(obj, text3), bytes);
				list2.Add((tuple4.Item2 == null) ? text3 : (tuple4.Item2 + "/" + text3));
			}
			byte[] array = BigMapAnalyzer.RepackFolderToOpenRpf(text);
			log($"[world-{kind}] пакет: файлов {list2.Count}, {array.Length:N0} байт");
			return new Result(array, list2, list);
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
}
