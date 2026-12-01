using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Mapping;

namespace MiamiGraphics.Core.Services.WorldLook;

public static class WorldLookGame
{
	private sealed record Opened(string Stamp, RpfFile Rpf, Dictionary<string, RpfFileEntry> Files, Dictionary<string, List<string>> Folders);

	private static readonly ConcurrentDictionary<string, Opened> _open = new ConcurrentDictionary<string, Opened>(StringComparer.OrdinalIgnoreCase);

	private static readonly object _gate = new object();

	public static string Norm(string path)
	{
		return (path ?? "").Replace('\\', '/').Trim('/').ToLowerInvariant();
	}

	public static (string Archive, string Inner)? Split(string gameRoot, string path)
	{
		string text = Norm(path);
		int startIndex = 0;
		int num;
		string text2;
		while (true)
		{
			num = text.IndexOf(".rpf/", startIndex, StringComparison.Ordinal);
			if (num < 0)
			{
				return null;
			}
			text2 = text.Substring(0, num + 4);
			if (File.Exists(Path.Combine(gameRoot, text2.Replace('/', Path.DirectorySeparatorChar))))
			{
				break;
			}
			startIndex = num + 5;
		}
		string text3 = text;
		int num2 = num + 5;
		return (text2, text3.Substring(num2, text3.Length - num2));
	}

	private static string StampOf(string file)
	{
		FileInfo fileInfo = new FileInfo(file);
		if (!fileInfo.Exists)
		{
			return "-";
		}
		return $"{fileInfo.Length}:{fileInfo.LastWriteTimeUtc.Ticks}";
	}

	public static string Stamp(string gameRoot, IEnumerable<string> paths)
	{
		IEnumerable<string> values = from a in (from p in paths
				select Split(gameRoot, p)?.Archive into a
				where a != null
				select a).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string a) => a, StringComparer.OrdinalIgnoreCase)
			select a + "=" + StampOf(Path.Combine(gameRoot, a.Replace('/', Path.DirectorySeparatorChar)));
		return string.Join("|", values);
	}

	private static Opened Open(string gameRoot, string archive)
	{
		string fullPath = Path.GetFullPath(Path.Combine(gameRoot, archive.Replace('/', Path.DirectorySeparatorChar)));
		string text = StampOf(fullPath);
		if (_open.TryGetValue(fullPath, out Opened value) && value.Stamp == text)
		{
			return value;
		}
		lock (_gate)
		{
			if (_open.TryGetValue(fullPath, out value) && value.Stamp == text)
			{
				return value;
			}
			VanillaGameIndex.EnsureKeys();
			RpfFile rpfFile = new RpfFile(fullPath, archive);
			try
			{
				rpfFile.ScanStructure((string _) =>
				{
				}, (string _) =>
				{
				});
			}
			catch (Exception ex)
			{
				throw new WorldLookException("error", archive + ": архив не читается (" + ex.Message + ")", ex);
			}
			Dictionary<string, RpfFileEntry> dictionary = new Dictionary<string, RpfFileEntry>(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, List<string>> dictionary2 = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
			foreach (RpfFile f in All(rpfFile))
			{
				foreach (RpfFileEntry item in from x in (f.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>()
					where x.File == f
					select x)
				{
					string text2 = Norm(item.Path);
					dictionary[text2] = item;
					int num = text2.LastIndexOf('/');
					string key = ((num > 0) ? text2.Substring(0, num) : "");
					if (!dictionary2.TryGetValue(key, out var value2))
					{
						value2 = (dictionary2[key] = new List<string>());
					}
					value2.Add(text2);
				}
			}
			value = new Opened(text, rpfFile, dictionary, dictionary2);
			_open[fullPath] = value;
			return value;
		}
	}

	private static IEnumerable<RpfFile> All(RpfFile f)
	{
		return new RpfFile[1] { f }.Concat((f.Children ?? new List<RpfFile>()).SelectMany(All));
	}

	private static RpfFileEntry? Entry(string gameRoot, string path)
	{
		if (string.IsNullOrWhiteSpace(gameRoot))
		{
			throw new WorldLookException("no_game", "папка игры не задана");
		}
		(string, string)? tuple = Split(gameRoot, path);
		if (!tuple.HasValue)
		{
			return null;
		}
		if (!Open(gameRoot, tuple.Value.Item1).Files.TryGetValue(Norm(path), out RpfFileEntry value))
		{
			return null;
		}
		return value;
	}

	public static bool Has(string gameRoot, string path)
	{
		try
		{
			return Entry(gameRoot, path) != null;
		}
		catch (WorldLookException)
		{
			return false;
		}
	}

	public static IReadOnlyList<string> List(string gameRoot, string folder)
	{
		(string, string)? tuple = Split(gameRoot, folder + "/x");
		if (!tuple.HasValue)
		{
			return Array.Empty<string>();
		}
		if (!Open(gameRoot, tuple.Value.Item1).Folders.TryGetValue(Norm(folder), out List<string> value))
		{
			return Array.Empty<string>();
		}
		return value.OrderBy((string x) => x, StringComparer.Ordinal).ToList();
	}

	public static byte[] Raw(string gameRoot, string path)
	{
		RpfFileEntry rpfFileEntry = Entry(gameRoot, path) ?? throw new WorldLookException("no_file", "файла " + path + " в игре нет");
		byte[] array;
		lock (_gate)
		{
			array = rpfFileEntry.File.ExtractFile(rpfFileEntry);
		}
		if (array == null)
		{
			throw new WorldLookException("error", path + ": не извлёкся");
		}
		if (!(rpfFileEntry is RpfResourceFileEntry entry))
		{
			return array;
		}
		return ResourceBuilder.AddResourceHeader(entry, ResourceBuilder.Compress(array));
	}

	public static WorldResource Resource(string gameRoot, string path)
	{
		RpfFileEntry rpfFileEntry = Entry(gameRoot, path) ?? throw new WorldLookException("no_file", "файла " + path + " в игре нет");
		if (!(rpfFileEntry is RpfResourceFileEntry entry))
		{
			throw new WorldLookException("unsupported", path + ": не ресурс");
		}
		byte[] array;
		lock (_gate)
		{
			array = rpfFileEntry.File.ExtractFile(rpfFileEntry);
		}
		if (array == null)
		{
			throw new WorldLookException("error", path + ": не извлёкся");
		}
		return new WorldResource(Norm(path), array, entry);
	}

	public static void Forget()
	{
		_open.Clear();
	}
}
