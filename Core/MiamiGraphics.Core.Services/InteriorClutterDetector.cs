using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class InteriorClutterDetector
{
	public enum State
	{
		Vanilla,
		Stripped,
		Custom,
		Unknown
	}

	public sealed record Finding(string Ytyp, string Source, int Objects, int VanillaObjects, bool SameAsVanilla);

	public sealed record Report(State State, IReadOnlyList<Finding> Findings, string? Note = null);

	private sealed class Cache
	{
		public Dictionary<string, VanillaEntry> Vanilla { get; set; } = new Dictionary<string, VanillaEntry>(StringComparer.OrdinalIgnoreCase);

		public Dictionary<string, SourceEntry> Sources { get; set; } = new Dictionary<string, SourceEntry>(StringComparer.OrdinalIgnoreCase);
	}

	private sealed class VanillaEntry
	{
		public int Objects { get; set; }

		public string Sha { get; set; } = "";
	}

	private sealed class SourceEntry
	{
		public string Stamp { get; set; } = "";

		public List<Hit> Hits { get; set; } = new List<Hit>();
	}

	private sealed class Hit
	{
		public string Ytyp { get; set; } = "";

		public int Objects { get; set; }

		public string Sha { get; set; } = "";
	}

	private const double StrippedBelow = 0.9;

	public static readonly IReadOnlyList<string> DefaultYtyps = new string[3] { "v_int_10.ytyp", "v_int_51.ytyp", "v_int_66.ytyp" };

	public static readonly IReadOnlyList<string> DefaultModels = new string[2] { "v_10_liquorstore.ydr", "prop_bar_beerfridge_01.ydr" };

	private static readonly TimeSpan SaveEvery = TimeSpan.FromSeconds(5.0);

	private static int ScanThreads => Math.Clamp(Environment.ProcessorCount / 4, 1, 2);

	public static Report Detect(string gtaRoot, IReadOnlyList<string>? ytyps = null, string? cachePath = null, IReadOnlyList<string>? models = null, Action<string>? log = null)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		HashSet<string> wanted = (ytyps ?? DefaultYtyps).Concat(models ?? DefaultModels).ToHashSet(StringComparer.OrdinalIgnoreCase);
		Cache cache = LoadCache(cachePath);
		bool dirty = false;
		Dictionary<string, VanillaEntry> dictionary = (wanted.All(cache.Vanilla.ContainsKey) ? cache.Vanilla : null);
		bool flag = dictionary == null;
		if (dictionary == null)
		{
			dictionary = ReadVanilla(gtaRoot, wanted, (cachePath == null) ? null : Path.Combine(Path.GetDirectoryName(cachePath), "interiors-vanilla"));
			if (dictionary.Count > 0)
			{
				cache.Vanilla = dictionary;
				SaveCache(cachePath, cache);
			}
		}
		if (dictionary.Count == 0)
		{
			log?.Invoke($"интерьеры: ванильные не прочитаны, {stopwatch.ElapsedMilliseconds} мс");
			return new Report(State.Unknown, Array.Empty<Finding>(), "ванильные интерьеры не прочитаны - сравнивать не с чем");
		}
		List<(string Source, string Path)> sources = OverrideSources(gtaRoot).ToList();
		SourceEntry?[] perSource = new SourceEntry[sources.Count];
		DateTime lastSave = DateTime.UtcNow;
		int rescanned = 0;
		Parallel.For(0, sources.Count, new ParallelOptions
		{
			MaxDegreeOfParallelism = ScanThreads
		}, (int i) =>
		{
			string item = sources[i].Path;
			string text = Stamp(item);
			if (text == null)
			{
				return;
			}
			lock (cache)
			{
				if (cache.Sources.TryGetValue(item, out SourceEntry value2) && value2.Stamp == text)
				{
					perSource[i] = value2;
					return;
				}
			}
			Thread currentThread = Thread.CurrentThread;
			ThreadPriority priority = currentThread.Priority;
			try
			{
				currentThread.Priority = ThreadPriority.BelowNormal;
				SourceEntry sourceEntry2 = new SourceEntry
				{
					Stamp = text
				};
				foreach (var item4 in FindAll(item, wanted))
				{
					string item2 = item4.Name;
					byte[] item3 = item4.Bytes;
					int num2 = (IsObjectList(item2) ? CountObjects(item3) : 0);
					if (num2 >= 0)
					{
						sourceEntry2.Hits.Add(new Hit
						{
							Ytyp = item2,
							Objects = num2,
							Sha = Sha(item3)
						});
					}
				}
				perSource[i] = sourceEntry2;
				lock (cache)
				{
					cache.Sources[item] = sourceEntry2;
					dirty = true;
					rescanned++;
					if (DateTime.UtcNow - lastSave >= SaveEvery)
					{
						SaveCache(cachePath, cache);
						lastSave = DateTime.UtcNow;
						dirty = false;
					}
				}
			}
			finally
			{
				currentThread.Priority = priority;
			}
		});
		List<Finding> list = new List<Finding>();
		for (int num = 0; num < sources.Count; num++)
		{
			SourceEntry sourceEntry = perSource[num];
			if (sourceEntry == null)
			{
				continue;
			}
			foreach (Hit hit in sourceEntry.Hits)
			{
				if (dictionary.TryGetValue(hit.Ytyp, out var value))
				{
					list.Add(new Finding(hit.Ytyp, sources[num].Source, hit.Objects, value.Objects, string.Equals(hit.Sha, value.Sha, StringComparison.Ordinal)));
				}
			}
		}
		if (dirty)
		{
			SaveCache(cachePath, cache);
		}
		Report report = Classify(list);
		log?.Invoke($"интерьеры: {report.State}, пакетов {sources.Count}, пересчитано {rescanned}{(flag ? ", ваниль прочитана заново" : "")}, потоков {ScanThreads}, {stopwatch.ElapsedMilliseconds} мс");
		return report;
	}

	internal static Report Classify(IReadOnlyList<Finding> findings)
	{
		if (findings.Count == 0)
		{
			return new Report(State.Vanilla, findings, "перекрытий интерьеров нет");
		}
		if (findings.Any((Finding f) => f.VanillaObjects > 0 && (double)f.Objects < (double)f.VanillaObjects * 0.9))
		{
			return new Report(State.Stripped, findings);
		}
		if (findings.All((Finding f) => f.SameAsVanilla))
		{
			return new Report(State.Vanilla, findings, "перекрытие есть, но файл ванильный");
		}
		return new Report(State.Custom, findings);
	}

	private static Dictionary<string, VanillaEntry> ReadVanilla(string gtaRoot, HashSet<string> wanted, string? vanillaCacheDir)
	{
		Dictionary<string, VanillaEntry> dictionary = new Dictionary<string, VanillaEntry>(StringComparer.OrdinalIgnoreCase);
		foreach (var (text2, array2) in InteriorVanillaSource.Find(gtaRoot, wanted, vanillaCacheDir))
		{
			int num = (IsObjectList(text2) ? CountObjects(array2) : 0);
			if (num >= 0)
			{
				dictionary[text2] = new VanillaEntry
				{
					Objects = num,
					Sha = Sha(array2)
				};
			}
		}
		return dictionary;
	}

	private static IEnumerable<(string Source, string Path)> OverrideSources(string gtaRoot)
	{
		string text = Path.Combine(gtaRoot, "update", "update.rpf");
		if (File.Exists(text))
		{
			yield return (Source: "update.rpf", Path: text);
		}
		string path = Path.Combine(gtaRoot, "update", "x64", "dlcpacks");
		if (!Directory.Exists(path))
		{
			yield break;
		}
		foreach (string dir in Directory.EnumerateDirectories(path))
		{
			foreach (string item in Directory.EnumerateFiles(dir, "*.rpf"))
			{
				yield return (Source: "dlcpacks/" + Path.GetFileName(dir) + "/" + Path.GetFileName(item), Path: item);
			}
		}
	}

	private static List<(string Name, byte[] Bytes)> FindAll(string archivePath, HashSet<string> wanted)
	{
		List<(string, byte[])> list = new List<(string, byte[])>();
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = OpenMaybeObfuscated(archivePath);
			Walk(rageArchiveWrapper.Root, wanted, list, 3);
		}
		catch
		{
		}
		return list;
	}

	private static void Walk(IArchiveDirectory dir, HashSet<string> wanted, List<(string, byte[])> into, int depth)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (wanted.Contains(archiveFile.Name))
			{
				byte[] array = Read(archiveFile);
				if (array != null)
				{
					into.Add((archiveFile.Name, array));
				}
			}
			if (depth <= 0 || !archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			if (archiveFile is IArchiveBinaryFile { IsCompressed: false, IsEncrypted: false } archiveBinaryFile)
			{
				RageArchiveWrapper7 rageArchiveWrapper = null;
				try
				{
					rageArchiveWrapper = RageArchiveWrapper7.Open(archiveBinaryFile.GetStream(), archiveFile.Name, leaveOpen: true);
				}
				catch
				{
					rageArchiveWrapper = null;
				}
				if (rageArchiveWrapper != null)
				{
					using (rageArchiveWrapper)
					{
						try
						{
							Walk(rageArchiveWrapper.Root, wanted, into, depth - 1);
						}
						catch
						{
						}
					}
					continue;
				}
			}
			byte[] array2 = Read(archiveFile);
			if (array2 == null)
			{
				continue;
			}
			try
			{
				Deobfuscate(array2);
				using MemoryStream stream = new MemoryStream(array2, writable: false);
				using RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Open(stream, archiveFile.Name, leaveOpen: true);
				Walk(rageArchiveWrapper2.Root, wanted, into, depth - 1);
			}
			catch
			{
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			Walk(directories[i], wanted, into, depth);
		}
	}

	private static RageArchiveWrapper7 OpenMaybeObfuscated(string path)
	{
		byte[] array = new byte[12];
		using (FileStream fileStream = File.OpenRead(path))
		{
			fileStream.ReadExactly(array, 0, 12);
		}
		if ((BitConverter.ToUInt32(array, 8) & 0x80000000u) == 0)
		{
			return RageArchiveWrapper7.OpenRead(path);
		}
		MemoryStream memoryStream = new MemoryStream();
		using (FileStream fileStream2 = File.OpenRead(path))
		{
			fileStream2.CopyTo(memoryStream);
		}
		Deobfuscate(memoryStream.GetBuffer());
		memoryStream.Position = 0L;
		return RageArchiveWrapper7.Open(memoryStream, Path.GetFileName(path));
	}

	private static void Deobfuscate(byte[] data)
	{
		if (data.Length >= 12)
		{
			uint num = BitConverter.ToUInt32(data, 8);
			if ((num & 0x80000000u) != 0)
			{
				BitConverter.GetBytes(num & 0x7FFFFFFF).CopyTo(data, 8);
			}
		}
	}

	private static byte[]? Read(IArchiveFile f)
	{
		try
		{
			using MemoryStream memoryStream = new MemoryStream();
			if (f is IArchiveBinaryFile archiveBinaryFile)
			{
				archiveBinaryFile.Export(memoryStream);
			}
			else
			{
				if (!(f is IArchiveResourceFile archiveResourceFile))
				{
					return null;
				}
				archiveResourceFile.Export(memoryStream);
			}
			return memoryStream.ToArray();
		}
		catch
		{
			return null;
		}
	}

	private static bool IsObjectList(string name)
	{
		return name.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase);
	}

	internal static int CountObjects(byte[] ytyp)
	{
		try
		{
			YtypFile ytypFile = new YtypFile();
			ytypFile.Load(ytyp);
			return (ytypFile.AllArchetypes ?? Array.Empty<Archetype>()).OfType<MloArchetype>().Sum((MloArchetype m) => m.entities?.Length ?? 0);
		}
		catch
		{
			return -1;
		}
	}

	private static string Sha(byte[] data)
	{
		return Convert.ToHexString(SHA256.HashData(data));
	}

	private static string? Stamp(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			return fileInfo.Exists ? $"{fileInfo.Length}:{fileInfo.LastWriteTimeUtc.Ticks}" : null;
		}
		catch
		{
			return null;
		}
	}

	private static Cache LoadCache(string? path)
	{
		if (path == null || !File.Exists(path))
		{
			return new Cache();
		}
		try
		{
			return JsonSerializer.Deserialize<Cache>(File.ReadAllText(path)) ?? new Cache();
		}
		catch
		{
			return new Cache();
		}
	}

	private static void SaveCache(string? path, Cache cache)
	{
		if (path == null)
		{
			return;
		}
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			string text = path + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(cache));
			File.Move(text, path, overwrite: true);
		}
		catch
		{
		}
	}
}
