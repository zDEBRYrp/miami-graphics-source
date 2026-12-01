using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Services.OptLayers;

public sealed class OptLayerGameFiles : IOptLayerGameFiles
{
	private readonly string _root;

	private const int MaxDepth = 4;

	private string UpdateRpf => Path.Combine(_root, "update", "update.rpf");

	public OptLayerGameFiles(string gtaRoot)
	{
		_root = gtaRoot;
	}

	public byte[]? ReadUpdate(string path)
	{
		return ReadAt(UpdateRpf, path);
	}

	public byte[]? ReadBase(string archive, string path)
	{
		return ReadAt(Path.Combine(_root, archive), path);
	}

	private static byte[]? ReadAt(string archivePath, string path)
	{
		if (!File.Exists(archivePath))
		{
			return null;
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(archivePath);
		string[] parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
		List<IDisposable> list = new List<IDisposable>();
		try
		{
			IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root;
			int i;
			for (i = 0; i < parts.Length - 1; i++)
			{
				IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
				if (archiveDirectory2 != null)
				{
					archiveDirectory = archiveDirectory2;
					continue;
				}
				IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
				RageArchiveWrapper7 rageArchiveWrapper2 = ((archiveFile == null) ? null : InteriorVanillaSource.OpenNested(archiveFile));
				if (rageArchiveWrapper2 == null)
				{
					return null;
				}
				list.Add(rageArchiveWrapper2);
				archiveDirectory = rageArchiveWrapper2.Root;
			}
			IArchiveFile archiveFile2 = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
			return (archiveFile2 == null) ? null : Decode(archiveFile2);
		}
		finally
		{
			foreach (IDisposable item in list)
			{
				item.Dispose();
			}
		}
	}

	internal static byte[]? Decode(IArchiveFile f)
	{
		try
		{
			if (f is IArchiveResourceFile)
			{
				return InteriorVanillaSource.Read(f);
			}
			if (!(f is IArchiveBinaryFile archiveBinaryFile))
			{
				return null;
			}
			using MemoryStream memoryStream = new MemoryStream();
			archiveBinaryFile.Export(memoryStream);
			byte[] array = memoryStream.ToArray();
			if (archiveBinaryFile.IsEncrypted)
			{
				uint num = (uint)((int)GTA5Hash.CalculateHash(archiveBinaryFile.Name) + (int)archiveBinaryFile.UncompressedSize + 61) % 101u;
				byte[][] pC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
				byte[] array2 = ((pC_NG_KEYS != null) ? pC_NG_KEYS[num] : null);
				if (array2 != null && array2.Length > 0)
				{
					array = GTA5Crypto.Decrypt(array, array2);
				}
			}
			if (!archiveBinaryFile.IsCompressed)
			{
				return array;
			}
			using DeflateStream deflateStream = new DeflateStream(new MemoryStream(array), CompressionMode.Decompress);
			using MemoryStream memoryStream2 = new MemoryStream();
			deflateStream.CopyTo(memoryStream2);
			return memoryStream2.ToArray();
		}
		catch
		{
			return null;
		}
	}

	private IEnumerable<(string Path, string Rel, GameFileSource Source)> Roots()
	{
		if (!Directory.Exists(_root))
		{
			yield break;
		}
		foreach (string item in Directory.EnumerateFiles(_root, "*.rpf").OrderBy((string p) => p, StringComparer.OrdinalIgnoreCase))
		{
			yield return (Path: item, Rel: Path.GetFileName(item), Source: GameFileSource.Base);
		}
		if (File.Exists(UpdateRpf))
		{
			yield return (Path: UpdateRpf, Rel: "update/update.rpf", Source: GameFileSource.Update);
		}
		string[] array = new string[2]
		{
			Path.Combine(_root, "update", "x64", "dlcpacks"),
			Path.Combine(_root, "x64", "dlcpacks")
		};
		foreach (string path in array)
		{
			if (!Directory.Exists(path))
			{
				continue;
			}
			foreach (string item2 in Directory.EnumerateFiles(path, "*.rpf", SearchOption.AllDirectories).OrderBy((string p) => p, StringComparer.OrdinalIgnoreCase))
			{
				yield return (Path: item2, Rel: Path.GetRelativePath(_root, item2).Replace('\\', '/'), Source: GameFileSource.Dlc);
			}
		}
	}

	internal static GameFileSource? UpdateTopSource(string top)
	{
		string text = top.ToLowerInvariant();
		switch (text)
		{
		case "x64":
		case "common":
			return GameFileSource.Update;
		case "dlc_patch":
			return GameFileSource.DlcPatch;
		default:
			if (text.StartsWith("miami_opt", StringComparison.Ordinal))
			{
				return null;
			}
			return GameFileSource.Overlay;
		}
	}

	private void Walk(Func<string, bool> name, Action<GameFileRef, IArchiveFile> onFile, CancellationToken ct)
	{
		foreach (var (fileName, text, gameFileSource) in Roots())
		{
			ct.ThrowIfCancellationRequested();
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(fileName);
				if (gameFileSource == GameFileSource.Update)
				{
					IArchiveFile[] files = rageArchiveWrapper.Root.GetFiles();
					for (int i = 0; i < files.Length; i++)
					{
						Visit(files[i], text, gameFileSource, 0, name, onFile, ct);
					}
					IArchiveDirectory[] directories = rageArchiveWrapper.Root.GetDirectories();
					foreach (IArchiveDirectory archiveDirectory in directories)
					{
						GameFileSource? gameFileSource2 = UpdateTopSource(archiveDirectory.Name);
						if (gameFileSource2.HasValue)
						{
							GameFileSource valueOrDefault = gameFileSource2.GetValueOrDefault();
							WalkDir(archiveDirectory, text + "/" + archiveDirectory.Name, valueOrDefault, 0, name, onFile, ct);
						}
					}
				}
				else
				{
					WalkDir(rageArchiveWrapper.Root, text, gameFileSource, 0, name, onFile, ct);
				}
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch
			{
			}
		}
	}

	private static void WalkDir(IArchiveDirectory dir, string at, GameFileSource source, int depth, Func<string, bool> name, Action<GameFileRef, IArchiveFile> onFile, CancellationToken ct)
	{
		IArchiveFile[] files = dir.GetFiles();
		for (int i = 0; i < files.Length; i++)
		{
			Visit(files[i], at, source, depth, name, onFile, ct);
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			WalkDir(archiveDirectory, at + "/" + archiveDirectory.Name, source, depth, name, onFile, ct);
		}
	}

	private static void Visit(IArchiveFile f, string at, GameFileSource source, int depth, Func<string, bool> name, Action<GameFileRef, IArchiveFile> onFile, CancellationToken ct)
	{
		string text = f.Name ?? "";
		if (text.Length == 0)
		{
			return;
		}
		if (text.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			if (depth >= 4)
			{
				return;
			}
			ct.ThrowIfCancellationRequested();
			using RageArchiveWrapper7 rageArchiveWrapper = InteriorVanillaSource.OpenNested(f);
			if (rageArchiveWrapper != null)
			{
				WalkDir(rageArchiveWrapper.Root, at + "/" + text, source, depth + 1, name, onFile, ct);
			}
			return;
		}
		if (name(text))
		{
			onFile(new GameFileRef(text.ToLowerInvariant(), at + "/" + text, source, f.Size), f);
		}
	}

	public IReadOnlyList<GameFileRef> Census(Func<string, bool> name, CancellationToken ct = default(CancellationToken))
	{
		List<GameFileRef> list = new List<GameFileRef>();
		Walk(name, (GameFileRef r, IArchiveFile _) =>
		{
			list.Add(r);
		}, ct);
		return list;
	}

	public void ReadEach(IReadOnlyCollection<GameFileRef> refs, Action<GameFileRef, byte[]> onFile, CancellationToken ct = default(CancellationToken))
	{
		if (refs.Count == 0)
		{
			return;
		}
		Dictionary<string, GameFileRef> byWhere = refs.ToDictionary((GameFileRef r) => r.Where, StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = refs.Select((GameFileRef r) => r.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		Walk(hashSet.Contains, (GameFileRef r, IArchiveFile f) =>
		{
			if (byWhere.TryGetValue(r.Where, out var value))
			{
				byte[] array = Decode(f);
				if (array != null)
				{
					onFile(value, array);
				}
			}
		}, ct);
	}

	public static Dictionary<string, GameFileRef> Winners(IEnumerable<GameFileRef> all)
	{
		Dictionary<string, GameFileRef> dictionary = new Dictionary<string, GameFileRef>(StringComparer.OrdinalIgnoreCase);
		foreach (GameFileRef item in all)
		{
			if (!dictionary.TryGetValue(item.Name, out var value) || item.Source > value.Source)
			{
				dictionary[item.Name] = item;
			}
		}
		return dictionary;
	}
}
