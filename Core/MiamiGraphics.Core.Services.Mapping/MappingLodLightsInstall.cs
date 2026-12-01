using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Injector;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingLodLightsInstall
{
	public sealed class State
	{
		public List<PatchedFile> Files { get; set; } = new List<PatchedFile>();

		public List<CreatedArchive> Archives { get; set; } = new List<CreatedArchive>();

		public bool IsEmpty
		{
			get
			{
				if (Files.Count == 0)
				{
					return Archives.Count == 0;
				}
				return false;
			}
		}
	}

	public sealed class PatchedFile
	{
		public string Path { get; set; } = "";

		public string Original { get; set; } = "";

		public string Ours { get; set; } = "";
	}

	public sealed class CreatedArchive
	{
		public string Path { get; set; } = "";

		public string Probe { get; set; } = "";

		public string ProbeHash { get; set; } = "";
	}

	public sealed class Store
	{
		private readonly string _dir;

		private string StatePath => Path.Combine(_dir, "state.json");

		public Store(string dir)
		{
			_dir = dir;
		}

		public State? Load()
		{
			try
			{
				if (!File.Exists(StatePath))
				{
					return null;
				}
				State state = JsonSerializer.Deserialize<State>(File.ReadAllText(StatePath));
				return (state == null || state.IsEmpty) ? null : state;
			}
			catch
			{
				return null;
			}
		}

		public byte[]? Original(string hash)
		{
			string path = Path.Combine(_dir, hash + ".ymap");
			if (!hash.All(char.IsLetterOrDigit) || !File.Exists(path))
			{
				return null;
			}
			return File.ReadAllBytes(path);
		}

		public void Save(Result r)
		{
			if (r.State.IsEmpty)
			{
				Clear();
				return;
			}
			Directory.CreateDirectory(_dir);
			foreach (var (text2, bytes) in r.Originals)
			{
				string path = Path.Combine(_dir, text2 + ".ymap");
				if (!File.Exists(path))
				{
					File.WriteAllBytes(path, bytes);
				}
			}
			string text3 = StatePath + ".tmp";
			File.WriteAllText(text3, JsonSerializer.Serialize(r.State));
			File.Move(text3, StatePath, overwrite: true);
			HashSet<string> hashSet = new HashSet<string>(r.State.Files.Select((PatchedFile f) => f.Original), StringComparer.OrdinalIgnoreCase);
			foreach (string item in Directory.EnumerateFiles(_dir, "*.ymap"))
			{
				if (!hashSet.Contains(Path.GetFileNameWithoutExtension(item)))
				{
					try
					{
						File.Delete(item);
					}
					catch
					{
					}
				}
			}
		}

		public void Clear()
		{
			try
			{
				if (Directory.Exists(_dir))
				{
					Directory.Delete(_dir, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	public sealed class Result
	{
		public State State { get; } = new State();

		public Dictionary<string, byte[]> Originals { get; } = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

		public int Lights { get; set; }

		public int Files { get; set; }

		public int Restored { get; set; }

		public List<string> Notes { get; } = new List<string>();
	}

	private sealed class Container
	{
		public string Path = "";

		public IArchiveBinaryFile Bin;

		public int Rank;

		public readonly List<Copy> Copies = new List<Copy>();
	}

	private sealed class Copy
	{
		public Container Box;

		public string Inner = "";

		public string Set = "";

		public string Cell = "";

		public bool Parent;

		public byte[] Current = Array.Empty<byte>();

		public byte[] Baseline = Array.Empty<byte>();

		public bool WasOurs;

		public byte[]? Final;

		public string Key => Box.Path + "/" + Inner;
	}

	public static readonly (string Set, string Dlc)[] DlcSets = new (string, string)[4]
	{
		("hei_", "mpheist"),
		("apa_", "mpapartment"),
		("vw_", "mpvinewood"),
		("m25_2_", "mp2025_02")
	};

	public const string BaseSetPath = "x64/levels/gta5/lodlights.rpf";

	public static string DlcSetPath(string dlc)
	{
		return "dlc_patch/" + dlc + "/x64/levels/gta5/lodlights.rpf";
	}

	public static Result Apply(IArchiveDirectory root, string? gtaRoot, IReadOnlyDictionary<(string Model, int Index), MappingLodLights.Look> looks, State? previous, Func<string, byte[]?> original, Action<string>? log = null, Func<byte[], string, byte[]>? seal = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		if (seal == null)
		{
			seal = SealNg;
		}
		Result result = new Result();
		byte[]? contentXml = ReadPlain(root, "content.xml");
		HashSet<string> registered = OverlayModDetector.RegisteredRpfPaths(contentXml, null);
		Dictionary<string, int> dictionary = RegisteredOrder(contentXml);
		List<Container> list = new List<Container>();
		foreach (var (text, bin) in PlainRpfs(root, ""))
		{
			if (!text.StartsWith("miami_", StringComparison.OrdinalIgnoreCase) && OverlayModDetector.GameLoads(text, registered))
			{
				Container container = ReadContainer(text, bin, log);
				if (container != null)
				{
					ref int rank = ref container.Rank;
					int num;
					if (dictionary.TryGetValue(text, out var value))
					{
						num = 1000 + value;
					}
					else
					{
						num = (text.StartsWith("dlc_patch/", StringComparison.OrdinalIgnoreCase) ? 100 : (text.Equals("x64/levels/gta5/lodlights.rpf", StringComparison.OrdinalIgnoreCase) ? 50 : 0));
					}
					rank = num;
					list.Add(container);
				}
			}
		}
		Dictionary<string, PatchedFile> dictionary2 = (previous?.Files ?? new List<PatchedFile>()).ToDictionary((PatchedFile f) => f.Path, StringComparer.OrdinalIgnoreCase);
		List<Container> list2 = new List<Container>();
		foreach (CreatedArchive ca in previous?.Archives ?? new List<CreatedArchive>())
		{
			Container container2 = list.FirstOrDefault((Container b) => b.Path.Equals(ca.Path, StringComparison.OrdinalIgnoreCase));
			Copy copy = container2?.Copies.FirstOrDefault((Copy c) => c.Inner.Equals(ca.Probe, StringComparison.OrdinalIgnoreCase));
			if (container2 != null && copy != null && !(MappingLodLights.ContentHash(copy.Current) != ca.ProbeHash))
			{
				list.Remove(container2);
				list2.Add(container2);
			}
		}
		foreach (Copy item in list.SelectMany((Container b) => b.Copies))
		{
			item.Baseline = item.Current;
			if (dictionary2.TryGetValue(item.Key, out var value2) && !(MappingLodLights.ContentHash(item.Current) != value2.Ours))
			{
				byte[] array = original(value2.Original);
				if (array == null)
				{
					result.Notes.Add("нет оригинала " + item.Key);
					continue;
				}
				item.Baseline = array;
				item.WasOurs = true;
			}
		}
		List<Copy> copies = list.SelectMany((Container b) => b.Copies).ToList();
		Dictionary<string, Dictionary<string, byte[]>?> externals = new Dictionary<string, Dictionary<string, byte[]>>();
		foreach (Copy item2 in copies)
		{
			if (looks.Count > 0)
			{
				byte[] array2 = Pair(item2, !item2.Parent);
				YmapFile ymapFile = MappingLodLights.LoadYmap(item2.Parent ? item2.Baseline : (array2 ?? Array.Empty<byte>()));
				YmapFile ymapFile2 = MappingLodLights.LoadYmap(item2.Parent ? (array2 ?? Array.Empty<byte>()) : item2.Baseline);
				if (ymapFile != null && ymapFile2 != null)
				{
					List<MappingLodLights.Step> list3 = MappingLodLights.Plan(ymapFile, ymapFile2, looks);
					byte[] array3;
					if (list3.Count != 0)
					{
						array3 = (item2.Parent ? MappingLodLights.PatchParent(item2.Baseline, list3) : MappingLodLights.PatchChild(item2.Baseline, list3));
					}
					else
					{
						array3 = null;
					}
					if (array3 != null)
					{
						item2.Final = array3;
						string text2 = MappingLodLights.ContentHash(item2.Baseline);
						result.Originals[text2] = item2.Baseline;
						result.State.Files.Add(new PatchedFile
						{
							Path = item2.Key,
							Original = text2,
							Ours = MappingLodLights.ContentHash(array3)
						});
						if (item2.Parent)
						{
							result.Lights += list3.Count;
						}
						continue;
					}
				}
				else if (array2 == null)
				{
					log("[lodlights] " + item2.Key + ": нет пары клетки - не трогаю");
				}
			}
			if (item2.WasOurs)
			{
				item2.Final = item2.Baseline;
				result.Restored++;
			}
		}
		(string, byte[], CreatedArchive)? tuple2 = null;
		if (looks.Count > 0 && gtaRoot != null)
		{
			(string, string)? tuple3 = ActiveDlcSet(root, gtaRoot);
			if (tuple3.HasValue)
			{
				(string Set, string Dlc) act = tuple3.GetValueOrDefault();
				if (!copies.Any((Copy c) => c.Parent && c.Set == act.Set))
				{
					Dictionary<string, byte[]> dictionary3 = External(act.Set);
					if (dictionary3 != null)
					{
						tuple2 = BuildSetArchive(act, dictionary3, looks, result, log);
					}
				}
			}
		}
		List<(IArchiveBinaryFile, byte[])> list4 = new List<(IArchiveBinaryFile, byte[])>();
		foreach (Container item3 in list.Where((Container b) => b.Copies.Any((Copy c) => c.Final != null && !SameContent(c.Final, c.Current))))
		{
			List<Copy> list5 = item3.Copies.Where((Copy c) => c.Final != null && !SameContent(c.Final, c.Current)).ToList();
			list4.Add((item3.Bin, seal(Rewrite(item3.Bin, list5), item3.Bin.Name)));
			result.Files += list5.Count;
			log($"[lodlights] {item3.Path}: файлов {list5.Count}");
		}
		byte[] array4 = ((!tuple2.HasValue) ? null : seal(tuple2.GetValueOrDefault().Item2, "lodlights.rpf"));
		foreach (var (bin2, bytes) in list4)
		{
			ImportRaw(bin2, bytes);
		}
		foreach (Container item4 in list2)
		{
			if (!tuple2.HasValue || !tuple2.GetValueOrDefault().Item1.Equals(item4.Path, StringComparison.OrdinalIgnoreCase))
			{
				DeletePlain(root, item4.Path);
				log("[lodlights] " + item4.Path + ": убран");
			}
		}
		if (tuple2.HasValue)
		{
			(string, byte[], CreatedArchive) valueOrDefault = tuple2.GetValueOrDefault();
			if (array4 != null)
			{
				WritePlain(root, valueOrDefault.Item1, array4);
				result.State.Archives.Add(valueOrDefault.Item3);
				log($"[lodlights] {valueOrDefault.Item1}: создан ({array4.Length:N0} б)");
			}
		}
		return result;
		Dictionary<string, byte[]>? External(string set)
		{
			if (gtaRoot == null)
			{
				return null;
			}
			if (!externals.TryGetValue(set, out Dictionary<string, byte[]> value3))
			{
				value3 = (externals[set] = ExternalSet(gtaRoot, set, log));
			}
			return value3;
		}
		byte[]? Pair(Copy c, bool wantParent)
		{
			Copy copy2 = c.Box.Copies.FirstOrDefault((Copy x) => x.Parent == wantParent && x.Set == c.Set && x.Cell == c.Cell);
			if (copy2 != null)
			{
				return copy2.Baseline;
			}
			Copy copy3 = (from x in copies
				where x.Parent == wantParent && x.Set == c.Set && x.Cell == c.Cell
				orderby x.Box.Rank descending
				select x).FirstOrDefault();
			if (copy3 != null)
			{
				return copy3.Baseline;
			}
			string key = c.Set + (wantParent ? "distlodlights_" : "lodlights_") + c.Cell + ".ymap";
			Dictionary<string, byte[]> dictionary4 = External(c.Set);
			if (dictionary4 == null || !dictionary4.TryGetValue(key, out var value3))
			{
				return null;
			}
			return value3;
		}
	}

	public static (string Set, string Dlc)? ActiveDlcSet(IArchiveDirectory root, string gtaRoot)
	{
		List<string> list = null;
		byte[] array = ReadPlain(root, "common/data/dlclist.xml");
		if (array != null)
		{
			try
			{
				list = (from e in XDocument.Parse(ZalazyService.DecodeText(array)).Descendants("Item")
					select e.Value.Trim().TrimEnd('/').Split('/', ':')
						.Last()
						.ToLowerInvariant()).ToList();
			}
			catch
			{
				list = null;
			}
		}
		(string, string)? result = null;
		int num = -1;
		for (int num2 = 0; num2 < DlcSets.Length; num2++)
		{
			(string Set, string Dlc) tuple = DlcSets[num2];
			string item = tuple.Set;
			string item2 = tuple.Dlc;
			int num3 = list?.IndexOf(item2) ?? num2;
			if (num3 >= 0 && num3 >= num && (FindPlain(root, DlcSetPath(item2)) != null || DlcRpf(gtaRoot, item2) != null))
			{
				result = (item, item2);
				num = num3;
			}
		}
		return result;
	}

	private static string? DlcRpf(string gtaRoot, string dlc)
	{
		return new string[2]
		{
			Path.Combine(gtaRoot, "update", "x64", "dlcpacks", dlc, "dlc.rpf"),
			Path.Combine(gtaRoot, "x64", "dlcpacks", dlc, "dlc.rpf")
		}.FirstOrDefault(File.Exists);
	}

	public static Dictionary<string, byte[]>? ExternalSet(string gtaRoot, string set, Action<string> log)
	{
		try
		{
			string archive;
			string inner;
			if (set.Length == 0)
			{
				archive = Path.Combine(gtaRoot, "x64e.rpf");
				inner = "levels/gta5/lodlights.rpf";
			}
			else
			{
				string item = DlcSets.FirstOrDefault(((string Set, string Dlc) d) => d.Set == set).Dlc;
				archive = ((item == null) ? null : DlcRpf(gtaRoot, item));
				inner = "x64/levels/gta5/lodlights.rpf";
			}
			if (archive == null || !File.Exists(archive))
			{
				return null;
			}
			VanillaGameIndex.EnsureKeys();
			RpfFile rpf = new RpfFile(archive, Path.GetFileName(archive));
			rpf.ScanStructure((string _) =>
			{
			}, (string e) =>
			{
				log("[lodlights] " + Path.GetFileName(archive) + ": " + e);
			});
			RpfFile nested = Flatten(rpf).FirstOrDefault((RpfFile f) => f != rpf && f.Path.Replace('\\', '/').EndsWith("/" + inner, StringComparison.OrdinalIgnoreCase));
			if (nested == null)
			{
				return null;
			}
			Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
			foreach (RpfFileEntry item2 in from x in (nested.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>()
				where x.File == nested
				select x)
			{
				byte[] array = nested.ExtractFile(item2);
				if (array != null)
				{
					if (item2 is RpfResourceFileEntry entry)
					{
						array = ResourceBuilder.AddResourceHeader(entry, ResourceBuilder.Compress(array));
					}
					dictionary[item2.Name] = array;
				}
			}
			log($"[lodlights] набор «{set}» из {Path.GetFileName(archive)}: файлов {dictionary.Count}");
			return dictionary;
		}
		catch (Exception ex)
		{
			log("[lodlights] набор «" + set + "» вне update.rpf не прочитан: " + ex.Message);
			return null;
		}
	}

	private static IEnumerable<RpfFile> Flatten(RpfFile f)
	{
		return new RpfFile[1] { f }.Concat((f.Children ?? new List<RpfFile>()).SelectMany(Flatten));
	}

	private static (string path, byte[] open, CreatedArchive ca)? BuildSetArchive((string Set, string Dlc) act, Dictionary<string, byte[]> ext, IReadOnlyDictionary<(string Model, int Index), MappingLodLights.Look> looks, Result res, Action<string> log)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(ext, StringComparer.OrdinalIgnoreCase);
		CreatedArchive createdArchive = null;
		string key;
		byte[] value;
		foreach (KeyValuePair<string, byte[]> item in ext)
		{
			item.Deconstruct(out key, out value);
			string text = key;
			byte[] array = value;
			bool flag = MappingLodLights.IsParent(text, out string set, out string cell);
			if (!flag && !MappingLodLights.IsChild(text, out set, out cell))
			{
				continue;
			}
			string key2 = set + (flag ? "lodlights_" : "distlodlights_") + cell + ".ymap";
			if (!ext.TryGetValue(key2, out byte[] value2))
			{
				continue;
			}
			YmapFile ymapFile = MappingLodLights.LoadYmap(flag ? array : value2);
			YmapFile ymapFile2 = MappingLodLights.LoadYmap(flag ? value2 : array);
			if (ymapFile == null || ymapFile2 == null)
			{
				continue;
			}
			List<MappingLodLights.Step> list = MappingLodLights.Plan(ymapFile, ymapFile2, looks);
			if (list.Count == 0)
			{
				continue;
			}
			byte[] array2 = (flag ? MappingLodLights.PatchParent(array, list) : MappingLodLights.PatchChild(array, list));
			if (array2 == null)
			{
				continue;
			}
			dictionary[text] = array2;
			res.Files++;
			if (flag)
			{
				res.Lights += list.Count;
				if (createdArchive == null)
				{
					createdArchive = new CreatedArchive
					{
						Probe = text,
						ProbeHash = MappingLodLights.ContentHash(array2)
					};
				}
			}
		}
		if (createdArchive == null)
		{
			return null;
		}
		string text2 = (createdArchive.Path = DlcSetPath(act.Dlc));
		string text4 = Path.Combine(Path.GetTempPath(), "mg_lodlights_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text4);
		try
		{
			foreach (KeyValuePair<string, byte[]> item2 in dictionary)
			{
				item2.Deconstruct(out key, out value);
				string path = key;
				byte[] bytes = value;
				File.WriteAllBytes(Path.Combine(text4, path), bytes);
			}
			log($"[lodlights] набор «{act.Set}» ({act.Dlc}) целиком в {text2}: файлов {dictionary.Count}");
			return (text2, BigMapAnalyzer.RepackFolderToOpenRpf(text4), createdArchive);
		}
		finally
		{
			try
			{
				Directory.Delete(text4, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static IEnumerable<(string path, IArchiveBinaryFile bin)> PlainRpfs(IArchiveDirectory dir, string prefix)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (archiveFile is IArchiveBinaryFile item && archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				yield return (path: (prefix + archiveFile.Name).ToLowerInvariant(), bin: item);
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			foreach (var item2 in PlainRpfs(archiveDirectory, prefix + archiveDirectory.Name + "/"))
			{
				yield return item2;
			}
		}
	}

	private static Container? ReadContainer(string path, IArchiveBinaryFile bin, Action<string> log)
	{
		try
		{
			using Stream stream = bin.GetStream();
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, bin.Name, leaveOpen: true);
			Container box = new Container
			{
				Path = path,
				Bin = bin
			};
			Walk(rageArchiveWrapper.Root, "");
			return (box.Copies.Count > 0) ? box : null;
			void Walk(IArchiveDirectory d, string prefix)
			{
				IArchiveFile[] files = d.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					bool flag = MappingLodLights.IsParent(archiveFile.Name, out string set, out string cell);
					if (flag || MappingLodLights.IsChild(archiveFile.Name, out set, out cell))
					{
						using MemoryStream memoryStream = new MemoryStream();
						archiveFile.Export(memoryStream);
						box.Copies.Add(new Copy
						{
							Box = box,
							Inner = prefix + archiveFile.Name,
							Set = set,
							Cell = cell,
							Parent = flag,
							Current = memoryStream.ToArray()
						});
					}
				}
				IArchiveDirectory[] directories = d.GetDirectories();
				foreach (IArchiveDirectory archiveDirectory in directories)
				{
					Walk(archiveDirectory, prefix + archiveDirectory.Name + "/");
				}
			}
		}
		catch (Exception ex)
		{
			if (bin.Name.Contains("lodlight", StringComparison.OrdinalIgnoreCase))
			{
				log("[lodlights] " + path + " не открылся: " + ex.Message);
			}
			return null;
		}
	}

	private static byte[] Rewrite(IArchiveBinaryFile bin, List<Copy> changed)
	{
		using MemoryStream memoryStream = new MemoryStream();
		bin.Export(memoryStream);
		memoryStream.Position = 0L;
		using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(memoryStream, bin.Name, leaveOpen: true))
		{
			foreach (Copy item in changed)
			{
				string[] parts = item.Inner.Split('/');
				IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root;
				int i;
				for (i = 0; i < parts.Length - 1; i++)
				{
					archiveDirectory = archiveDirectory.GetDirectories().First((IArchiveDirectory x) => x.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
				}
				IArchiveFile archiveFile = archiveDirectory.GetFiles().First((IArchiveFile x) => x.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
				if (archiveFile is IArchiveResourceFile archiveResourceFile)
				{
					archiveResourceFile.Import(new MemoryStream(item.Final));
				}
				else
				{
					ImportRaw((IArchiveBinaryFile)archiveFile, item.Final);
				}
			}
			rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
			rageArchiveWrapper.Flush();
		}
		return memoryStream.ToArray();
	}

	private static byte[] SealNg(byte[] open, string name)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_lodlights_ng_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Path.Combine(text, name);
			File.WriteAllBytes(text2, open);
			ArchiveFixer.FixOrThrow(text2);
			return File.ReadAllBytes(text2);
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

	internal static void ImportRaw(IArchiveBinaryFile bin, byte[] bytes)
	{
		bin.Import(new MemoryStream(bytes));
		bin.IsCompressed = false;
		bin.IsEncrypted = false;
		bin.UncompressedSize = bytes.LongLength;
	}

	private static bool SameContent(byte[] a, byte[] b)
	{
		if (!a.AsSpan().SequenceEqual(b))
		{
			return MappingLodLights.ContentHash(a) == MappingLodLights.ContentHash(b);
		}
		return true;
	}

	internal static IArchiveFile? FindPlain(IArchiveDirectory root, string path)
	{
		string[] parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			if (archiveDirectory == null)
			{
				break;
			}
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory x) => x.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
		}
		return archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
	}

	private static byte[]? ReadPlain(IArchiveDirectory root, string path)
	{
		try
		{
			IArchiveFile archiveFile = FindPlain(root, path);
			return (archiveFile != null) ? ZalazyService.ReadEntryDecoded(archiveFile) : null;
		}
		catch
		{
			return null;
		}
	}

	private static void WritePlain(IArchiveDirectory root, string path, byte[] bytes)
	{
		string[] parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory x) => x.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 == null)
			{
				archiveDirectory2 = archiveDirectory.CreateDirectory();
				archiveDirectory2.Name = parts[i];
			}
			archiveDirectory = archiveDirectory2;
		}
		IArchiveBinaryFile archiveBinaryFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)) as IArchiveBinaryFile;
		if (archiveBinaryFile == null)
		{
			archiveBinaryFile = archiveDirectory.CreateBinaryFile();
			archiveBinaryFile.Name = parts[^1];
		}
		ImportRaw(archiveBinaryFile, bytes);
	}

	private static void DeletePlain(IArchiveDirectory root, string path)
	{
		string[] parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			if (archiveDirectory == null)
			{
				break;
			}
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory x) => x.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
		}
		IArchiveFile archiveFile = archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null && archiveFile != null)
		{
			archiveDirectory.DeleteFile(archiveFile);
		}
	}

	private static Dictionary<string, int> RegisteredOrder(byte[]? contentXml)
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		if (contentXml == null)
		{
			return dictionary;
		}
		try
		{
			int num = 0;
			foreach (XElement item in XDocument.Parse(ZalazyService.DecodeText(contentXml)).Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>())
			{
				string text = ZalazyService.UpdateRelPath(item.Element("filename")?.Value);
				if (text != null)
				{
					dictionary[text] = num++;
				}
			}
		}
		catch
		{
		}
		return dictionary;
	}
}
