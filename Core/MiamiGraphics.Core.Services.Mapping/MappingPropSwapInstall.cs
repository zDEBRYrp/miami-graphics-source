using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Injector;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingPropSwapInstall
{
	public sealed record Swap(string Ymap, uint Arch, uint Copy, Vector3 At, string Label);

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

		public void Save(Plan p)
		{
			if (p.State.IsEmpty)
			{
				Clear();
				return;
			}
			Directory.CreateDirectory(_dir);
			foreach (var (text2, bytes) in p.Originals)
			{
				string path = Path.Combine(_dir, text2 + ".ymap");
				if (!File.Exists(path))
				{
					File.WriteAllBytes(path, bytes);
				}
			}
			string text3 = StatePath + ".tmp";
			File.WriteAllText(text3, JsonSerializer.Serialize(p.State));
			File.Move(text3, StatePath, overwrite: true);
			HashSet<string> hashSet = new HashSet<string>(p.State.Files.Select((PatchedFile f) => f.Original), StringComparer.OrdinalIgnoreCase);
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

	public sealed class Plan
	{
		public State State { get; } = new State();

		public Dictionary<string, byte[]> Originals { get; } = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

		public List<(string Path, byte[] Bytes)> Writes { get; } = new List<(string, byte[])>();

		public List<string> Deletes { get; } = new List<string>();

		public List<string> Notes { get; } = new List<string>();

		public int Swapped { get; set; }

		public int Missing { get; set; }

		public int Restored { get; set; }

		public bool HasChanges
		{
			get
			{
				if (Writes.Count <= 0)
				{
					return Deletes.Count > 0;
				}
				return true;
			}
		}
	}

	private sealed class Box
	{
		public string Path = "";

		public IArchiveBinaryFile Bin;

		public readonly List<Inner> Files = new List<Inner>();
	}

	private sealed class Inner
	{
		public Box Box;

		public string Name = "";

		public string Rel = "";

		public byte[] Current = Array.Empty<byte>();

		public byte[] Baseline = Array.Empty<byte>();

		public bool WasOurs;

		public byte[]? Final;

		public string Key => Box.Path + "/" + Rel;
	}

	public const float Tolerance = 0.5f;

	private static readonly Regex PrefixRx = new Regex("^([a-z]{2,4})_(.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static List<Swap> Swaps(IEnumerable<MappingPropCopies.Spec> specs)
	{
		List<Swap> list = new List<Swap>();
		foreach (MappingPropCopies.Spec spec in specs)
		{
			foreach (MappingPropCopies.Item item in spec.Items)
			{
				uint arch = JenkHash.GenHash(item.Arch.ToLowerInvariant());
				uint copy = JenkHash.GenHash(item.Copy.ToLowerInvariant());
				foreach (MappingPropCopies.At at in item.At.Where((MappingPropCopies.At a) =>
				{
					float[] p2 = a.P;
					return p2 != null && p2.Length == 3 && !string.IsNullOrWhiteSpace(a.Ymap);
				}))
				{
					Vector3 p = new Vector3(at.P[0], at.P[1], at.P[2]);
					list.RemoveAll((Swap x) => x.Arch == arch && Core(x.Ymap) == Core(at.Ymap) && Vector3.Distance(x.At, p) < 0.01f);
					list.Add(new Swap(at.Ymap.ToLowerInvariant(), arch, copy, p, spec.Loc + ":" + item.Arch));
				}
			}
		}
		return list;
	}

	public static Plan Prepare(IArchiveDirectory root, GameMaps? game, IReadOnlyList<Swap> swaps, State? previous, Func<string, byte[]?> original, Action<string>? log = null, Func<byte[], string, byte[]>? seal = null)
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
		Plan plan = new Plan();
		if (swaps.Count == 0 && previous == null)
		{
			return plan;
		}
		HashSet<string> cores = swaps.Select((Swap s) => Core(s.Ymap)).ToHashSet(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, PatchedFile> dictionary = (previous?.Files ?? new List<PatchedFile>()).ToDictionary((PatchedFile f) => f.Path, StringComparer.OrdinalIgnoreCase);
		HashSet<string> prevNames = dictionary.Keys.Concat((previous?.Archives ?? new List<CreatedArchive>()).Select((CreatedArchive a) => a.Probe)).Select((string k) =>
		{
			int num = k.LastIndexOf('/') + 1;
			return k.Substring(num, k.Length - num);
		}).ToHashSet(StringComparer.OrdinalIgnoreCase);
		byte[] contentXml = ReadPlain(root, "content.xml");
		HashSet<string> hashSet = OverlayModDetector.RegisteredRpfPaths(contentXml, null);
		hashSet.UnionWith(MappingReduxPlaceArchive.DisabledPaths(contentXml));
		List<Box> list = new List<Box>();
		foreach (var (text, bin) in PlainRpfs(root, ""))
		{
			if (!text.StartsWith("miami_", StringComparison.OrdinalIgnoreCase) && (text.StartsWith("x64/", StringComparison.OrdinalIgnoreCase) || OverlayModDetector.GameLoads(text, hashSet)))
			{
				Box box = ReadBox(text, bin, Wanted, log);
				if (box != null)
				{
					list.Add(box);
				}
			}
		}
		List<Box> list2 = new List<Box>();
		foreach (CreatedArchive ca in previous?.Archives ?? new List<CreatedArchive>())
		{
			Box box2 = list.FirstOrDefault((Box b) => b.Path.Equals(ca.Path, StringComparison.OrdinalIgnoreCase));
			Inner inner = box2?.Files.FirstOrDefault((Inner c) => c.Rel.Equals(ca.Probe, StringComparison.OrdinalIgnoreCase));
			if (box2 != null && inner != null && !(MappingLodLights.ContentHash(inner.Current) != ca.ProbeHash))
			{
				list.Remove(box2);
				list2.Add(box2);
			}
		}
		foreach (Inner item2 in list.SelectMany((Box b) => b.Files))
		{
			item2.Baseline = item2.Current;
			if (dictionary.TryGetValue(item2.Key, out var value) && !(MappingLodLights.ContentHash(item2.Current) != value.Ours))
			{
				byte[] array = original(value.Original);
				if (array == null)
				{
					plan.Notes.Add("нет оригинала " + item2.Key);
					continue;
				}
				item2.Baseline = array;
				item2.WasOurs = true;
			}
		}
		HashSet<Swap> hit = new HashSet<Swap>();
		foreach (Inner item3 in list.SelectMany((Box b) => b.Files))
		{
			List<Swap> list3 = Mine(item3.Name);
			int count = 0;
			byte[] array2 = ((list3.Count == 0) ? null : PatchEntities(item3.Baseline, list3, hit, out count));
			if (array2 != null)
			{
				item3.Final = array2;
				string text2 = MappingLodLights.ContentHash(item3.Baseline);
				plan.Originals[text2] = item3.Baseline;
				plan.State.Files.Add(new PatchedFile
				{
					Path = item3.Key,
					Original = text2,
					Ours = MappingLodLights.ContentHash(array2)
				});
				plan.Swapped += count;
			}
			else if (item3.WasOurs)
			{
				item3.Final = item3.Baseline;
				plan.Restored++;
			}
		}
		List<(string, Dictionary<string, byte[]>, HashSet<string>, CreatedArchive)> list4 = new List<(string, Dictionary<string, byte[]>, HashSet<string>, CreatedArchive)>();
		if (game != null && swaps.Count > 0)
		{
			HashSet<string> have = list.Select((Box b) => b.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
			foreach (IGrouping<string, GameMaps.Copy> item4 in (from c in game.Copies((string n) => cores.Contains(Core(n)))
				where c.PatchPath != null && !have.Contains(c.PatchPath)
				select c).GroupBy((GameMaps.Copy c) => c.PatchPath, StringComparer.OrdinalIgnoreCase))
			{
				try
				{
					Dictionary<string, byte[]> dictionary2 = game.Entries(item4.First());
					if (dictionary2 == null)
					{
						plan.Notes.Add(item4.Key + ": архив игры не прочитан");
						continue;
					}
					CreatedArchive createdArchive = null;
					HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
					foreach (GameMaps.Copy copy in item4)
					{
						string text3 = dictionary2.Keys.FirstOrDefault((string k) => Path.GetFileName(k).Equals(copy.Name, StringComparison.OrdinalIgnoreCase));
						if (text3 == null)
						{
							continue;
						}
						byte[] array3 = PatchEntities(dictionary2[text3], Mine(copy.Name), hit, out var count2);
						if (array3 != null)
						{
							dictionary2[text3] = array3;
							hashSet2.Add(text3);
							plan.Swapped += count2;
							if (createdArchive == null)
							{
								createdArchive = new CreatedArchive
								{
									Path = item4.Key,
									Probe = text3,
									ProbeHash = MappingLodLights.ContentHash(array3)
								};
							}
						}
					}
					if (createdArchive != null)
					{
						list4.Add((item4.Key, dictionary2, hashSet2, createdArchive));
					}
				}
				catch (Exception ex)
				{
					plan.Notes.Add(item4.Key + ": копия архива игры не собрана - " + ex.Message);
				}
			}
		}
		plan.Missing = Enumerable.Count(swaps, (Swap s) => !hit.Contains(s));
		foreach (IGrouping<string, Swap> item5 in (from s in swaps
			where !hit.Contains(s)
			group s by s.Label).Take(20))
		{
			plan.Notes.Add($"{item5.Key}: не найдено в ymap игры {item5.Count()} шт. ({string.Join(", ", item5.Select((Swap x) => x.Ymap).Distinct().Take(3))})");
		}
		foreach (Box item6 in list)
		{
			List<Inner> list5 = item6.Files.Where((Inner c) => c.Final != null && !SameContent(c.Final, c.Current)).ToList();
			if (list5.Count != 0)
			{
				plan.Writes.Add((item6.Path, seal(Rewrite(item6.Bin, list5), item6.Bin.Name)));
				log($"[propswaps] {item6.Path}: ymap {list5.Count}");
			}
		}
		foreach (var item7 in list4)
		{
			string path = item7.Item1;
			Dictionary<string, byte[]> entries = item7.Item2;
			HashSet<string> patched = item7.Item3;
			CreatedArchive item = item7.Item4;
			plan.State.Archives.Add(item);
			Box old = list2.FirstOrDefault((Box o) => o.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
			if (old == null || !patched.All((string rel) =>
			{
				Inner inner2 = old.Files.FirstOrDefault((Inner f) => f.Rel.Equals(rel, StringComparison.OrdinalIgnoreCase));
				return inner2 != null && SameContent(inner2.Current, entries[rel]);
			}) || !old.Files.All((Inner f) => patched.Contains(f.Rel) || SameContent(f.Current, entries.TryGetValue(f.Rel, out byte[] value2) ? value2 : Array.Empty<byte>())))
			{
				plan.Writes.Add((path, seal(Pack(entries), Path.GetFileName(path))));
				log($"[propswaps] {path}: копия архива игры, ymap {patched.Count}");
			}
		}
		foreach (Box old2 in list2)
		{
			if (!list4.Any(((string path, Dictionary<string, byte[]> entries, HashSet<string> patched, CreatedArchive ca) c) => c.path.Equals(old2.Path, StringComparison.OrdinalIgnoreCase)))
			{
				plan.Deletes.Add(old2.Path);
				plan.Restored++;
			}
		}
		return plan;
		List<Swap> Mine(string ymap)
		{
			return swaps.Where((Swap s) => Core(s.Ymap).Equals(Core(ymap), StringComparison.OrdinalIgnoreCase)).ToList();
		}
		bool Wanted(string name)
		{
			if (name.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase))
			{
				if (!cores.Contains(Core(name)))
				{
					return prevNames.Contains(name);
				}
				return true;
			}
			return false;
		}
	}

	public static void Commit(IArchiveDirectory root, Plan plan)
	{
		foreach (var (path, bytes) in plan.Writes)
		{
			WritePlain(root, path, bytes);
		}
		foreach (string delete in plan.Deletes)
		{
			DeletePlain(root, delete);
		}
	}

	public static byte[]? PatchEntities(byte[] rsc, IReadOnlyList<Swap> swaps, HashSet<Swap>? hit, out int count)
	{
		count = 0;
		if (swaps.Count == 0 || rsc.Length <= 16 || BitConverter.ToUInt32(rsc, 0) != 927159122)
		{
			return null;
		}
		byte[] array;
		YmapFile ymapFile;
		try
		{
			byte[] data = (byte[])rsc.Clone();
			RpfResourceFileEntry entry = RpfFile.CreateResourceFileEntry(ref data, 2u);
			array = ResourceBuilder.Decompress(rsc.AsSpan(16).ToArray());
			ymapFile = new YmapFile();
			ymapFile.Load((byte[])array.Clone(), entry);
		}
		catch
		{
			return null;
		}
		Meta meta = ymapFile.Meta;
		MetaPOINTER[] array2 = ((meta == null) ? null : MetaTypes.GetPointerArray(meta, ymapFile._CMapData.entities));
		if (meta == null || array2 == null)
		{
			return null;
		}
		List<MetaDataBlock> data2 = meta.DataBlocks.Data;
		List<(int, uint, Vector3)> list = new List<(int, uint, Vector3)>();
		MetaPOINTER[] array3 = array2;
		for (int i = 0; i < array3.Length; i++)
		{
			MetaPOINTER metaPOINTER = array3[i];
			int blockIndex = metaPOINTER.BlockIndex;
			if (blockIndex < 0 || blockIndex >= data2.Count)
			{
				continue;
			}
			MetaDataBlock metaDataBlock = data2[blockIndex];
			if (metaDataBlock != null && metaDataBlock.StructureNameHash == MetaName.CEntityDef)
			{
				int num = (int)(metaDataBlock.DataPointer & 0xFFFFFFF) + metaPOINTER.Offset;
				if (num >= 0 && num + 128 <= array.Length)
				{
					list.Add((num, BitConverter.ToUInt32(array, num + 8), new Vector3(BitConverter.ToSingle(array, num + 32), BitConverter.ToSingle(array, num + 36), BitConverter.ToSingle(array, num + 40))));
				}
			}
		}
		HashSet<int> hashSet = new HashSet<int>();
		foreach (Swap swap in swaps)
		{
			int num2 = -1;
			float num3 = 0.5f;
			foreach (var (num4, num5, value) in list)
			{
				if (num5 == swap.Arch && !hashSet.Contains(num4))
				{
					float num6 = Vector3.Distance(value, swap.At);
					if (num6 < num3)
					{
						num3 = num6;
						num2 = num4;
					}
				}
			}
			if (num2 >= 0)
			{
				hashSet.Add(num2);
				BitConverter.TryWriteBytes(array.AsSpan(num2 + 8, 4), swap.Copy);
				hit?.Add(swap);
				count++;
			}
		}
		if (count == 0)
		{
			return null;
		}
		byte[] array4 = ResourceBuilder.Compress(array);
		byte[] array5 = new byte[16 + array4.Length];
		Buffer.BlockCopy(rsc, 0, array5, 0, 16);
		Buffer.BlockCopy(array4, 0, array5, 16, array4.Length);
		return array5;
	}

	public static string Core(string ymap)
	{
		string text = ymap.ToLowerInvariant();
		if (!text.EndsWith(".ymap", StringComparison.Ordinal))
		{
			text += ".ymap";
		}
		Match match = PrefixRx.Match(text);
		if (!match.Success)
		{
			return text;
		}
		return match.Groups[2].Value;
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

	private static Box? ReadBox(string path, IArchiveBinaryFile bin, Func<string, bool> wanted, Action<string> log)
	{
		try
		{
			using Stream stream = bin.GetStream();
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, bin.Name, leaveOpen: true);
			Box box = new Box
			{
				Path = path,
				Bin = bin
			};
			Walk(rageArchiveWrapper.Root, "");
			return (box.Files.Count > 0) ? box : null;
			void Walk(IArchiveDirectory d, string prefix)
			{
				IArchiveFile[] files = d.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					if (wanted(archiveFile.Name))
					{
						using MemoryStream memoryStream = new MemoryStream();
						archiveFile.Export(memoryStream);
						box.Files.Add(new Inner
						{
							Box = box,
							Name = archiveFile.Name.ToLowerInvariant(),
							Rel = prefix + archiveFile.Name,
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
			if (path.Contains("metadata", StringComparison.OrdinalIgnoreCase))
			{
				log("[propswaps] " + path + " не открылся: " + ex.Message);
			}
			return null;
		}
	}

	private static byte[] Rewrite(IArchiveBinaryFile bin, List<Inner> changed)
	{
		using MemoryStream memoryStream = new MemoryStream();
		bin.Export(memoryStream);
		memoryStream.Position = 0L;
		using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(memoryStream, bin.Name, leaveOpen: true))
		{
			foreach (Inner item in changed)
			{
				string[] parts = item.Rel.Split('/');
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
					MappingLodLightsInstall.ImportRaw((IArchiveBinaryFile)archiveFile, item.Final);
				}
			}
			rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
			rageArchiveWrapper.Flush();
		}
		return memoryStream.ToArray();
	}

	private static byte[] Pack(Dictionary<string, byte[]> entries)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_propswaps_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			foreach (var (text3, bytes) in entries)
			{
				string path = Path.Combine(text, text3.Replace('/', Path.DirectorySeparatorChar));
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				File.WriteAllBytes(path, bytes);
			}
			return BigMapAnalyzer.RepackFolderToOpenRpf(text);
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

	private static byte[] SealNg(byte[] open, string name)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_propswaps_ng_" + Guid.NewGuid().ToString("N"));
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

	private static bool SameContent(byte[] a, byte[] b)
	{
		if (!a.AsSpan().SequenceEqual(b))
		{
			return MappingLodLights.ContentHash(a) == MappingLodLights.ContentHash(b);
		}
		return true;
	}

	internal static byte[]? ReadPlain(IArchiveDirectory root, string path)
	{
		try
		{
			IArchiveFile archiveFile = MappingLodLightsInstall.FindPlain(root, path);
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
		MappingLodLightsInstall.ImportRaw(archiveBinaryFile, bytes);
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
}
