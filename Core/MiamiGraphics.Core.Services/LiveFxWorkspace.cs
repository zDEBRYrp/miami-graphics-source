using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services.Fx;
using MiamiGraphics.Core.Services.TracerPreview;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class LiveFxWorkspace
{
	public sealed class Staged
	{
		public string WorkDir { get; init; } = "";

		public DiffManifest Manifest { get; init; } = new DiffManifest();

		public Dictionary<string, byte[]> Original { get; } = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

		public int Cores { get; set; }

		public HashSet<string> Restored { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		public HashSet<string> OverlayCores { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
	}

	public static readonly string[] CorePaths = new string[3] { "x64/patch/data/effects/ptfx.rpf/core.ypt", "x64/patch/data/effects/ptfx_hi.rpf/core.ypt", "x64/patch/data/effects/ptfx_lo.rpf/core.ypt" };

	public const string ClipRegionsPath = "common/data/effects/ptxclipregions.dat";

	private const string PatchFilesDir = "patch_files";

	public static readonly string[] QualityArchives = CorePaths.Select((string p) =>
	{
		int length = "/core.ypt".Length;
		return p.Substring(0, p.Length - length);
	}).ToArray();

	public static Staged Stage(string updateRpf, string workDir)
	{
		return Stage(updateRpf, workDir, FxVanillaTable.CleanUpdateRpf());
	}

	public static Staged Stage(string updateRpf, string workDir, string? cleanUpdateRpf)
	{
		if (Directory.Exists(workDir))
		{
			Directory.Delete(workDir, recursive: true);
		}
		Directory.CreateDirectory(Path.Combine(workDir, "patch_files"));
		Staged staged = new Staged
		{
			WorkDir = workDir
		};
		string key;
		byte[] value;
		foreach (KeyValuePair<string, byte[]> item in PatchCustomizationSupport.ExtractManyFromArchive(updateRpf, CorePaths.Append("common/data/effects/ptxclipregions.dat")))
		{
			item.Deconstruct(out key, out value);
			string text = key;
			byte[] array = value;
			if (array.Length != 0)
			{
				Put(staged, text, array);
				if (!text.Equals("common/data/effects/ptxclipregions.dat", StringComparison.OrdinalIgnoreCase))
				{
					staged.Cores++;
				}
			}
		}
		byte[] array2 = PatchCustomizationSupport.TryExtractLiveFileBytes(updateRpf, "content.xml");
		if (array2 != null && array2.Length > 0)
		{
			List<string> shippedPaths = PlainEntries(updateRpf);
			HashSet<string> hashSet = new HashSet<string>(TracerCoreResolver.QualityArchives.Select(Norm), StringComparer.OrdinalIgnoreCase);
			foreach (string item2 in HitFxGraftService.OverlayCoreCandidates(array2, shippedPaths))
			{
				if (hashSet.Contains(Norm(item2)))
				{
					continue;
				}
				byte[] array3 = PatchCustomizationSupport.TryExtractLiveFileBytes(updateRpf, item2 + "/core.ypt");
				if (array3 != null && array3.Length > 0)
				{
					byte[] array4 = PatchCustomizationSupport.TryExtractLiveFileBytes(updateRpf, item2);
					if (array4 != null && array4.Length > 0)
					{
						Put(staged, item2, array4);
						staged.OverlayCores.Add(Norm(item2));
						staged.Cores++;
						Console.WriteLine($"[LiveFx] оверлей с ядром: {item2} ({array4.Length} b)");
					}
				}
			}
		}
		if (staged.Cores == 0)
		{
			foreach (KeyValuePair<string, byte[]> item3 in CleanQualityArchives(cleanUpdateRpf))
			{
				item3.Deconstruct(out key, out value);
				string text2 = key;
				byte[] array5 = value;
				Put(staged, text2, array5);
				staged.Restored.Add(Norm(text2));
				staged.Cores++;
				Console.WriteLine($"[LiveFx] в update.rpf нет читаемого ядра: {text2} из чистой копии ({array5.Length} b)");
			}
		}
		Console.WriteLine($"[LiveFx] из update.rpf: ядер {staged.Cores}, файлов {staged.Original.Count}");
		return staged;
	}

	public static Dictionary<string, byte[]> CleanQualityArchives(string? cleanUpdateRpf)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		if (string.IsNullOrWhiteSpace(cleanUpdateRpf) || !File.Exists(cleanUpdateRpf))
		{
			return dictionary;
		}
		foreach (KeyValuePair<string, byte[]> item in PatchCustomizationSupport.ExtractManyFromArchive(cleanUpdateRpf, QualityArchives))
		{
			item.Deconstruct(out var key, out var value);
			string text = key;
			byte[] array = value;
			value = CoreOfArchive(array, Path.GetFileName(text));
			if (value != null && value.Length > 0)
			{
				dictionary[text] = array;
			}
		}
		return dictionary;
	}

	public static byte[]? CoreOfArchive(byte[] archive, string name)
	{
		if (archive.Length < 16)
		{
			return null;
		}
		try
		{
			using MemoryStream stream = new MemoryStream(archive, writable: false);
			using IArchive archive2 = RageArchiveWrapper7.Open(stream, name, leaveOpen: true);
			IArchiveFile archiveFile = archive2.Root.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals("core.ypt", StringComparison.OrdinalIgnoreCase));
			return (archiveFile == null) ? null : PatchCustomizationSupport.GetRealFileBytes(archiveFile);
		}
		catch
		{
			return null;
		}
	}

	public static List<KeyValuePair<string, byte[]>> Collect(Staged st)
	{
		List<KeyValuePair<string, byte[]>> list = new List<KeyValuePair<string, byte[]>>();
		foreach (PatchAction action in st.Manifest.Actions)
		{
			if (action.Type == ActionType.Delete || string.IsNullOrWhiteSpace(action.SourcePath))
			{
				continue;
			}
			string path = Path.Combine(st.WorkDir, action.SourcePath.Replace('/', Path.DirectorySeparatorChar));
			if (File.Exists(path))
			{
				string key = Norm(action.TargetPath);
				byte[] array = File.ReadAllBytes(path);
				if (!st.Original.TryGetValue(key, out byte[] value) || !value.AsSpan().SequenceEqual(array))
				{
					list.Add(new KeyValuePair<string, byte[]>(key, array));
				}
			}
		}
		return list;
	}

	public static HashSet<string> OverlayCoresKeepingFiles(Staged st, IEnumerable<KeyValuePair<string, byte[]>> files)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (var (p, archive) in files)
		{
			string text2 = Norm(p);
			if (st.OverlayCores.Contains(text2) && st.Original.TryGetValue(text2, out byte[] value))
			{
				string fileName = Path.GetFileName(text2);
				HashSet<string> hashSet2 = FileNames(value, fileName);
				HashSet<string> hashSet3 = FileNames(archive, fileName);
				if (hashSet2 != null && hashSet3 != null && hashSet2.SetEquals(hashSet3) && hashSet3.Contains("core.ypt"))
				{
					hashSet.Add(text2);
				}
			}
		}
		return hashSet;
	}

	private static HashSet<string>? FileNames(byte[] archive, string name)
	{
		if (archive.Length < 16)
		{
			return null;
		}
		try
		{
			HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			using (MemoryStream stream = new MemoryStream(archive, writable: false))
			{
				using IArchive archive2 = RageArchiveWrapper7.Open(stream, name, leaveOpen: true);
				Walk(archive2.Root, "");
				return set;
			}
			void Walk(IArchiveDirectory dir, string prefix)
			{
				IArchiveFile[] files = dir.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					set.Add((prefix + archiveFile.Name).ToLowerInvariant());
				}
				IArchiveDirectory[] directories = dir.GetDirectories();
				foreach (IArchiveDirectory archiveDirectory in directories)
				{
					Walk(archiveDirectory, prefix + archiveDirectory.Name + "/");
				}
			}
		}
		catch
		{
			return null;
		}
	}

	public static string Sha(byte[] bytes)
	{
		return Convert.ToHexString(SHA256.HashData(bytes));
	}

	private static void Put(Staged st, string tp, byte[] bytes)
	{
		tp = Norm(tp);
		string text = Path.Combine(st.WorkDir, "patch_files", tp.Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(text));
		File.WriteAllBytes(text, bytes);
		PatchCustomizationSupport.UpsertPatchAction(st.Manifest, st.WorkDir, new PatchWorkspaceFile
		{
			TargetPath = tp,
			PhysicalPath = text,
			ActionType = ActionType.Replace
		});
		st.Original[tp] = bytes;
	}

	internal static List<string> PlainEntries(string updateRpf)
	{
		List<string> list = new List<string>();
		try
		{
			using IArchive archive = RageArchiveWrapper7.OpenRead(updateRpf);
			Walk(archive.Root, "");
		}
		catch (Exception ex)
		{
			Console.WriteLine("[LiveFx] оглавление update.rpf не прочитано: " + ex.Message);
		}
		return list;
		void Walk(IArchiveDirectory dir, string prefix)
		{
			IArchiveFile[] files = dir.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				list.Add(prefix + archiveFile.Name);
			}
			IArchiveDirectory[] directories = dir.GetDirectories();
			foreach (IArchiveDirectory archiveDirectory in directories)
			{
				Walk(archiveDirectory, prefix + archiveDirectory.Name + "/");
			}
		}
	}

	private static string Norm(string p)
	{
		return p.Replace('\\', '/').TrimStart('/');
	}
}
