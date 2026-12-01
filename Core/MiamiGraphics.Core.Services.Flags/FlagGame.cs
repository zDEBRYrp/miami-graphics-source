using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Mapping;

namespace MiamiGraphics.Core.Services.Flags;

public sealed class FlagGame
{
	private sealed class Index
	{
		public int V { get; set; }

		public string Stamp { get; set; } = "";

		public List<IndexFile> Files { get; set; } = new List<IndexFile>();

		public List<IndexSheet> Sheets { get; set; } = new List<IndexSheet>();
	}

	private sealed class IndexFile
	{
		public string Name { get; set; } = "";

		public string Sha { get; set; } = "";

		public List<string> Sheets { get; set; } = new List<string>();
	}

	private sealed class IndexSheet
	{
		public string Id { get; set; } = "";

		public string Set { get; set; } = "";

		public string Sheet { get; set; } = "";

		public int W { get; set; }

		public int H { get; set; }

		public int Levels { get; set; }

		public string Dxt { get; set; } = "";
	}

	private const int FormatVersion = 1;

	private const string RooftopInner = "levels/gta5/props/building/v_rooftop.rpf";

	private const string YachtInner = "x64/levels/gta5/props/mp_apa_yacht_flags.rpf";

	private const string YachtYtd = "apa_prop_flags_yacht.ytd";

	private const string StuntInner = "x64/levels/gta5/props/mp_stunt_inflatables.rpf";

	private const string StuntYtd = "stt_flag_pole.ytd";

	private readonly string _dir;

	private readonly Dictionary<string, string> _fileSha;

	private readonly Dictionary<string, List<string>> _filesOfSheet;

	private readonly Dictionary<string, FlagSheetInfo> _byId;

	private readonly Dictionary<string, byte[]> _rsc = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

