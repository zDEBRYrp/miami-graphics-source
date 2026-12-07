using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Injector;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services;

public static class ReduxOptRestore
{
	public sealed class Plan
	{
		public int Version { get; set; } = 1;

		public List<string> Names { get; set; } = new List<string>();

		public List<string> Top { get; set; } = new List<string>();

		public List<string> NotOptimization { get; set; } = new List<string>();

		public List<string> Notes { get; set; } = new List<string>();
	}

	private sealed record YtypInfo(int Entities, HashSet<uint> Archetypes, HashSet<uint> EntityArchetypes);

	public const string PackFile = "redux_restore.rpf";

	public const int PlanVersion = 1;

	private const double VertexKeep = 0.6;

	private const int StubBytes = 2048;

	private const int StubVanillaMin = 4096;

	private const int YtdStubBytes = 1024;

	private static readonly Regex RegionName = new Regex("^[a-z]{2,3}\\d_\\d", RegexOptions.CultureInvariant);

	public static Plan Scan(string gtaRoot, string updateRpf, IReadOnlyList<string> packs, IReadOnlyList<string> optPacks, IReadOnlyList<string> top, string vanillaCacheDir, string? namesCachePath, Action<string>? log = null)
	{
		Plan plan = new Plan();
		Thread currentThread = Thread.CurrentThread;
		ThreadPriority priority = currentThread.Priority;
		try
		{
			currentThread.Priority = ThreadPriority.BelowNormal;
			Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, byte[]> dictionary2 = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, List<string>> dictionary3 = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpf))
			{
				HashSet<string> hashSet = LivePacks(rageArchiveWrapper.Root);
				foreach (string pack in packs)
				{
					if (hashSet != null && !hashSet.Contains(ReduxOptService.Norm(pack)))
					{
						continue;
					}
					IArchiveFile archiveFile = FindFile(rageArchiveWrapper.Root, pack);
					if (archiveFile == null)
					{
						continue;
					}
					using RageArchiveWrapper7 rageArchiveWrapper2 = InteriorVanillaSource.OpenNested(archiveFile);
					if (rageArchiveWrapper2 == null)
					{
						plan.Notes.Add(pack + ": не открылся");
					}
					else
					{
						Collect(rageArchiveWrapper2.Root, dictionary);
					}
				}
				foreach (string optPack in optPacks)
				{
					IArchiveFile archiveFile2 = FindFile(rageArchiveWrapper.Root, optPack);
					if (archiveFile2 == null)
					{
						continue;
					}
					using RageArchiveWrapper7 rageArchiveWrapper3 = InteriorVanillaSource.OpenNested(archiveFile2);
					if (rageArchiveWrapper3 != null)
					{
						List<string> list = new List<string>();
						ListNames(rageArchiveWrapper3.Root, list);
						dictionary3[optPack] = list;
					}
				}
				foreach (string item in top)
				{
					IArchiveFile archiveFile3 = FindFile(rageArchiveWrapper.Root, item);
					if (archiveFile3 != null)
					{
						byte[] array = InteriorVanillaSource.Read(archiveFile3);
						if (array != null)
						{
							dictionary2[item] = array;
						}
					}
				}
			}
			string key;
			foreach (KeyValuePair<string, List<string>> item2 in dictionary3)
			{
				item2.Deconstruct(out key, out var value);
				string text = key;
				List<string> list2 = value;
				List<string> source = (from n in list2
					select Path.GetFileNameWithoutExtension(n).ToLowerInvariant() into s
					where s.Length > 0 && !s.StartsWith('_')
					select s).Distinct().ToList();
				if (!source.Any(ModPackSanitizer.IsVanillaLikeName))
				{
					List<uint> list3 = source.Select(JenkHash.GenHash).ToList();
					IReadOnlyDictionary<uint, string> readOnlyDictionary;
					if (list3.Count != 0)
					{
						readOnlyDictionary = InteriorNameResolver.Resolve(gtaRoot, list3, namesCachePath);
					}
					else
					{
						IReadOnlyDictionary<uint, string> readOnlyDictionary2 = new Dictionary<uint, string>();
						readOnlyDictionary = readOnlyDictionary2;
					}
					IReadOnlyDictionary<uint, string> readOnlyDictionary3 = readOnlyDictionary;
					if (!list3.Any(readOnlyDictionary3.ContainsKey))
					{
						plan.NotOptimization.Add(text);
						plan.Notes.Add($"{text}: не оптимизация ({list2.Count} своих файлов)");
					}
				}
			}
			List<string> names = dictionary.Keys.Concat(dictionary2.Keys.Select(Leaf)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			log?.Invoke($"кандидатов {dictionary.Count} в паках, {dictionary2.Count} в корне - ищу ваниль");
			Dictionary<string, byte[]> dictionary4 = InteriorVanillaSource.Find(gtaRoot, names, vanillaCacheDir);
			List<(string, HashSet<uint>)> list4 = new List<(string, HashSet<uint>)>();
			byte[] value2;
			foreach (KeyValuePair<string, byte[]> item3 in dictionary.OrderBy((KeyValuePair<string, byte[]> k) => k.Key, StringComparer.OrdinalIgnoreCase))
			{
				item3.Deconstruct(out key, out value2);
				string text2 = key;
				byte[] mine = value2;
				if (!dictionary4.TryGetValue(text2, out var value3))
				{
					continue;
				}
				string text3 = Cut(text2, mine, value3, out HashSet<uint> foreign);
				if (text3 != null)
				{
					if (foreign != null && foreign.Count > 0)
					{
						list4.Add((text2, foreign));
						continue;
					}
					plan.Names.Add(text2);
					plan.Notes.Add(text2 + ": " + text3);
				}
			}
			if (list4.Count > 0)
			{
				List<uint> hashes = list4.SelectMany(((string Name, HashSet<uint> Foreign) u) => u.Foreign).Distinct().ToList();
				IReadOnlyDictionary<uint, string> known = InteriorNameResolver.Resolve(gtaRoot, hashes, namesCachePath);
				foreach (var (text4, hashSet2) in list4)
				{
					if (hashSet2.All(known.ContainsKey))
					{
						plan.Names.Add(text4);
						plan.Notes.Add($"{text4}: архетипы урезаны (+{hashSet2.Count} ванильных из других ytyp)");
					}
					else
					{
						plan.Notes.Add($"{text4}: оставлен - свои архетипы мода ({Enumerable.Count(hashSet2, (uint h) => !known.ContainsKey(h))})");
					}
				}
			}
			foreach (KeyValuePair<string, byte[]> item4 in dictionary2.OrderBy((KeyValuePair<string, byte[]> k) => k.Key, StringComparer.OrdinalIgnoreCase))
			{
				item4.Deconstruct(out key, out value2);
				string text5 = key;
				byte[] mine2 = value2;
				if (dictionary4.TryGetValue(Leaf(text5), out var value4))
				{
					string text6 = Cut(Leaf(text5), mine2, value4, out HashSet<uint> foreign2);
					if (text6 != null && (foreign2 == null || foreign2.Count <= 0))
					{
						plan.Top.Add(text5);
						plan.Notes.Add(text5 + ": " + text6);
					}
				}
			}
			HashSet<string> hashSet3 = new HashSet<string>(plan.Names.Concat(plan.Top.Select(Leaf)), StringComparer.OrdinalIgnoreCase);
			try
			{
				string[] array2 = (Directory.Exists(vanillaCacheDir) ? Directory.GetFiles(vanillaCacheDir) : Array.Empty<string>());
				foreach (string path in array2)
				{
					string fileName = Path.GetFileName(path);
					if (!fileName.Equals("index.json", StringComparison.OrdinalIgnoreCase) && !hashSet3.Contains(fileName))
					{
						File.Delete(path);
					}
				}
			}
			catch
			{
			}
		}
		finally
		{
			currentThread.Priority = priority;
		}
		return plan;
	}

	internal static string? Cut(string name, byte[] mine, byte[] van, out HashSet<uint>? foreign)
	{
		foreign = null;
		string text = Path.GetExtension(name).ToLowerInvariant();
		switch (text)
		{
		case ".ytd":
			if (mine.Length >= 1024 || van.Length < 4096)
			{
				return null;
			}
			return $"заглушка текстур {mine.Length} б";
		case ".ydr":
		case ".yft":
		case ".ydd":
		{
			if (mine.Length < 2048 && van.Length >= 4096)
			{
				return $"пустышка {mine.Length} б";
			}
			long num2 = Vertices(van, text);
			if (num2 <= 0)
			{
				return null;
			}
			long num3 = Vertices(mine, text);
			if (num3 < 0 || (double)num3 >= (double)num2 * 0.6)
			{
				return null;
			}
			return $"вершин {num3} из {num2}";
		}
		case ".ytyp":
		{
			YtypInfo a = ReadYtyp(mine);
			YtypInfo b = ReadYtyp(van);
			if ((object)a == null || (object)b == null)
			{
				return null;
			}
			if (!a.EntityArchetypes.IsSubsetOf(b.EntityArchetypes))
			{
				return null;
			}
			int num = Enumerable.Count(b.Archetypes, (uint h) => !a.Archetypes.Contains(h));
			bool flag = a.Entities < b.Entities;
			if (!flag && num == 0)
			{
				return null;
			}
			HashSet<uint> hashSet = new HashSet<uint>(a.Archetypes.Where((uint h) => !b.Archetypes.Contains(h)));
			if (hashSet.Count > 0)
			{
				foreign = hashSet;
			}
			if (flag)
			{
				return $"объектов {a.Entities} из {b.Entities}";
			}
			return $"убрано архетипов {num} из {b.Archetypes.Count}";
		}
		default:
			return null;
		}
	}

	private static YtypInfo? ReadYtyp(byte[] rsc)
	{
		try
		{
			YtypFile ytypFile = new YtypFile();
			ytypFile.Load(rsc);
			Archetype[] source = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
			List<MloArchetype> source2 = source.OfType<MloArchetype>().ToList();
			return new YtypInfo(source2.Sum((MloArchetype m) => m.entities?.Length ?? 0), (from a in source
				select a._BaseArchetypeDef.name.Hash into h
				where h != 0
				select h).ToHashSet(), source2.SelectMany((MloArchetype m) => m.entities ?? Array.Empty<MCEntityDef>()).Select((Func<MCEntityDef, uint>)((MCEntityDef e) => e._Data.archetypeName)).ToHashSet());
		}
		catch
		{
			return null;
		}
	}

	internal static long Vertices(byte[] rsc, string ext)
	{
		try
		{
			switch (ext)
			{
			case ".ydr":
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(rsc);
				return D(ydrFile.Drawable);
			}
			case ".yft":
			{
				YftFile yftFile = new YftFile();
				yftFile.Load(rsc);
				return D(yftFile.Fragment?.Drawable);
			}
			case ".ydd":
			{
				YddFile yddFile = new YddFile();
				yddFile.Load(rsc);
				return yddFile.Drawables?.Sum((Drawable x) => D(x)) ?? 0;
			}
			}
		}
		catch
		{
			return -1L;
		}
		return -1L;
		static long D(DrawableBase? d)
		{
			return (d?.DrawableModels?.High?.Sum((DrawableModel m) => (m?.Geometries?.Sum((Func<DrawableGeometry, long>)((DrawableGeometry g) => (g?.VertexData?.VertexCount).GetValueOrDefault()))).GetValueOrDefault())).GetValueOrDefault();
		}
	}

	private static void Collect(IArchiveDirectory dir, Dictionary<string, byte[]> into)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (!(archiveFile is IArchiveResourceFile))
			{
				continue;
			}
			string text = archiveFile.Name ?? "";
			string text2 = Path.GetExtension(text).ToLowerInvariant();
			string text3 = Path.GetFileNameWithoutExtension(text).ToLowerInvariant();
			bool flag = text3.StartsWith("prop_") || text3.StartsWith("v_") || text3.StartsWith("p_");
			bool flag2;
			switch (text2)
			{
			case ".ytyp":
				flag2 = !RegionName.IsMatch(text3);
				break;
			case ".ydr":
			case ".yft":
			case ".ydd":
				flag2 = flag;
				break;
			case ".ytd":
				flag2 = flag && archiveFile.Size < 1024;
				break;
			default:
				flag2 = false;
				break;
			}
			if (flag2)
			{
				byte[] array = InteriorVanillaSource.Read(archiveFile);
				if (array != null)
				{
					into[text.ToLowerInvariant()] = array;
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			Collect(directories[i], into);
		}
	}

	private static void ListNames(IArchiveDirectory dir, List<string> into)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			into.Add(archiveFile.Name ?? "");
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			ListNames(directories[i], into);
		}
	}

	private static HashSet<string>? LivePacks(IArchiveDirectory root)
	{
		try
		{
			IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return null;
			}
			return MiamiOptPackService.ReadContentXml(archiveFile).Root?.Element("dataFiles")?.Elements("Item").Select((XElement it) => ReduxOptService.Norm(it.Element("filename")?.Value)).Where((string p) => p.Length > 0)
				.ToHashSet(StringComparer.OrdinalIgnoreCase);
		}
		catch
		{
			return null;
		}
	}

	internal static IArchiveFile? FindFile(IArchiveDirectory root, string path)
	{
		string[] parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length == 0)
		{
			return null;
		}
		IArchiveDirectory archiveDirectory = root;
		string[] subArray = parts[..^1];
		foreach (string part in subArray)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		return archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
	}

	private static string Leaf(string path)
	{
		string text = path.Replace('\\', '/');
		int num = text.LastIndexOf('/');
		string text3;
		if (num >= 0)
		{
			string text2 = text;
			int num2 = num + 1;
			text3 = text2.Substring(num2, text2.Length - num2);
		}
		else
		{
			text3 = text;
		}
		return text3.ToLowerInvariant();
	}

	public static HashSet<string> NamesIn(IEnumerable<KeyValuePair<string, byte[]>> packs)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (var (fileName, buffer) in packs)
		{
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(new MemoryStream(buffer, writable: false), fileName);
				List<string> list = new List<string>();
				ListNames(rageArchiveWrapper.Root, list);
				foreach (string item in list)
				{
					hashSet.Add(item);
				}
			}
			catch
			{
			}
		}
		return hashSet;
	}

	public static HashSet<string> NamesInFolder(string updateRpf, string folder)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpf);
			IArchiveFile[] array = rageArchiveWrapper.Root.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(folder, StringComparison.OrdinalIgnoreCase))?.GetFiles() ?? Array.Empty<IArchiveFile>();
			for (int num = 0; num < array.Length; num++)
			{
				using RageArchiveWrapper7 rageArchiveWrapper2 = InteriorVanillaSource.OpenNested(array[num]);
				if (rageArchiveWrapper2 == null)
				{
					continue;
				}
				List<string> list = new List<string>();
				ListNames(rageArchiveWrapper2.Root, list);
				foreach (string item in list)
				{
					hashSet.Add(item);
				}
			}
		}
		catch
		{
		}
		return hashSet;
	}

	public static Dictionary<string, byte[]> ReadTop(string updateRpf, IEnumerable<string> paths)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpf);
		foreach (string path in paths)
		{
			IArchiveFile archiveFile = FindFile(rageArchiveWrapper.Root, path);
			if (archiveFile != null)
			{
				byte[] array = InteriorVanillaSource.Read(archiveFile);
				if (array != null)
				{
					dictionary[path] = array;
				}
			}
		}
		return dictionary;
	}

	public static Dictionary<string, byte[]> Vanilla(string gtaRoot, IEnumerable<string> names, string vanillaCacheDir)
	{
		return InteriorVanillaSource.Find(gtaRoot, names, vanillaCacheDir);
	}

	public static byte[] BuildPack(IReadOnlyDictionary<string, byte[]> files)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_redux_restore_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, "redux_restore.rpf");
		try
		{
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Create(text2))
			{
				foreach (var (text4, array2) in files.OrderBy((KeyValuePair<string, byte[]> k) => k.Key, StringComparer.OrdinalIgnoreCase))
				{
					if (IsRsc7(array2))
					{
						IArchiveResourceFile archiveResourceFile = rageArchiveWrapper.Root.CreateResourceFile();
						archiveResourceFile.Name = text4.ToLowerInvariant();
						archiveResourceFile.Import(new MemoryStream(array2, writable: false));
					}
					else
					{
						IArchiveBinaryFile archiveBinaryFile = rageArchiveWrapper.Root.CreateBinaryFile();
						archiveBinaryFile.Name = text4.ToLowerInvariant();
						archiveBinaryFile.Import(new MemoryStream(array2, writable: false));
					}
				}
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
			}
			ArchiveFixer.FixOrThrow(text2, "redux_restore.rpf");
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

	internal static bool IsRsc7(byte[] b)
	{
		if (b.Length >= 16 && b[0] == 82 && b[1] == 83 && b[2] == 67)
		{
			return b[3] == 55;
		}
		return false;
	}
}