	private readonly object _lock = new object();

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		WriteIndented = true
	};

	public string Stamp { get; }

	public bool BaseModified => ModifiedFiles.Count > 0;

	public IReadOnlyList<string> ModifiedFiles { get; }

	public IReadOnlyList<FlagSheetInfo> Kinds { get; }

	public IReadOnlyList<FlagSheetInfo> Library { get; }

	public IReadOnlyList<string> Files { get; }

	public bool FromCache { get; }

	public TimeSpan OpenTime { get; private set; }

	private FlagGame(string dir, string stamp, Index ix, Dictionary<string, byte[]> dxt, bool fromCache)
	{
		FlagGame flagGame = this;
		_dir = dir;
		Stamp = stamp;
		FromCache = fromCache;
		_fileSha = ix.Files.ToDictionary((IndexFile f) => f.Name, (IndexFile f) => f.Sha, StringComparer.OrdinalIgnoreCase);
		Files = ix.Files.Select((IndexFile f) => f.Name).OrderBy((string n) => n, StringComparer.OrdinalIgnoreCase).ToList();
		_filesOfSheet = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
		foreach (IndexFile file in ix.Files)
		{
			foreach (string sheet in file.Sheets)
			{
				if (!_filesOfSheet.TryGetValue(sheet, out List<string> value))
				{
					value = (_filesOfSheet[sheet] = new List<string>());
				}
				value.Add(file.Name);
			}
		}
		foreach (List<string> value3 in _filesOfSheet.Values)
		{
			value3.Sort(StringComparer.OrdinalIgnoreCase);
		}
		List<FlagSheetInfo> source = ix.Sheets.Select((IndexSheet s) => new FlagSheetInfo(s.Id, s.Set, s.Sheet, s.W, s.H, s.Levels, dxt[s.Id])).ToList();
		_byId = source.ToDictionary((FlagSheetInfo s) => s.Id, StringComparer.OrdinalIgnoreCase);
		Kinds = (from k in FlagCatalog.Kinds
			select flagGame._byId.GetValueOrDefault("kind:" + k.Id) into s
			where s != null
			select (s)).ToList();
		Library = source.Where((FlagSheetInfo s) => s.Set != "kind").ToList();
		IReadOnlyDictionary<string, string> vs = FlagCatalog.VanillaSha;
		ModifiedFiles = (from f in ix.Files
			where vs.TryGetValue(f.Name, out string value2) && !value2.Equals(f.Sha, StringComparison.OrdinalIgnoreCase)
			select f.Name).OrderBy((string n) => n, StringComparer.OrdinalIgnoreCase).ToList();
	}

	public FlagSheetInfo? Sheet(string id)
	{
		if (string.IsNullOrEmpty(id))
		{
			return null;
		}
		if (_byId.TryGetValue(id, out FlagSheetInfo value))
		{
			return value;
		}
		FlagCatalog.Kind kind = FlagCatalog.BySheet(id);
		if (!(kind != null) || !_byId.TryGetValue("kind:" + kind.Id, out value))
		{
			return null;
		}
		return value;
	}

	public IReadOnlyList<string> FilesOf(string sheet)
	{
		if (!_filesOfSheet.TryGetValue(sheet ?? "", out List<string> value))
		{
			return Array.Empty<string>();
		}
		return value;
	}

	public string? ShaOf(string file)
	{
		return _fileSha.GetValueOrDefault(file);
	}

	public byte[] FileRsc(string file)
	{
		lock (_lock)
		{
			if (_rsc.TryGetValue(file, out byte[] value))
			{
				return value;
			}
			if (!_fileSha.ContainsKey(file))
			{
				throw new FlagException("bad_input", "файла " + file + " среди флагов игры нет");
			}
			string path = Path.Combine(_dir, "files", file.ToLowerInvariant() + ".rsc");
			if (!File.Exists(path))
			{
				throw new FlagException("error", "кеш флагов без " + file + ", открой игру заново");
			}
			value = File.ReadAllBytes(path);
			_rsc[file] = value;
			return value;
		}
	}

	public static FlagGame Open(string gtaRoot, string cacheDir, Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		if (string.IsNullOrWhiteSpace(gtaRoot) || !Directory.Exists(gtaRoot))
		{
			throw new FlagException("no_game", "папка игры не найдена");
		}
		string text = Path.Combine(gtaRoot, "x64c.rpf");
		if (File.Exists(Path.Combine(gtaRoot, "GTA5_Enhanced.exe")))
		{
			throw new FlagException("unsupported", "GTA V Enhanced пока не поддерживается");
		}
		if (!File.Exists(text))
		{
			throw new FlagException("no_game", "в папке игры нет x64c.rpf");
		}
		string text2 = DlcRpf(gtaRoot, "mpapartment");
		string text3 = DlcRpf(gtaRoot, "mpstunt");
		string text4 = MakeStamp(text, text2, text3);
		string text5 = Path.Combine(cacheDir, "base");
		string text6 = Path.Combine(text5, text4);
		FlagGame flagGame = TryLoad(text6, text4, log);
		if (flagGame != null)
		{
			flagGame.OpenTime = stopwatch.Elapsed;
			log($"[flags] игра из кеша {text4}: видов {flagGame.Kinds.Count}, библиотека {flagGame.Library.Count}, {stopwatch.ElapsedMilliseconds} мс");
			return flagGame;
		}
		try
		{
			VanillaGameIndex.EnsureKeys();
		}
		catch (Exception ex)
		{
			throw new FlagException("no_keys", "ключи архивов игры не загрузились: " + ex.Message, ex);
		}
		Directory.CreateDirectory(text5);
		string text7 = Path.Combine(text5, text4 + ".tmp-" + Guid.NewGuid().ToString("N"));
		try
		{
			ReadGame(gtaRoot, text, text2, text3, text4, text7, log);
			try
			{
				if (Directory.Exists(text6))
				{
					Directory.Delete(text6, recursive: true);
				}
				Directory.Move(text7, text6);
			}
			catch (IOException)
			{
				if (!Directory.Exists(text6))
				{
					throw;
				}
			}
		}
		finally
		{
			try
			{
				if (Directory.Exists(text7))
				{
					Directory.Delete(text7, recursive: true);
				}
			}
			catch
			{
			}
		}
		foreach (string item in Directory.EnumerateDirectories(text5))
		{
			if (!Path.GetFileName(item).Equals(text4, StringComparison.OrdinalIgnoreCase) && !item.Contains(".tmp-", StringComparison.Ordinal))
			{
				try
				{
					Directory.Delete(item, recursive: true);
				}
				catch
				{
				}
			}
		}
		FlagGame flagGame2 = TryLoad(text6, text4, log, fromCache: false) ?? throw new FlagException("error", "кеш флагов не записался");
		flagGame2.OpenTime = stopwatch.Elapsed;
		log($"[flags] игра прочитана {text4}: видов {flagGame2.Kinds.Count}, библиотека {flagGame2.Library.Count}, файлов {flagGame2.Files.Count}, {stopwatch.ElapsedMilliseconds} мс");
		return flagGame2;
	}

	internal static string? DlcRpf(string gtaRoot, string dlc)
	{
		return new string[2]
		{
			Path.Combine(gtaRoot, "update", "x64", "dlcpacks", dlc, "dlc.rpf"),
			Path.Combine(gtaRoot, "x64", "dlcpacks", dlc, "dlc.rpf")
		}.FirstOrDefault(File.Exists);
	}

	private static string MakeStamp(params string?[] files)
	{
		StringBuilder stringBuilder = new StringBuilder("flags-v").Append(1);
		foreach (string text in files)
		{
			if (text == null)
			{
				stringBuilder.Append("|-");
				continue;
			}
			FileInfo fileInfo = new FileInfo(text);
			stringBuilder.Append('|').Append(fileInfo.FullName.ToLowerInvariant()).Append(':')
				.Append(fileInfo.Length)
				.Append(':')
				.Append(fileInfo.LastWriteTimeUtc.Ticks);
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString()))).Substring(0, 16).ToLowerInvariant();
	}

	private static FlagGame? TryLoad(string dir, string stamp, Action<string> log, bool fromCache = true)
	{
		string path = Path.Combine(dir, "index.json");
		if (!File.Exists(path))
		{
			return null;
		}
		try
		{
			Index index = JsonSerializer.Deserialize<Index>(File.ReadAllText(path), Json);
			if (index == null || index.V != 1 || index.Stamp != stamp)
			{
				return null;
			}
			Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
			foreach (IndexSheet sheet in index.Sheets)
			{
				byte[] array = File.ReadAllBytes(Path.Combine(dir, "sheets", sheet.Dxt));
				if (array.Length != FlagCodec.DataLength(sheet.W, sheet.H, sheet.Levels))
				{
					return null;
				}
				dictionary[sheet.Id] = array;
			}
			foreach (IndexFile file in index.Files)
			{
				if (!File.Exists(Path.Combine(dir, "files", file.Name.ToLowerInvariant() + ".rsc")))
				{
					return null;
				}
			}
			return new FlagGame(dir, stamp, index, dictionary, fromCache);
		}
		catch (Exception ex)
		{
			log($"[flags] кеш {stamp} не прочитан ({ex.Message}), читаем игру");
			return null;
		}
	}

	private static void ReadGame(string gtaRoot, string x64c, string? yachtRpf, string? stuntRpf, string stamp, string tmp, Action<string> log)
	{
		Directory.CreateDirectory(Path.Combine(tmp, "files"));
		Directory.CreateDirectory(Path.Combine(tmp, "sheets"));
		Index ix = new Index
		{
			V = 1,
			Stamp = stamp
		};
		Dictionary<string, byte[]> dxt = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, byte[]>? dictionary = ReadNested(x64c, "x64c.rpf", "levels/gta5/props/building/v_rooftop.rpf", (string n) => FlagCatalog.FileSignature.IsMatch(n), log) ?? throw new FlagException("unsupported", "в x64c.rpf нет v_rooftop.rpf с флагами");
		if (dictionary.Count == 0)
		{
			throw new FlagException("unsupported", "в v_rooftop.rpf нет флагов");
		}
		Dictionary<string, List<FlagSheetPatcher.Found>> found = new Dictionary<string, List<FlagSheetPatcher.Found>>(StringComparer.OrdinalIgnoreCase);
		foreach (var (text2, array2) in dictionary.OrderBy((KeyValuePair<string, byte[]> r) => r.Key, StringComparer.OrdinalIgnoreCase))
		{
			CheckLegacy(text2, array2);
			List<FlagSheetPatcher.Found> list;
			try
			{
				list = FlagSheetPatcher.Scan(text2, array2);
			}
			catch (Exception ex)
			{
				throw new FlagException("unsupported", text2 + " не читается (" + ex.Message + ")", ex);
			}
			found[text2] = list;
			File.WriteAllBytes(Path.Combine(tmp, "files", text2.ToLowerInvariant() + ".rsc"), array2);
			ix.Files.Add(new IndexFile
			{
				Name = text2.ToLowerInvariant(),
				Sha = ContentHash(array2),
				Sheets = (from s in list
					where FlagCatalog.BySheet(s.Sheet) != null
					select s.Sheet).Distinct().ToList()
			});
		}
		foreach (FlagCatalog.Kind k in FlagCatalog.Kinds)
		{
			FlagSheetPatcher.Found main = (from m in FlagCatalog.ModelsOf(k.Id)
				select m + ".yft").Concat(new string[1] { "prop_flags.ytd" }).SelectMany((string fn) => (!found.TryGetValue(fn, out List<FlagSheetPatcher.Found> value)) ? Enumerable.Empty<FlagSheetPatcher.Found>() : value).FirstOrDefault((FlagSheetPatcher.Found f) => f.Sheet.Equals(k.Sheet, StringComparison.OrdinalIgnoreCase)) ?? found.Values.SelectMany((List<FlagSheetPatcher.Found> l) => l).FirstOrDefault((FlagSheetPatcher.Found f) => f.Sheet.Equals(k.Sheet, StringComparison.OrdinalIgnoreCase));
			if (main == null)
			{
				log($"[flags] вид {k.Id}: листа {k.Sheet} в игре нет");
			}
			else
			{
				AddSheet("kind:" + k.Id, "kind", main);
				AddSheet("roof:" + main.Sheet, "roof", main);
				if ((from f in found.Values.SelectMany((List<FlagSheetPatcher.Found> l) => l)
					where f.Sheet.Equals(k.Sheet, StringComparison.OrdinalIgnoreCase)
					select f).ToList().Any((FlagSheetPatcher.Found c) => !c.Data.AsSpan().SequenceEqual(main.Data)))
				{
					log("[flags] вид " + k.Id + ": копии листа в файлах различаются (игра правлена?)");
				}
			}
		}
		Library(yachtRpf, "yacht", "x64/levels/gta5/props/mp_apa_yacht_flags.rpf", "apa_prop_flags_yacht.ytd");
		Library(stuntRpf, "stunt", "x64/levels/gta5/props/mp_stunt_inflatables.rpf", "stt_flag_pole.ytd");
		File.WriteAllText(Path.Combine(tmp, "index.json"), JsonSerializer.Serialize(ix, Json));
		void AddSheet(string id, string set, FlagSheetPatcher.Found f)
		{
			if (!dxt.ContainsKey(id))
			{
				if (f.Format != TextureFormat.D3DFMT_DXT1 || f.Levels <= 0 || f.Data.Length != FlagCodec.DataLength(f.Width, f.Height, f.Levels))
				{
					log($"[flags] {id}: {f.Format} {f.Width}×{f.Height} L{f.Levels} {f.Data.Length} байт - пропущен");
				}
				else
				{
					string text3 = id.Replace(':', '_') + ".dxt";
					File.WriteAllBytes(Path.Combine(tmp, "sheets", text3), f.Data);
					dxt[id] = f.Data;
					ix.Sheets.Add(new IndexSheet
					{
						Id = id,
						Set = set,
						Sheet = f.Sheet,
						W = f.Width,
						H = f.Height,
						Levels = f.Levels,
						Dxt = text3
					});
				}
			}
		}
		void Library(string? rpf, string set, string inner, string ytd)
		{
			if (rpf == null)
			{
				log("[flags] библиотека " + set + ": пакета нет");
			}
			else
			{
				Dictionary<string, byte[]> dictionary2 = ReadNested(rpf, "dlc.rpf", inner, (string n) => n.Equals(ytd, StringComparison.OrdinalIgnoreCase), log);
				if (dictionary2 != null && dictionary2.TryGetValue(ytd, out var value))
				{
					foreach (FlagSheetPatcher.Found item in FlagSheetPatcher.Scan(ytd, value).OrderBy((FlagSheetPatcher.Found f) => f.Sheet, StringComparer.Ordinal))
					{
						if (item.Sheet.StartsWith("prop_flag_", StringComparison.OrdinalIgnoreCase))
						{
							AddSheet(set + ":" + item.Sheet, set, item);
						}
					}
					return;
				}
				log($"[flags] библиотека {set}: {ytd} не найден");
			}
		}
	}

	private static void CheckLegacy(string name, byte[] rsc)
	{
		int num = BitConverter.ToInt32(rsc, 4);
		if (!(name.EndsWith(".yft", StringComparison.OrdinalIgnoreCase) ? (num == 162) : (num == 13)))
		{
			throw new FlagException("unsupported", $"{name}: версия ресурса {num} не Legacy");
		}
	}

	internal static string ContentHash(byte[] rsc)
	{
		return MappingLodLights.ContentHash(rsc);
	}

	internal static Dictionary<string, byte[]>? ReadNested(string archive, string rel, string inner, Func<string, bool> match, Action<string> log)
	{
		RpfFile rpf = new RpfFile(archive, rel);
		rpf.ScanStructure((string _) =>
		{
		}, (string e) =>
		{
			log("[flags] " + rel + ": " + e);
		});
		RpfFile nested = Flatten(rpf).FirstOrDefault((RpfFile f) => f != rpf && f.Path.Replace('\\', '/').EndsWith("/" + inner, StringComparison.OrdinalIgnoreCase));
		if (nested == null)
		{
			if (rpf.LastException != null)
			{
				throw new FlagException("error", rel + " не читается: " + rpf.LastException.Message, rpf.LastException);
			}
			return null;
		}
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		using FileStream input = new FileStream(nested.GetPhysicalFilePath(), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		using BinaryReader br = new BinaryReader(input);
		foreach (RpfFileEntry item in from x in (nested.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>()
			where x.File == nested
			select x)
		{
			if (match(item.Name) && item is RpfResourceFileEntry entry)
			{
				byte[] array = nested.ExtractFileResource(entry, br);
				if (array == null)
				{
					log("[flags] " + item.Name + ": не извлечён");
				}
				else
				{
					dictionary[item.Name] = ResourceBuilder.AddResourceHeader(entry, ResourceBuilder.Compress(array));
				}
			}
		}
		return dictionary;
	}

	internal static IEnumerable<RpfFile> Flatten(RpfFile f)
	{
		return new RpfFile[1] { f }.Concat((f.Children ?? new List<RpfFile>()).SelectMany(Flatten));
	}
}
