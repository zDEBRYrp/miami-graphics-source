using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Services;

public static class PatchCustomizationSupport
{
	public enum LiveEntry
	{
		Present,
		Absent,
		NotRpf7,
		Unreadable
	}

	private const uint Rpf7Ident = 1380992567u;

	internal static Action<string>? AfterLiveFlushForTests;

	public static List<PatchWorkspaceFile> FindExistingFiles(string patchRootDirectory, DiffManifest manifest, string fileName)
	{
		Dictionary<string, PatchWorkspaceFile> dictionary = new Dictionary<string, PatchWorkspaceFile>(StringComparer.OrdinalIgnoreCase);
		string text = Path.Combine(patchRootDirectory, "patch_files");
		foreach (PatchAction item in manifest.Actions.Where((PatchAction a) => a.Type != ActionType.Delete && !string.IsNullOrWhiteSpace(a.TargetPath) && a.TargetPath.EndsWith(fileName, StringComparison.OrdinalIgnoreCase)))
		{
			string text2 = NormalizePath(item.TargetPath);
			string text3 = ResolvePhysicalPath(patchRootDirectory, item, text2);
			if (!string.IsNullOrWhiteSpace(text3) && File.Exists(text3))
			{
				dictionary[text2] = new PatchWorkspaceFile
				{
					TargetPath = text2,
					PhysicalPath = text3,
					ActionType = item.Type
				};
			}
		}
		if (Directory.Exists(text))
		{
			string[] files = Directory.GetFiles(text, fileName, SearchOption.AllDirectories);
			foreach (string text4 in files)
			{
				string text5 = NormalizePath(Path.GetRelativePath(text, text4));
				if (!dictionary.ContainsKey(text5))
				{
					dictionary[text5] = new PatchWorkspaceFile
					{
						TargetPath = text5,
						PhysicalPath = text4,
						ActionType = ActionType.Replace
					};
				}
			}
		}
		foreach (PatchWorkspaceFile item2 in FindNestedFilesFromComponentMap(patchRootDirectory, manifest, fileName))
		{
			dictionary[item2.TargetPath] = item2;
		}
		return dictionary.Values.OrderBy((PatchWorkspaceFile x) => x.TargetPath, StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static List<string> ResolveOriginalTargetPaths(string gtaRootPath, string targetFileName, IReadOnlyList<string>? defaultTargetPaths, params string[] rpfNameHints)
	{
		List<string> ordered = new List<string>();
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			using IArchive archive = RageArchiveWrapper7.OpenRead(ResolveUpdateRpfPath(gtaRootPath));
			ContentXmlInfo contentXmlInfo;
			try
			{
				contentXmlInfo = new ContentXmlAnalyzer().AnalyzeFromArchive(archive.Root);
			}
			catch
			{
				contentXmlInfo = new ContentXmlInfo();
			}
			foreach (string item2 in contentXmlInfo.CustomRpfs.Concat(contentXmlInfo.DefaultRpfs))
			{
				List<string> list = new List<string>();
				CollectPathsInDeclaredRpf(archive.Root, item2, targetFileName, list);
				foreach (string item3 in list)
				{
					Add(item3);
				}
			}
			if (rpfNameHints != null && rpfNameHints.Length > 0)
			{
				List<string> list2 = new List<string>();
				CollectPathsRecursive(archive.Root, "", targetFileName, rpfNameHints, list2);
				foreach (string item4 in list2)
				{
					Add(item4);
				}
			}
			List<string> list3 = new List<string>();
			CollectPathsRecursive(archive.Root, "", targetFileName, Array.Empty<string>(), list3);
			foreach (string item5 in list3)
			{
				Add(item5);
			}
		}
		catch (Exception)
		{
		}
		if (defaultTargetPaths != null)
		{
			foreach (string defaultTargetPath in defaultTargetPaths)
			{
				Add(defaultTargetPath);
			}
		}
		return ordered;
		void Add(string path)
		{
			string item = NormalizePath(path);
			if (seen.Add(item))
			{
				ordered.Add(item);
			}
		}
	}

	public static List<PatchWorkspaceFile> EnsureOriginalsImported(string patchRootDirectory, DiffManifest manifest, string gtaRootPath, string targetFileName, IReadOnlyList<string>? defaultTargetPaths, params string[] rpfNameHints)
	{
		string text = ResolveUpdateRpfPath(gtaRootPath);
		List<string> list = ResolveOriginalTargetPaths(gtaRootPath, targetFileName, defaultTargetPaths, rpfNameHints);
		if (list.Count == 0)
		{
			throw new ArgumentException("No candidate paths resolved for '" + targetFileName + "' - pass default target paths or rpf name hints.", "targetFileName");
		}
		Dictionary<string, byte[]> dictionary = ExtractManyFromArchive(text, list);
		List<PatchWorkspaceFile> list2 = new List<PatchWorkspaceFile>();
		foreach (string item in list)
		{
			if (!dictionary.TryGetValue(item, out var value) || value == null)
			{
				continue;
			}
			try
			{
				string text2 = SafePath.ResolveInside(Path.Combine(patchRootDirectory, "patch_files"), item, "patch_files");
				string directoryName = Path.GetDirectoryName(text2);
				if (!string.IsNullOrWhiteSpace(directoryName))
				{
					Directory.CreateDirectory(directoryName);
				}
				File.WriteAllBytes(text2, value);
				PatchWorkspaceFile patchWorkspaceFile = new PatchWorkspaceFile
				{
					TargetPath = item,
					PhysicalPath = text2,
					ActionType = ActionType.Import
				};
				UpsertPatchAction(manifest, patchRootDirectory, patchWorkspaceFile);
				list2.Add(patchWorkspaceFile);
			}
			catch (Exception ex)
			{
				Console.WriteLine("[PatchCustomizationSupport] import '" + item + "' failed: " + ex.Message);
			}
		}
		if (list2.Count == 0)
		{
			throw new FileNotFoundException($"Failed to extract '{targetFileName}' from {text}. Checked paths: {string.Join(", ", list)}");
		}
		Console.WriteLine($"[PatchCustomizationSupport] '{targetFileName}': imported {list2.Count} original(s): {string.Join(", ", list2.Select((PatchWorkspaceFile f) => f.TargetPath))}");
		return list2;
	}

	private static void CollectPathsInDeclaredRpf(IArchiveDirectory updateRoot, string declaredRpfPath, string targetFileName, List<string> results)
	{
		if (!declaredRpfPath.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			return;
		}
		string[] parts = NormalizePath(declaredRpfPath).Split(new char[1] { '/' }, StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length == 0)
		{
			return;
		}
		IArchiveDirectory archiveDirectory = updateRoot;
		foreach (string part in parts.Take(parts.Length - 1))
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return;
			}
		}
		if (!(archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
		{
			return;
		}
		try
		{
			using Stream stream = archiveBinaryFile.GetStream();
			using IArchive archive = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
			CollectPathsRecursive(archive.Root, NormalizePath(declaredRpfPath), targetFileName, Array.Empty<string>(), results);
		}
		catch
		{
		}
	}

	public static byte[]? GetCleanOriginalBytes(string gtaRootPath, IReadOnlyList<string> candidateTargetPaths)
	{
		if (candidateTargetPaths == null || candidateTargetPaths.Count == 0)
		{
			return null;
		}
		string archivePath = ResolveUpdateRpfPath(gtaRootPath);
		foreach (string candidateTargetPath in candidateTargetPaths)
		{
			if (!candidateTargetPath.EndsWith("core.ypt", StringComparison.OrdinalIgnoreCase) || (!candidateTargetPath.Contains("ptfx_hi", StringComparison.OrdinalIgnoreCase) && !candidateTargetPath.Contains("ptfx_lo", StringComparison.OrdinalIgnoreCase)))
			{
				byte[] array = TryExtractFile(archivePath, candidateTargetPath);
				if (array != null)
				{
					return array;
				}
			}
		}
		return null;
	}

	public static byte[]? GetCleanBytesForExactPath(string gtaRootPath, string internalPath)
	{
		if (string.IsNullOrWhiteSpace(internalPath))
		{
			return null;
		}
		try
		{
			return TryExtractFile(ResolveUpdateRpfPath(gtaRootPath), internalPath);
		}
		catch
		{
			return null;
		}
	}

	public static byte[]? GetVanillaBytesForExactPath(string? gtaRootPath, string internalPath)
	{
		byte[] array = FromCleanBackup(internalPath, out var _);
		if (array != null)
		{
			return array;
		}
		if (!string.IsNullOrWhiteSpace(gtaRootPath))
		{
			return GetCleanBytesForExactPath(gtaRootPath, internalPath);
		}
		return null;
	}

	private static byte[]? FromCleanBackup(string internalPath, out bool haveCopy)
	{
		haveCopy = false;
		try
		{
			foreach (FileInfo item in GameBackupHome.CleanUpdateCopies())
			{
				haveCopy = true;
				byte[] bytesFromArchiveExactPath = GetBytesFromArchiveExactPath(item.FullName, internalPath);
				if (bytesFromArchiveExactPath != null)
				{
					return bytesFromArchiveExactPath;
				}
			}
		}
		catch
		{
		}
		return null;
	}

	public static byte[]? GetVanillaBytesWithCommonRpf(string? gtaRootPath, string internalPath)
	{
		string p = internalPath.Replace('\\', '/').TrimStart('/');
		byte[] array = FromCleanBackup(internalPath, out var haveCopy);
		if (array != null)
		{
			return array;
		}
		if (string.IsNullOrWhiteSpace(gtaRootPath))
		{
			return null;
		}
		if (haveCopy)
		{
			byte[] array2 = FromCommon();
			if (array2 != null)
			{
				return array2;
			}
		}
		return GetCleanBytesForExactPath(gtaRootPath, internalPath) ?? FromCommon();
		byte[]? FromCommon()
		{
			if (!p.StartsWith("common/", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			string rpfPath = Path.Combine(gtaRootPath, "common.rpf");
			string text = p;
			int length = "common/".Length;
			return GetBytesFromArchiveExactPath(rpfPath, text.Substring(length, text.Length - length));
		}
	}

	public static byte[]? GetBytesFromArchiveExactPath(string rpfPath, string internalPath)
	{
		if (string.IsNullOrWhiteSpace(rpfPath) || string.IsNullOrWhiteSpace(internalPath))
		{
			return null;
		}
		try
		{
			return TryExtractFile(rpfPath, internalPath);
		}
		catch
		{
			return null;
		}
	}

	public static Dictionary<string, byte[]> ExtractManyFromArchive(string rpfPath, IEnumerable<string> internalPaths)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		List<string> list = internalPaths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		if (list.Count == 0)
		{
			return dictionary;
		}
		TailLayerScope tailLayerScope = TailLayerScope.For(rpfPath);
		if (tailLayerScope != null)
		{
			foreach (string item in list)
			{
				byte[] array = tailLayerScope.Read(item);
				if (array != null)
				{
					dictionary[item] = array;
				}
			}
			return dictionary;
		}
		try
		{
			using IArchive archive = RageArchiveWrapper7.OpenRead(rpfPath);
			foreach (string item2 in list)
			{
				try
				{
					string[] parts = NormalizePath(item2).Split(new char[1] { '/' }, StringSplitOptions.RemoveEmptyEntries);
					if (TryExtractRecursive(archive.Root, parts, 0, out byte[] bytes) && bytes != null)
					{
						dictionary[item2] = bytes;
					}
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
		return dictionary;
	}

	public static void UpsertPatchAction(DiffManifest manifest, string patchRootDirectory, PatchWorkspaceFile workspaceFile)
	{
		if (!string.IsNullOrWhiteSpace(workspaceFile.ParentRpfPhysicalPath))
		{
			ReplaceFileInsideArchive(workspaceFile.ParentRpfPhysicalPath, workspaceFile.InternalPathInRpf ?? throw new InvalidOperationException("InternalPathInRpf is required."), File.ReadAllBytes(workspaceFile.PhysicalPath));
			return;
		}
		string normalizedTargetPath = NormalizePath(workspaceFile.TargetPath);
		string fullPath = Path.GetFullPath(workspaceFile.PhysicalPath);
		PatchAction patchAction = manifest.Actions.FirstOrDefault((PatchAction a) => NormalizePath(a.TargetPath) == normalizedTargetPath);
		if (patchAction != null)
		{
			manifest.Actions.Remove(patchAction);
		}
		ActionType type = ((patchAction != null && patchAction.Type != ActionType.Delete) ? patchAction.Type : workspaceFile.ActionType);
		byte[] array = File.ReadAllBytes(fullPath);
		string sourcePath = NormalizePath(Path.GetRelativePath(patchRootDirectory, fullPath));
		manifest.Actions.Add(new PatchAction
		{
			Type = type,
			TargetPath = normalizedTargetPath,
			SourcePath = sourcePath,
			Size = array.LongLength,
			Sha256 = ComputeSha256(array),
			IsWholeReplaceNestedRpf = normalizedTargetPath.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)
		});
	}

	public static void RecalculateTotalPatchSize(DiffManifest manifest)
	{
		manifest.TotalPatchSize = manifest.Actions.Where((PatchAction a) => a.Type != ActionType.Delete).Sum((PatchAction a) => a.Size);
	}

	private static IEnumerable<PatchWorkspaceFile> FindNestedFilesFromComponentMap(string patchRootDirectory, DiffManifest manifest, string fileName)
	{
		string path = Path.Combine(patchRootDirectory, "component_map.json");
		if (!File.Exists(path))
		{
			yield break;
		}
		ResolvedComponentMap resolvedComponentMap;
		try
		{
			resolvedComponentMap = JsonSerializer.Deserialize<ResolvedComponentMap>(File.ReadAllText(path), new JsonSerializerOptions
			{
				PropertyNameCaseInsensitive = true
			});
		}
		catch
		{
			yield break;
		}
		if (resolvedComponentMap?.Components == null)
		{
			yield break;
		}
		foreach (string item in (from text in resolvedComponentMap.Components.Values.Where((ComponentInfo component) => component?.IsFound ?? false).SelectMany((ComponentInfo component) =>
			{
				IEnumerable<string> internalPaths = component.InternalPaths;
				return internalPaths ?? Enumerable.Empty<string>();
			})
			where text.EndsWith(fileName, StringComparison.OrdinalIgnoreCase)
			select text).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			if (TrySplitPhysicalRpfPath(item, out string parentRpfRelativePath, out string internalPathInRpf) && TryResolveParentRpf(patchRootDirectory, parentRpfRelativePath, out string parentRpfPhysicalPath) && File.Exists(parentRpfPhysicalPath))
			{
				byte[] array = TryExtractFile(parentRpfPhysicalPath, internalPathInRpf);
				if (array != null)
				{
					string physicalPath = CreateTempWorkspaceFile(fileName, array);
					yield return new PatchWorkspaceFile
					{
						TargetPath = NormalizePath(item),
						PhysicalPath = physicalPath,
						ActionType = ResolveParentArchiveActionType(manifest, parentRpfRelativePath),
						ParentRpfPhysicalPath = parentRpfPhysicalPath,
						InternalPathInRpf = NormalizePath(internalPathInRpf)
					};
				}
			}
		}
	}

	private static string ResolveUpdateRpfPath(string gtaRootPath)
	{
		if (string.IsNullOrWhiteSpace(gtaRootPath))
		{
			throw new FileNotFoundException("GTA root path is empty. Set it via HardwareLocator or Admin → Settings → Paths → GTA path override.");
		}
		string text = Path.Combine(gtaRootPath, "update\\update.rpf");
		if (File.Exists(text))
		{
			return text;
		}
		throw new FileNotFoundException("update.rpf was not found at '" + text + "'. Check Admin → Settings → Paths → GTA path override.");
	}

	private static byte[]? TryExtractFile(string archivePath, string targetPath)
	{
		TailLayerScope tailLayerScope = TailLayerScope.For(archivePath);
		if (tailLayerScope != null)
		{
			return tailLayerScope.Read(targetPath);
		}
		using IArchive archive = RageArchiveWrapper7.OpenRead(archivePath);
		string[] parts = NormalizePath(targetPath).Split(new char[1] { '/' }, StringSplitOptions.RemoveEmptyEntries);
		if (TryExtractRecursive(archive.Root, parts, 0, out byte[] bytes))
		{
			return bytes;
		}
		return null;
	}

	private static bool TryExtractRecursive(IArchiveDirectory currentDirectory, string[] parts, int index, out byte[]? bytes)
	{
		bytes = null;
		if (index >= parts.Length)
		{
			return false;
		}
		string currentPart = parts[index];
		if (index == parts.Length - 1)
		{
			IArchiveFile archiveFile = currentDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(currentPart, StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return false;
			}
			bytes = GetRealFileBytes(archiveFile);
			return true;
		}
		IArchiveDirectory archiveDirectory = currentDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(currentPart, StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			return TryExtractRecursive(archiveDirectory, parts, index + 1, out bytes);
		}
		if (currentDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(currentPart, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile && currentPart.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			using (Stream stream = archiveBinaryFile.GetStream())
			{
				using IArchive archive = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				return TryExtractRecursive(archive.Root, parts, index + 1, out bytes);
			}
		}
		return false;
	}

	public static string? FindInternalPathByName(string gtaRootPath, string fileName, params string[] rpfNameHints)
	{
		return FindInternalPathsByName(gtaRootPath, fileName, rpfNameHints).FirstOrDefault();
	}

	public static List<string> FindInternalPathsByName(string gtaRootPath, string fileName, params string[] rpfNameHints)
	{
		Exception openError;
		return FindInternalPathsByName(gtaRootPath, fileName, rpfNameHints, out openError);
	}

	public static List<string> FindInternalPathsByName(string gtaRootPath, string fileName, string[]? rpfNameHints, out Exception? openError)
	{
		openError = null;
		List<string> list = new List<string>();
		try
		{
			string fileName2 = ResolveUpdateRpfPath(gtaRootPath);
			string[] rpfHints = ((rpfNameHints != null && rpfNameHints.Length > 0) ? rpfNameHints : new string[2] { "minimap", "scaleform" });
			using IArchive archive = RageArchiveWrapper7.OpenRead(fileName2);
			CollectPathsRecursive(archive.Root, "", fileName, rpfHints, list);
		}
		catch (Exception ex)
		{
			openError = ex;
		}
		return list;
	}

	public static List<string> FindInternalPathsByNameDeep(string gtaRootPath, string fileName)
	{
		Exception openError;
		return FindInternalPathsByNameDeep(gtaRootPath, fileName, out openError);
	}

	public static List<string> FindInternalPathsDeepWhere(string gtaRootPath, Func<string, bool> leafMatch, int maxHits = int.MaxValue)
	{
		List<string> list = new List<string>();
		TailLayerScope tailLayerScope = TailLayerScope.ForGame(gtaRootPath);
		if (tailLayerScope != null)
		{
			try
			{
				return tailLayerScope.View.FindDeepWhere(leafMatch, maxHits);
			}
			catch (Exception ex)
			{
				tailLayerScope.SetFault("tail.find:" + ex.Message);
				return list;
			}
		}
		try
		{
			using IArchive archive = RageArchiveWrapper7.OpenRead(ResolveUpdateRpfPath(gtaRootPath));
			CollectDeepWhere(archive.Root, "", leafMatch, list, maxHits, 0);
		}
		catch
		{
		}
		return list;
	}

	private static void CollectDeepWhere(IArchiveDirectory dir, string prefix, Func<string, bool> leafMatch, List<string> results, int maxHits, int depth)
	{
		if (results.Count >= maxHits || depth > 8)
		{
			return;
		}
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (results.Count >= maxHits)
			{
				return;
			}
			if (leafMatch(archiveFile.Name))
			{
				results.Add(prefix + archiveFile.Name);
			}
			else
			{
				if (!archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(archiveFile is IArchiveBinaryFile archiveBinaryFile))
				{
					continue;
				}
				try
				{
					using Stream stream = archiveBinaryFile.GetStream();
					using IArchive archive = RageArchiveWrapper7.Open(stream, archiveFile.Name, leaveOpen: true);
					CollectDeepWhere(archive.Root, prefix + archiveFile.Name + "/", leafMatch, results, maxHits, depth + 1);
				}
				catch
				{
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			if (results.Count >= maxHits)
			{
				break;
			}
			CollectDeepWhere(archiveDirectory, prefix + archiveDirectory.Name + "/", leafMatch, results, maxHits, depth + 1);
		}
	}

	public static List<string> FindInternalPathsByNameDeep(string gtaRootPath, string fileName, out Exception? openError)
	{
		openError = null;
		List<string> list = new List<string>();
		try
		{
			using IArchive archive = RageArchiveWrapper7.OpenRead(ResolveUpdateRpfPath(gtaRootPath));
			CollectPathsRecursive(archive.Root, "", fileName, Array.Empty<string>(), list);
		}
		catch (Exception ex)
		{
			openError = ex;
		}
		return list;
	}

	public static List<string> EnumerateInternalPaths(string gtaRootPath, Func<string, bool> leafMatch)
	{
		List<string> list = new List<string>();
		TailLayerScope tailLayerScope = TailLayerScope.ForGame(gtaRootPath);
		if (tailLayerScope != null)
		{
			try
			{
				CollectLeafPathsRecursive(tailLayerScope.View.Root, "", leafMatch, list);
			}
			catch (Exception ex)
			{
				tailLayerScope.SetFault("tail.list:" + ex.Message);
			}
			return list;
		}
		try
		{
			using IArchive archive = RageArchiveWrapper7.OpenRead(ResolveUpdateRpfPath(gtaRootPath));
			CollectLeafPathsRecursive(archive.Root, "", leafMatch, list);
		}
		catch
		{
		}
		return list;
	}

	private static void CollectLeafPathsRecursive(IArchiveDirectory dir, string prefix, Func<string, bool> leafMatch, List<string> results)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (leafMatch(archiveFile.Name))
			{
				results.Add((prefix.Length == 0) ? archiveFile.Name : (prefix + "/" + archiveFile.Name));
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			CollectLeafPathsRecursive(archiveDirectory, (prefix.Length == 0) ? archiveDirectory.Name : (prefix + "/" + archiveDirectory.Name), leafMatch, results);
		}
	}

	public static List<string> EnumerateFilesByContent(string gtaRootPath, Func<string, bool> leafMatch, Func<string, bool> contentMatch)
	{
		List<string> list = new List<string>();
		TailLayerScope tailLayerScope = TailLayerScope.ForGame(gtaRootPath);
		if (tailLayerScope != null)
		{
			try
			{
				CollectContentPathsRecursive(tailLayerScope.View.Root, "", leafMatch, contentMatch, list);
			}
			catch (Exception ex)
			{
				tailLayerScope.SetFault("tail.list:" + ex.Message);
			}
			return list;
		}
		try
		{
			using IArchive archive = RageArchiveWrapper7.OpenRead(ResolveUpdateRpfPath(gtaRootPath));
			CollectContentPathsRecursive(archive.Root, "", leafMatch, contentMatch, list);
		}
		catch
		{
		}
		return list;
	}

	private static void CollectContentPathsRecursive(IArchiveDirectory dir, string prefix, Func<string, bool> leafMatch, Func<string, bool> contentMatch, List<string> results)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (!leafMatch(archiveFile.Name))
			{
				continue;
			}
			byte[] realFileBytes;
			try
			{
				realFileBytes = GetRealFileBytes(archiveFile);
			}
			catch
			{
				continue;
			}
			if (realFileBytes != null)
			{
				string arg;
				try
				{
					arg = Encoding.UTF8.GetString(realFileBytes);
				}
				catch
				{
					continue;
				}
				if (contentMatch(arg))
				{
					results.Add((prefix.Length == 0) ? archiveFile.Name : (prefix + "/" + archiveFile.Name));
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			CollectContentPathsRecursive(archiveDirectory, (prefix.Length == 0) ? archiveDirectory.Name : (prefix + "/" + archiveDirectory.Name), leafMatch, contentMatch, results);
		}
	}

	private static void CollectPathsRecursive(IArchiveDirectory dir, string prefix, string fileName, string[] rpfHints, List<string> results)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (archiveFile.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase))
			{
				results.Add((prefix.Length == 0) ? archiveFile.Name : (prefix + "/" + archiveFile.Name));
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			CollectPathsRecursive(archiveDirectory, (prefix.Length == 0) ? archiveDirectory.Name : (prefix + "/" + archiveDirectory.Name), fileName, rpfHints, results);
		}
		files = dir.GetFiles();
		foreach (IArchiveFile f in files)
		{
			if (!(f is IArchiveBinaryFile archiveBinaryFile) || !f.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || (rpfHints.Length != 0 && !rpfHints.Any((string h) => f.Name.IndexOf(h, StringComparison.OrdinalIgnoreCase) >= 0)))
			{
				continue;
			}
			try
			{
				using Stream stream = archiveBinaryFile.GetStream();
				using IArchive archive = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				string prefix2 = ((prefix.Length == 0) ? f.Name : (prefix + "/" + f.Name));
				CollectPathsRecursive(archive.Root, prefix2, fileName, rpfHints, results);
			}
			catch
			{
			}
		}
	}

	public static bool TryReplaceNestedComponentFile(string patchRootDirectory, string componentName, string fileName, byte[] donorBytes)
	{
		return TryReplaceNestedComponentFiles(patchRootDirectory, componentName, (string p) => p.EndsWith(fileName, StringComparison.OrdinalIgnoreCase), donorBytes) > 0;
	}

	public static int TryReplaceNestedComponentFiles(string patchRootDirectory, string componentName, Func<string, bool> pathMatch, byte[] donorBytes)
	{
		string path = Path.Combine(patchRootDirectory, "component_map.json");
		if (!File.Exists(path))
		{
			return 0;
		}
		ResolvedComponentMap resolvedComponentMap;
		try
		{
			resolvedComponentMap = JsonSerializer.Deserialize<ResolvedComponentMap>(File.ReadAllText(path), new JsonSerializerOptions
			{
				PropertyNameCaseInsensitive = true
			});
		}
		catch
		{
			return 0;
		}
		if (resolvedComponentMap?.Components == null)
		{
			return 0;
		}
		if (!resolvedComponentMap.Components.TryGetValue(componentName, out ComponentInfo value) || value == null || !value.IsFound)
		{
			return 0;
		}
		if (value.InternalPaths == null)
		{
			return 0;
		}
		int num = 0;
		foreach (string internalPath in value.InternalPaths)
		{
			if (pathMatch(internalPath) && TrySplitPhysicalRpfPath(internalPath, out string parentRpfRelativePath, out string internalPathInRpf) && TryResolveParentRpf(patchRootDirectory, parentRpfRelativePath, out string parentRpfPhysicalPath) && File.Exists(parentRpfPhysicalPath))
			{
				try
				{
					ReplaceFileInsideArchive(parentRpfPhysicalPath, internalPathInRpf, donorBytes);
					num++;
				}
				catch (Exception)
				{
				}
			}
		}
		return num;
	}

	public static List<KeyValuePair<string, byte[]>> CollectTimecycleResets(string cleanArchivePath, string liveArchivePath)
	{
		List<KeyValuePair<string, byte[]>> list = new List<KeyValuePair<string, byte[]>>();
		using (IArchive archive = RageArchiveWrapper7.OpenRead(cleanArchivePath))
		{
			CollectPlain(archive.Root, "", list);
		}
		if (list.Count == 0)
		{
			return list;
		}
		List<KeyValuePair<string, byte[]>> list2 = new List<KeyValuePair<string, byte[]>>();
		using (IArchive archive2 = RageArchiveWrapper7.OpenRead(liveArchivePath))
		{
			foreach (KeyValuePair<string, byte[]> item in list)
			{
				string[] parts = item.Key.Split('/', StringSplitOptions.RemoveEmptyEntries);
				if (!TryExtractRecursive(archive2.Root, parts, 0, out byte[] bytes) || bytes == null || !bytes.AsSpan().SequenceEqual(item.Value))
				{
					list2.Add(item);
				}
			}
			return list2;
		}
		static void CollectPlain(IArchiveDirectory dir, string prefix, List<KeyValuePair<string, byte[]>> into)
		{
			IArchiveFile[] files = dir.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				string text = prefix + archiveFile.Name;
				if (!archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && ComponentScanner.IsTimecyclePath(text))
				{
					into.Add(new KeyValuePair<string, byte[]>(text, GetRealFileBytes(archiveFile)));
				}
			}
			IArchiveDirectory[] directories = dir.GetDirectories();
			foreach (IArchiveDirectory archiveDirectory in directories)
			{
				CollectPlain(archiveDirectory, prefix + archiveDirectory.Name + "/", into);
			}
		}
	}

	public static byte[]? TryExtractLiveFileBytes(string archivePath, string internalPath)
	{
		try
		{
			return TryExtractFile(archivePath, internalPath);
		}
		catch
		{
			return null;
		}
	}

	public static byte[]? ReadLiveFileBytes(string archivePath, string internalPath)
	{
		return TryExtractFile(archivePath, internalPath);
	}

	public static LiveEntry ProbeLiveEntry(string archivePath, string internalPath)
	{
		return ProbeLiveEntries(archivePath, new string[1] { internalPath })[internalPath];
	}

	public static Dictionary<string, LiveEntry> ProbeLiveEntries(string archivePath, IEnumerable<string> internalPaths)
	{
		Dictionary<string, LiveEntry> dictionary = new Dictionary<string, LiveEntry>(StringComparer.OrdinalIgnoreCase);
		List<string> list = internalPaths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		try
		{
			using IArchive archive = RageArchiveWrapper7.OpenRead(archivePath);
			foreach (string item in list)
			{
				string[] array = NormalizePath(item).Split(new char[1] { '/' }, StringSplitOptions.RemoveEmptyEntries);
				dictionary[item] = ((array.Length == 0) ? LiveEntry.Absent : ProbeRecursive(archive.Root, array, 0));
			}
		}
		catch
		{
			foreach (string item2 in list)
			{
				dictionary.TryAdd(item2, LiveEntry.Unreadable);
			}
		}
		return dictionary;
	}

	private static LiveEntry ProbeRecursive(IArchiveDirectory dir, string[] parts, int index)
	{
		string part = parts[index];
		if (index == parts.Length - 1)
		{
			if (!dir.GetFiles().Any((IArchiveFile f) => f.Name.Equals(part, StringComparison.OrdinalIgnoreCase)) && !dir.GetDirectories().Any((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase)))
			{
				return LiveEntry.Absent;
			}
			return LiveEntry.Present;
		}
		IArchiveDirectory archiveDirectory = dir.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			return ProbeRecursive(archiveDirectory, parts, index + 1);
		}
		if (!part.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(dir.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(part, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
		{
			return LiveEntry.Absent;
		}
		try
		{
			using Stream stream = archiveBinaryFile.GetStream();
			byte[] array = new byte[4];
			int num;
			int num2;
			for (num = 0; num < array.Length; num += num2)
			{
				num2 = stream.Read(array, num, array.Length - num);
				if (num2 <= 0)
				{
					break;
				}
			}
			if (num < array.Length || BitConverter.ToUInt32(array, 0) != 1380992567)
			{
				return LiveEntry.NotRpf7;
			}
			stream.Position = 0L;
			using IArchive archive = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
			return ProbeRecursive(archive.Root, parts, index + 1);
		}
		catch
		{
			return LiveEntry.Unreadable;
		}
	}

	public static bool ReplaceFilesInLiveArchive(string archivePath, IReadOnlyList<KeyValuePair<string, byte[]>> replacements, out int appliedCount, out List<string> skippedPaths, bool addMissingPlainPaths = false)
	{
		int applied = 0;
		List<string> skipped = new List<string>();
		try
		{
			return UnderLiveEditJournal(archivePath, () => ReplaceFilesInLiveArchiveCore(archivePath, replacements, out applied, out skipped, addMissingPlainPaths));
		}
		finally
		{
			appliedCount = applied;
			skippedPaths = skipped;
		}
	}

	public static bool ReplaceAndDeleteInLiveArchive(string archivePath, IReadOnlyList<KeyValuePair<string, byte[]>> replacements, IReadOnlyCollection<string> deletePlainPaths, out int appliedCount, out List<string> deletedPaths)
	{
		int applied = 0;
		List<string> deleted = new List<string>();
		bool result;
		try
		{
			result = UnderLiveEditJournal(archivePath, () => ReplaceFilesInLiveArchiveCore(archivePath, replacements, out applied, out List<string> _, addMissingPlainPaths: false, deletePlainPaths, deleted));
		}
		finally
		{
			appliedCount = applied;
		}
		deletedPaths = new List<string>();
		foreach (string item in deleted)
		{
			try
			{
				if (ReadLiveFileBytes(archivePath, item) == null)
				{
					deletedPaths.Add(item);
				}
			}
			catch
			{
			}
		}
		return result;
	}

	private static bool TryDeletePlainFile(IArchiveDirectory root, string path)
	{
		string[] parts = NormalizePath(path).Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length == 0 || parts.SkipLast(1).Any((string x) => x.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)))
		{
			return false;
		}
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			if (archiveDirectory == null)
			{
				break;
			}
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
		}
		IArchiveFile archiveFile = archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
		if (archiveFile == null)
		{
			return false;
		}
		archiveDirectory.DeleteFile(archiveFile);
		return true;
	}

	private static bool UnderLiveEditJournal(string archivePath, Func<bool> body)
	{
		RpfUndoLog rpfUndoLog = null;
		if (RpfUndoLog.ActiveFor(archivePath) == null && File.Exists(archivePath))
		{
			try
			{
				rpfUndoLog = RpfUndoLog.Begin(archivePath);
			}
			catch (Exception ex) when (!(ex is InvalidOperationException))
			{
				if (RpfUndoLog.HasPending(archivePath))
				{
					throw;
				}
				Console.WriteLine("[LiveBatch] журнал отката не начат (" + ex.Message + ") - пишу без него");
			}
		}
		if (rpfUndoLog == null)
		{
			return body();
		}
		bool result;
		try
		{
			result = body();
		}
		catch
		{
			rpfUndoLog.Dispose();
			throw;
		}
		rpfUndoLog.Commit();
		return result;
	}

	private static bool ReplaceFilesInLiveArchiveCore(string archivePath, IReadOnlyList<KeyValuePair<string, byte[]>> replacements, out int appliedCount, out List<string> skippedPaths, bool addMissingPlainPaths, IReadOnlyCollection<string>? deletePlainPaths = null, List<string>? deleted = null)
	{
		appliedCount = 0;
		skippedPaths = new List<string>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		using (IArchive archive = OpenLiveArchiveWithRetry(archivePath))
		{
			foreach (KeyValuePair<string, byte[]> replacement in replacements)
			{
				string[] array = NormalizePath(replacement.Key).Split('/');
				if (TryReplaceRecursive(archive.Root, array, 0, replacement.Value))
				{
					appliedCount++;
					AddTouchedContainers(hashSet, array);
					continue;
				}
				bool flag = !array.SkipLast(1).Any((string p) => p.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase));
				if (addMissingPlainPaths)
				{
					try
					{
						if (flag)
						{
							AddFileToOpenArchive(archive, replacement.Key, replacement.Value);
							goto IL_00f6;
						}
						if (!TryReplaceRecursive(archive.Root, array, 0, replacement.Value, allowCreate: true))
						{
							skippedPaths.Add(replacement.Key);
							continue;
						}
						AddTouchedContainers(hashSet, array);
						goto IL_00f6;
						IL_00f6:
						appliedCount++;
					}
					catch (Exception ex)
					{
						Console.WriteLine("[LiveBatch] add '" + replacement.Key + "' failed: " + ex.Message);
						goto IL_0124;
					}
					continue;
				}
				goto IL_0124;
				IL_0124:
				skippedPaths.Add(replacement.Key);
			}
			if (deletePlainPaths != null && deletePlainPaths.Count > 0 && deleted != null)
			{
				foreach (string deletePlainPath in deletePlainPaths)
				{
					if (TryDeletePlainFile(archive.Root, deletePlainPath))
					{
						deleted.Add(deletePlainPath);
					}
				}
			}
			if (appliedCount == 0 && (deleted == null || deleted.Count == 0))
			{
				return false;
			}
			archive.Flush();
		}
		AfterLiveFlushForTests?.Invoke(archivePath);
		return FixLiveArchiveChecksums(archivePath, hashSet);
	}

	internal static RageArchiveWrapper7 OpenLiveArchiveWithRetry(string archivePath, int attempts = 20, int delayMs = 300)
	{
		int num = 1;
		while (true)
		{
			try
			{
				RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(archivePath);
				if (!rageArchiveWrapper.OpenedReadOnly || num >= Math.Min(attempts, 3))
				{
					return rageArchiveWrapper;
				}
				rageArchiveWrapper.Dispose();
				Thread.Sleep(delayMs);
			}
			catch (IOException) when (num < attempts)
			{
				Thread.Sleep(delayMs);
			}
			catch (UnauthorizedAccessException) when (num < attempts)
			{
				Thread.Sleep(delayMs);
			}
			num++;
		}
	}

	private static void AddFileToPlainPath(string archivePath, string internalPath, byte[] bytes)
	{
		using IArchive archive = OpenLiveArchiveWithRetry(archivePath);
		AddFileToOpenArchive(archive, internalPath, bytes);
		archive.Flush();
	}

	private static void AddFileToOpenArchive(IArchive archive, string internalPath, byte[] bytes)
	{
		string[] parts = NormalizePath(internalPath).Split('/');
		IArchiveDirectory archiveDirectory = archive.Root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 == null)
			{
				archiveDirectory2 = archiveDirectory.CreateDirectory();
				archiveDirectory2.Name = parts[i];
			}
			archiveDirectory = archiveDirectory2;
		}
		string name = parts[^1];
		if (bytes.Length > 3 && bytes[0] == 82 && bytes[1] == 83 && bytes[2] == 67)
		{
			IArchiveResourceFile archiveResourceFile = archiveDirectory.CreateResourceFile();
			archiveResourceFile.Name = name;
			archiveResourceFile.Import(new MemoryStream(bytes));
			return;
		}
		IArchiveBinaryFile archiveBinaryFile = archiveDirectory.CreateBinaryFile();
		archiveBinaryFile.Name = name;
		archiveBinaryFile.Import(new MemoryStream(bytes));
		archiveBinaryFile.IsCompressed = false;
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.UncompressedSize = (uint)bytes.Length;
	}

	public static bool ReplaceFileInLiveArchive(string archivePath, string internalPath, byte[] bytes)
	{
		return UnderLiveEditJournal(archivePath, () => ReplaceFileInLiveArchiveCore(archivePath, internalPath, bytes));
	}

	private static bool ReplaceFileInLiveArchiveCore(string archivePath, string internalPath, byte[] bytes)
	{
		ReplaceFileInsideArchive(archivePath, internalPath, bytes);
		AfterLiveFlushForTests?.Invoke(archivePath);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		AddTouchedContainers(hashSet, NormalizePath(internalPath).Split('/'));
		return FixLiveArchiveChecksums(archivePath, hashSet);
	}

	public static bool FixLiveArchiveChecksums(string archivePath, IReadOnlyCollection<string> touchedNestedRpfNames)
	{
		try
		{
			string path = ArchiveFixer.ResolveExePath();
			if (!ArchiveFixer.CanFix())
			{
				Console.WriteLine("[LiveFix] нет ни ArchiveFix.exe, ни ключей для встроенной перешифровки - пропускаю checksum fix-up (архив остаётся как после RageLib).");
				return false;
			}
			string text = Path.Combine(Path.GetDirectoryName(path), "gtav_ng_encrypt_luts.dat");
			if (!File.Exists(text) || new FileInfo(text).Length < 10000000)
			{
				Console.WriteLine($"[LiveFix] gtav_ng_encrypt_luts.dat отсутствует/усечён ({(File.Exists(text) ? new FileInfo(text).Length : 0):N0} b) - пропускаю fix-up ДО force-OPEN.");
				return false;
			}
			bool flag = true;
			string text2 = Path.Combine(Path.GetTempPath(), "mg_livefix_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(text2);
			bool flag2;
			try
			{
				using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(archivePath))
				{
					if (touchedNestedRpfNames.Count > 0)
					{
						flag = FixNestedRpfsRecursive(rageArchiveWrapper.Root, touchedNestedRpfNames, text2);
					}
					rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
					rageArchiveWrapper.Flush();
				}
				flag2 = ArchiveFixer.Fix(archivePath);
				if (flag2 && IsOpenRootRpf(archivePath))
				{
					flag2 = false;
					Console.WriteLine("[LiveFix] root " + Path.GetFileName(archivePath) + ": ArchiveFix отчитался успехом, но корень ОСТАЛСЯ OPEN - считаем провалом.");
				}
				Console.WriteLine("[LiveFix] root " + Path.GetFileName(archivePath) + ": ArchiveFix " + (flag2 ? "OK (проверено по заголовку)" : "FAILED"));
			}
			finally
			{
				try
				{
					Directory.Delete(text2, recursive: true);
				}
				catch
				{
				}
			}
			return flag2 & flag;
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[LiveFix] checksum fix-up failed ({ex.GetType().Name}): {ex.Message} - архив остаётся как после RageLib flush.");
			return false;
		}
	}

	private static void AddTouchedContainers(HashSet<string> touched, string[] parts)
	{
		for (int i = 0; i < parts.Length - 1; i++)
		{
			if (parts[i].EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				touched.Add(string.Join('/', parts.Take(i + 1)));
			}
		}
	}

	private static bool FixNestedRpfsRecursive(IArchiveDirectory dir, IReadOnlyCollection<string> targetNames, string tempDir, string prefix = "")
	{
		bool result = true;
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile file in files)
		{
			if ((!targetNames.Contains(prefix + file.Name, StringComparer.OrdinalIgnoreCase) && !targetNames.Any((string t) => !t.Contains('/') && t.Equals(file.Name, StringComparison.OrdinalIgnoreCase))) || !(file is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			try
			{
				string text = Path.Combine(tempDir, file.Name);
				using (FileStream stream = new FileStream(text, FileMode.Create, FileAccess.Write))
				{
					archiveBinaryFile.Export(stream);
				}
				using (FileStream stream2 = new FileStream(text, FileMode.Open, FileAccess.ReadWrite))
				{
					using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream2, file.Name, leaveOpen: true);
					rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
					rageArchiveWrapper.Flush();
				}
				if (!ArchiveFixer.Fix(text))
				{
					Console.WriteLine("[LiveFix] nested " + file.Name + ": ArchiveFix FAILED - оставляю как есть");
					result = false;
					continue;
				}
				byte[] array = File.ReadAllBytes(text);
				using (MemoryStream stream3 = new MemoryStream(array))
				{
					archiveBinaryFile.Import(stream3);
				}
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.UncompressedSize = array.LongLength;
				Console.WriteLine($"[LiveFix] nested {file.Name}: fixed + reimported ({array.Length:N0} b)");
			}
			catch (Exception ex)
			{
				Console.WriteLine($"[LiveFix] nested {file.Name}: fix-up failed ({ex.GetType().Name}): {ex.Message}");
				result = false;
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			if (!FixNestedRpfsRecursive(archiveDirectory, targetNames, tempDir, prefix + archiveDirectory.Name + "/"))
			{
				result = false;
			}
		}
		return result;
	}

	public static bool NormalizeArchiveEncryptionToNG(string archivePath)
	{
		if (!IsOpenRootRpf(archivePath))
		{
			return true;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(archivePath);
			CollectOpenNestedRpfs(rageArchiveWrapper.Root, hashSet);
		}
		catch (Exception ex)
		{
			Console.WriteLine("[NormalizeNG] OPEN-root nested scan failed (" + ex.Message + ") - fixing root only");
		}
		Console.WriteLine("[NormalizeNG] OPEN root; nested OPEN=[" + string.Join(",", hashSet) + "] - normalizing to NG");
		return FixLiveArchiveChecksums(archivePath, hashSet);
	}

	public static bool IsOpenRootRpf(string archivePath)
	{
		try
		{
			using FileStream fileStream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read);
			byte[] array = new byte[16];
			if (fileStream.Read(array, 0, 16) < 16)
			{
				return false;
			}
			return BitConverter.ToUInt32(array, 0) == 1380992567 && BitConverter.ToUInt32(array, 12) == 1313165391;
		}
		catch
		{
			return false;
		}
	}

	private static void CollectOpenNestedRpfs(IArchiveDirectory dir, HashSet<string> open)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (!(archiveFile is IArchiveBinaryFile archiveBinaryFile) || !archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(archiveBinaryFile.GetStream(), archiveFile.Name);
				if (rageArchiveWrapper.archive_.Encryption == RageArchiveEncryption7.None)
				{
					open.Add(archiveFile.Name);
				}
			}
			catch (Exception ex)
			{
				Console.WriteLine("[NormalizeNG] probe nested " + archiveFile.Name + ": " + ex.Message);
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			CollectOpenNestedRpfs(directories[i], open);
		}
	}

	public static string? TryFindFirstRpfPath(string rootDir, string preferredFileName = "")
	{
		if (!Directory.Exists(rootDir))
		{
			return null;
		}
		try
		{
			string text = null;
			foreach (string item in Directory.EnumerateFiles(rootDir, "*.rpf", SearchOption.AllDirectories))
			{
				if (!string.IsNullOrEmpty(preferredFileName) && string.Equals(Path.GetFileName(item), preferredFileName, StringComparison.OrdinalIgnoreCase))
				{
					return item;
				}
				if (text == null)
				{
					text = item;
				}
			}
			return text;
		}
		catch
		{
			return null;
		}
	}

	public static byte[]? TryFindFileBytesInDir(string rootDir, string fileNameLower)
	{
		if (!Directory.Exists(rootDir))
		{
			return null;
		}
		try
		{
			foreach (string item in Directory.EnumerateFiles(rootDir, "*", SearchOption.AllDirectories))
			{
				if (string.Equals(Path.GetFileName(item), fileNameLower, StringComparison.OrdinalIgnoreCase))
				{
					return File.ReadAllBytes(item);
				}
			}
		}
		catch (Exception)
		{
		}
		try
		{
			foreach (string item2 in Directory.EnumerateFiles(rootDir, "*.rpf", SearchOption.AllDirectories))
			{
				byte[] array = TryExtractFromRpfRecursive(item2, fileNameLower);
				if (array != null)
				{
					return array;
				}
			}
		}
		catch (Exception)
		{
		}
		return null;
	}

	private static byte[]? TryExtractFromRpfRecursive(string archivePath, string targetFileLower)
	{
		try
		{
			using IArchive archive = RageArchiveWrapper7.OpenRead(archivePath);
			return TryExtractFromDirRecursive(archive.Root, targetFileLower);
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static byte[]? TryExtractFromDirRecursive(IArchiveDirectory dir, string targetFileLower)
	{
		IList<IArchiveFile> files;
		try
		{
			files = dir.GetFiles();
		}
		catch
		{
			return null;
		}
		foreach (IArchiveFile item in files)
		{
			if (string.Equals(item.Name, targetFileLower, StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					return GetRealFileBytes(item);
				}
				catch
				{
				}
			}
		}
		foreach (IArchiveFile item2 in files)
		{
			if (!item2.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(item2 is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			IArchive archive = null;
			try
			{
				using Stream stream = archiveBinaryFile.GetStream();
				archive = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				byte[] array = TryExtractFromDirRecursive(archive.Root, targetFileLower);
				if (array != null)
				{
					return array;
				}
			}
			catch
			{
			}
			finally
			{
				archive?.Dispose();
			}
		}
		try
		{
			IArchiveDirectory[] directories = dir.GetDirectories();
			for (int i = 0; i < directories.Length; i++)
			{
				byte[] array2 = TryExtractFromDirRecursive(directories[i], targetFileLower);
				if (array2 != null)
				{
					return array2;
				}
			}
		}
		catch
		{
		}
		return null;
	}

	public static byte[]? TryExtractFirstMatchingFileBytes(string archivePath, string canonicalFileName)
	{
		using IArchive archive = RageArchiveWrapper7.OpenRead(archivePath);
		return FindFirstMatchingRecursive(archive.Root, canonicalFileName);
	}

	private static byte[]? FindFirstMatchingRecursive(IArchiveDirectory currentDirectory, string canonicalFileName)
	{
		IList<IArchiveFile> files;
		try
		{
			files = currentDirectory.GetFiles();
		}
		catch
		{
			return null;
		}
		foreach (IArchiveFile item in files)
		{
			if (item.Name.Equals(canonicalFileName, StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					return GetRealFileBytes(item);
				}
				catch
				{
				}
			}
		}
		foreach (IArchiveFile item2 in files)
		{
			if (!item2.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(item2 is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			IArchive archive = null;
			try
			{
				archive = RageArchiveWrapper7.Open(archiveBinaryFile.GetStream(), archiveBinaryFile.Name, leaveOpen: true);
				byte[] array = FindFirstMatchingRecursive(archive.Root, canonicalFileName);
				if (array != null)
				{
					return array;
				}
			}
			catch
			{
			}
			finally
			{
				archive?.Dispose();
			}
		}
		IArchiveDirectory[] directories = currentDirectory.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			byte[] array2 = FindFirstMatchingRecursive(directories[i], canonicalFileName);
			if (array2 != null)
			{
				return array2;
			}
		}
		return null;
	}

	public static int ReplaceAllMatchingFilesInLiveArchive(string archivePath, string canonicalFileName, byte[] bytes, ISet<string>? deferFixAccumulator = null)
	{
		bool checksumOk;
		return ReplaceAllMatchingFilesInLiveArchive(archivePath, canonicalFileName, bytes, out checksumOk, deferFixAccumulator);
	}

	public static int ReplaceAllMatchingFilesInLiveArchive(string archivePath, string canonicalFileName, byte[] bytes, out bool checksumOk, ISet<string>? deferFixAccumulator = null)
	{
		checksumOk = true;
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		int num;
		using (IArchive archive = OpenLiveArchiveWithRetry(archivePath))
		{
			num = ReplaceAllMatchingRecursive(archive.Root, canonicalFileName, bytes, new List<IArchive>(), hashSet);
			if (num > 0)
			{
				archive.Flush();
			}
		}
		if (deferFixAccumulator != null)
		{
			foreach (string item in hashSet)
			{
				deferFixAccumulator.Add(item);
			}
			return num;
		}
		if (num > 0)
		{
			checksumOk = FixLiveArchiveChecksums(archivePath, hashSet);
		}
		return num;
	}

	private static int ReplaceAllMatchingRecursive(IArchiveDirectory currentDirectory, string canonicalFileName, byte[] bytes, List<IArchive> parentArchives, ISet<string>? touchedNestedRpfNames = null)
	{
		int num = 0;
		IList<IArchiveFile> files;
		try
		{
			files = currentDirectory.GetFiles();
		}
		catch
		{
			return 0;
		}
		foreach (IArchiveFile item in files)
		{
			bool flag = item.Name.Equals(canonicalFileName, StringComparison.OrdinalIgnoreCase);
			bool flag2 = item.Name.Length > canonicalFileName.Length && item.Name.EndsWith(canonicalFileName, StringComparison.OrdinalIgnoreCase) && !char.IsLetterOrDigit(item.Name[item.Name.Length - canonicalFileName.Length - 1]);
			if (flag | flag2)
			{
				if (item is IArchiveBinaryFile archiveBinaryFile)
				{
					archiveBinaryFile.Import(new MemoryStream(bytes));
					archiveBinaryFile.IsCompressed = false;
					archiveBinaryFile.IsEncrypted = false;
					archiveBinaryFile.UncompressedSize = (uint)bytes.Length;
					num++;
				}
				else if (item is IArchiveResourceFile archiveResourceFile)
				{
					archiveResourceFile.Import(new MemoryStream(bytes));
					num++;
				}
			}
			if (!item.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(item is IArchiveBinaryFile archiveBinaryFile2))
			{
				continue;
			}
			IArchive archive = null;
			try
			{
				archive = RageArchiveWrapper7.Open(archiveBinaryFile2.GetStream(), archiveBinaryFile2.Name, leaveOpen: true);
				List<IArchive> parentArchives2 = new List<IArchive>(parentArchives) { archive };
				int num2 = ReplaceAllMatchingRecursive(archive.Root, canonicalFileName, bytes, parentArchives2, touchedNestedRpfNames);
				if (num2 > 0)
				{
					archive.Flush();
					num += num2;
					touchedNestedRpfNames?.Add(archiveBinaryFile2.Name);
				}
			}
			catch
			{
			}
			finally
			{
				archive?.Dispose();
			}
		}
		IArchiveDirectory[] directories = currentDirectory.GetDirectories();
		foreach (IArchiveDirectory currentDirectory2 in directories)
		{
			num += ReplaceAllMatchingRecursive(currentDirectory2, canonicalFileName, bytes, parentArchives, touchedNestedRpfNames);
		}
		return num;
	}

	public static int ReplaceFilesByContentInLiveArchive(string archivePath, Func<string, bool> leafMatch, Func<byte[], bool> contentMatch, byte[] bytes, out bool checksumOk, out List<string> replacedPaths)
	{
		checksumOk = true;
		replacedPaths = new List<string>();
		HashSet<string> touchedNestedRpfNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		int num;
		using (IArchive archive = OpenLiveArchiveWithRetry(archivePath))
		{
			num = ReplaceByContentRecursive(archive.Root, "", leafMatch, contentMatch, bytes, touchedNestedRpfNames, replacedPaths);
			if (num > 0)
			{
				archive.Flush();
			}
		}
		if (num > 0)
		{
			checksumOk = FixLiveArchiveChecksums(archivePath, touchedNestedRpfNames);
		}
		return num;
	}

	public static List<string> FindLiveFilesByContent(string gtaRootPath, Func<string, bool> leafMatch, Func<byte[], bool> contentMatch)
	{
		try
		{
			return FindFilesByContentInLiveArchive(ResolveUpdateRpfPath(gtaRootPath), leafMatch, contentMatch);
		}
		catch
		{
			return new List<string>();
		}
	}

	public static List<string> FindFilesByContentInLiveArchive(string archivePath, Func<string, bool> leafMatch, Func<byte[], bool> contentMatch)
	{
		List<string> list = new List<string>();
		try
		{
			using IArchive archive = RageArchiveWrapper7.OpenRead(archivePath);
			ReplaceByContentRecursive(archive.Root, "", leafMatch, contentMatch, null, null, list);
		}
		catch
		{
		}
		return list;
	}

	private static int ReplaceByContentRecursive(IArchiveDirectory currentDirectory, string prefix, Func<string, bool> leafMatch, Func<byte[], bool> contentMatch, byte[]? replacement, ISet<string>? touchedNestedRpfNames, List<string> replacedPaths)
	{
		int num = 0;
		IList<IArchiveFile> files;
		try
		{
			files = currentDirectory.GetFiles();
		}
		catch
		{
			return 0;
		}
		foreach (IArchiveFile item2 in files)
		{
			if (!leafMatch(item2.Name))
			{
				continue;
			}
			byte[] realFileBytes;
			try
			{
				realFileBytes = GetRealFileBytes(item2);
			}
			catch
			{
				continue;
			}
			if (realFileBytes == null)
			{
				continue;
			}
			bool flag;
			try
			{
				flag = contentMatch(realFileBytes);
			}
			catch
			{
				continue;
			}
			if (!flag)
			{
				continue;
			}
			string item = ((prefix.Length == 0) ? item2.Name : (prefix + "/" + item2.Name));
			if (replacement == null)
			{
				replacedPaths.Add(item);
				num++;
				continue;
			}
			try
			{
				if (item2 is IArchiveBinaryFile archiveBinaryFile)
				{
					archiveBinaryFile.Import(new MemoryStream(replacement));
					archiveBinaryFile.IsCompressed = false;
					archiveBinaryFile.IsEncrypted = false;
					archiveBinaryFile.UncompressedSize = (uint)replacement.Length;
					goto IL_0102;
				}
				if (item2 is IArchiveResourceFile archiveResourceFile)
				{
					archiveResourceFile.Import(new MemoryStream(replacement));
					goto IL_0102;
				}
			}
			catch
			{
			}
			continue;
			IL_0102:
			replacedPaths.Add(item);
			num++;
		}
		foreach (IArchiveFile item3 in files)
		{
			if (!item3.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(item3 is IArchiveBinaryFile archiveBinaryFile2))
			{
				continue;
			}
			IArchive archive = null;
			try
			{
				archive = RageArchiveWrapper7.Open(archiveBinaryFile2.GetStream(), archiveBinaryFile2.Name, leaveOpen: true);
				string prefix2 = ((prefix.Length == 0) ? item3.Name : (prefix + "/" + item3.Name));
				int num2 = ReplaceByContentRecursive(archive.Root, prefix2, leafMatch, contentMatch, replacement, touchedNestedRpfNames, replacedPaths);
				if (num2 > 0)
				{
					if (replacement != null)
					{
						archive.Flush();
						touchedNestedRpfNames?.Add(archiveBinaryFile2.Name);
					}
					num += num2;
				}
			}
			catch
			{
			}
			finally
			{
				archive?.Dispose();
			}
		}
		IArchiveDirectory[] directories = currentDirectory.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			num += ReplaceByContentRecursive(archiveDirectory, (prefix.Length == 0) ? archiveDirectory.Name : (prefix + "/" + archiveDirectory.Name), leafMatch, contentMatch, replacement, touchedNestedRpfNames, replacedPaths);
		}
		return num;
	}

	private static IArchiveDirectory? NavigateDir(IArchiveDirectory root, params string[] segments)
	{
		IArchiveDirectory archiveDirectory = root;
		foreach (string value in segments)
		{
			IArchiveDirectory archiveDirectory2 = null;
			try
			{
				IArchiveDirectory[] directories = archiveDirectory.GetDirectories();
				foreach (IArchiveDirectory archiveDirectory3 in directories)
				{
					if (archiveDirectory3.Name.Equals(value, StringComparison.OrdinalIgnoreCase))
					{
						archiveDirectory2 = archiveDirectory3;
						break;
					}
				}
			}
			catch
			{
				return null;
			}
			if (archiveDirectory2 == null)
			{
				return null;
			}
			archiveDirectory = archiveDirectory2;
		}
		return archiveDirectory;
	}

	public static bool AudioSubtreeContainsFile(string archivePath, string fileName)
	{
		try
		{
			using IArchive archive = RageArchiveWrapper7.OpenRead(archivePath);
			IArchiveDirectory archiveDirectory = NavigateDir(archive.Root, "x64", "audio");
			return archiveDirectory != null && AudioContainsRecursive(archiveDirectory, fileName);
		}
		catch
		{
			return false;
		}
	}

	public static byte[]? ReadAudioFileFromArchive(string archivePath, string fileName)
	{
		try
		{
			using IArchive archive = RageArchiveWrapper7.OpenRead(archivePath);
			IArchiveDirectory archiveDirectory = NavigateDir(archive.Root, "x64", "audio");
			return (archiveDirectory == null) ? null : ReadAudioRecursive(archiveDirectory, fileName);
		}
		catch
		{
			return null;
		}
	}

	private static byte[]? ReadAudioRecursive(IArchiveDirectory dir, string fileName)
	{
		IList<IArchiveFile> files;
		try
		{
			files = dir.GetFiles();
		}
		catch
		{
			return null;
		}
		foreach (IArchiveFile item in files)
		{
			if (item.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					return GetRealFileBytes(item);
				}
				catch
				{
					return null;
				}
			}
		}
		foreach (IArchiveFile item2 in files)
		{
			if (!item2.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(item2 is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			IArchive archive = null;
			try
			{
				archive = RageArchiveWrapper7.Open(archiveBinaryFile.GetStream(), archiveBinaryFile.Name, leaveOpen: true);
				byte[] array = ReadAudioRecursive(archive.Root, fileName);
				if (array != null)
				{
					return array;
				}
			}
			catch
			{
			}
			finally
			{
				archive?.Dispose();
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			byte[] array2 = ReadAudioRecursive(directories[i], fileName);
			if (array2 != null)
			{
				return array2;
			}
		}
		return null;
	}

	private static bool AudioContainsRecursive(IArchiveDirectory dir, string fileName)
	{
		IList<IArchiveFile> files;
		try
		{
			files = dir.GetFiles();
		}
		catch
		{
			return false;
		}
		foreach (IArchiveFile item in files)
		{
			if (item.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		foreach (IArchiveFile item2 in files)
		{
			if (!item2.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(item2 is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			IArchive archive = null;
			try
			{
				archive = RageArchiveWrapper7.Open(archiveBinaryFile.GetStream(), archiveBinaryFile.Name, leaveOpen: true);
				if (AudioContainsRecursive(archive.Root, fileName))
				{
					return true;
				}
			}
			catch
			{
			}
			finally
			{
				archive?.Dispose();
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			if (AudioContainsRecursive(directories[i], fileName))
			{
				return true;
			}
		}
		return false;
	}

	public static int ReplaceAudioAwcInLiveArchive(string archivePath, string fileName, byte[] bytes, out byte[]? originalBytes, out bool checksumOk)
	{
		originalBytes = null;
		checksumOk = true;
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		byte[] captured = null;
		int num;
		using (IArchive archive = OpenLiveArchiveWithRetry(archivePath))
		{
			IArchiveDirectory archiveDirectory = NavigateDir(archive.Root, "x64", "audio");
			if (archiveDirectory == null)
			{
				return 0;
			}
			num = ReplaceAudioRecursive(archiveDirectory, fileName, bytes, hashSet, ref captured);
			if (num > 0)
			{
				archive.Flush();
			}
		}
		originalBytes = captured;
		if (num > 0)
		{
			checksumOk = FixLiveArchiveChecksums(archivePath, hashSet);
		}
		return num;
	}

	private static int ReplaceAudioRecursive(IArchiveDirectory dir, string fileName, byte[] bytes, ISet<string> touchedNested, ref byte[]? captured)
	{
		int num = 0;
		IList<IArchiveFile> files;
		try
		{
			files = dir.GetFiles();
		}
		catch
		{
			return 0;
		}
		foreach (IArchiveFile item in files)
		{
			if (!item.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			if (captured == null)
			{
				try
				{
					captured = GetRealFileBytes(item);
				}
				catch
				{
				}
			}
			if (item is IArchiveBinaryFile archiveBinaryFile)
			{
				archiveBinaryFile.Import(new MemoryStream(bytes));
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.UncompressedSize = (uint)bytes.Length;
				num++;
			}
			else if (item is IArchiveResourceFile archiveResourceFile)
			{
				archiveResourceFile.Import(new MemoryStream(bytes));
				num++;
			}
		}
		foreach (IArchiveFile item2 in files)
		{
			if (!item2.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(item2 is IArchiveBinaryFile archiveBinaryFile2))
			{
				continue;
			}
			IArchive archive = null;
			try
			{
				archive = RageArchiveWrapper7.Open(archiveBinaryFile2.GetStream(), archiveBinaryFile2.Name, leaveOpen: true);
				int num2 = ReplaceAudioRecursive(archive.Root, fileName, bytes, touchedNested, ref captured);
				if (num2 > 0)
				{
					archive.Flush();
					num += num2;
					touchedNested.Add(archiveBinaryFile2.Name);
				}
			}
			catch
			{
			}
			finally
			{
				archive?.Dispose();
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory dir2 in directories)
		{
			num += ReplaceAudioRecursive(dir2, fileName, bytes, touchedNested, ref captured);
		}
		return num;
	}

	private static void ReplaceFileInsideArchive(string archivePath, string internalPath, byte[] bytes)
	{
		using IArchive archive = OpenLiveArchiveWithRetry(archivePath);
		if (!TryReplaceRecursive(archive.Root, NormalizePath(internalPath).Split('/'), 0, bytes))
		{
			throw new FileNotFoundException($"Could not find internal file {internalPath} inside {archivePath}.");
		}
		archive.Flush();
	}

	private static bool TryReplaceRecursive(IArchiveDirectory currentDirectory, string[] parts, int index, byte[] bytes, bool allowCreate = false)
	{
		if (index >= parts.Length)
		{
			return false;
		}
		string currentPart = parts[index];
		if (index == parts.Length - 1)
		{
			IArchiveFile archiveFile = currentDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(currentPart, StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				if (!allowCreate)
				{
					return false;
				}
				if (bytes.Length > 3 && bytes[0] == 82 && bytes[1] == 83 && bytes[2] == 67)
				{
					IArchiveResourceFile archiveResourceFile = currentDirectory.CreateResourceFile();
					archiveResourceFile.Name = currentPart;
					archiveResourceFile.Import(new MemoryStream(bytes));
				}
				else
				{
					IArchiveBinaryFile archiveBinaryFile = currentDirectory.CreateBinaryFile();
					archiveBinaryFile.Name = currentPart;
					archiveBinaryFile.Import(new MemoryStream(bytes));
					archiveBinaryFile.IsCompressed = false;
					archiveBinaryFile.IsEncrypted = false;
					archiveBinaryFile.UncompressedSize = (uint)bytes.Length;
				}
				return true;
			}
			if (archiveFile is IArchiveBinaryFile archiveBinaryFile2)
			{
				archiveBinaryFile2.Import(new MemoryStream(bytes));
				archiveBinaryFile2.IsCompressed = false;
				archiveBinaryFile2.IsEncrypted = false;
				archiveBinaryFile2.UncompressedSize = (uint)bytes.Length;
				return true;
			}
			if (archiveFile is IArchiveResourceFile archiveResourceFile2)
			{
				archiveResourceFile2.Import(new MemoryStream(bytes));
				return true;
			}
			return false;
		}
		IArchiveDirectory archiveDirectory = currentDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(currentPart, StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			return TryReplaceRecursive(archiveDirectory, parts, index + 1, bytes, allowCreate);
		}
		if (currentDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(currentPart, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile3 && currentPart.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			using (Stream stream = archiveBinaryFile3.GetStream())
			{
				using IArchive archive = RageArchiveWrapper7.Open(stream, archiveBinaryFile3.Name, leaveOpen: true);
				bool flag = TryReplaceRecursive(archive.Root, parts, index + 1, bytes, allowCreate);
				if (flag)
				{
					archive.Flush();
				}
				return flag;
			}
		}
		return false;
	}

	internal static byte[] GetRealFileBytes(IArchiveFile file)
	{
		if (file is IArchiveBinaryFile archiveBinaryFile)
		{
			using MemoryStream memoryStream = new MemoryStream();
			archiveBinaryFile.Export(memoryStream);
			byte[] array = memoryStream.ToArray();
			if (archiveBinaryFile.IsEncrypted)
			{
				uint num = (uint)((int)GTA5Hash.CalculateHash(archiveBinaryFile.Name) + (int)archiveBinaryFile.UncompressedSize + 61) % 101u;
				array = GTA5Crypto.Decrypt(array, GTA5Constants.PC_NG_KEYS[num]);
			}
			if (archiveBinaryFile.IsCompressed)
			{
				using (DeflateStream deflateStream = new DeflateStream(new MemoryStream(array), CompressionMode.Decompress))
				{
					using MemoryStream memoryStream2 = new MemoryStream();
					deflateStream.CopyTo(memoryStream2);
					return memoryStream2.ToArray();
				}
			}
			return array;
		}
		using MemoryStream memoryStream3 = new MemoryStream();
		file.Export(memoryStream3);
		return memoryStream3.ToArray();
	}

	private static string? ResolvePhysicalPath(string patchRootDirectory, PatchAction action, string fallbackTargetPath)
	{
		if (SafePath.TryResolveInside(patchRootDirectory, action.SourcePath, out string fullPath, out string error) && File.Exists(fullPath))
		{
			return fullPath;
		}
		if (SafePath.TryResolveInside(Path.Combine(patchRootDirectory, "patch_files"), fallbackTargetPath, out string fullPath2, out error) && File.Exists(fullPath2))
		{
			return fullPath2;
		}
		return null;
	}

	private static bool TryResolveParentRpf(string patchRootDirectory, string parentRpfRelativePath, out string parentRpfPhysicalPath)
	{
		if (SafePath.TryResolveInside(Path.Combine(patchRootDirectory, "patch_files"), parentRpfRelativePath, out parentRpfPhysicalPath, out string error))
		{
			return true;
		}
		Console.WriteLine($"[PatchCustomizationSupport] component_map: путь «{parentRpfRelativePath}» ведёт мимо patch_files ({error}) - пропущен");
		parentRpfPhysicalPath = "";
		return false;
	}

	private static bool TrySplitPhysicalRpfPath(string targetPath, out string parentRpfRelativePath, out string internalPathInRpf)
	{
		string text = NormalizePath(targetPath);
		int num = text.IndexOf(".rpf/", StringComparison.OrdinalIgnoreCase);
		if (num < 0)
		{
			parentRpfRelativePath = "";
			internalPathInRpf = "";
			return false;
		}
		parentRpfRelativePath = text.Substring(0, num + 4);
		internalPathInRpf = text.Substring(num + 5);
		return !string.IsNullOrWhiteSpace(internalPathInRpf);
	}

	private static string CreateTempWorkspaceFile(string fileName, byte[] bytes)
	{
		string text = Path.Combine(Path.GetTempPath(), "MiamiGraphics.PatchWorkspace");
		Directory.CreateDirectory(text);
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(fileName);
		string extension = Path.GetExtension(fileName);
		string value = ComputeSha256(bytes).Substring(0, 8);
		string text2 = Path.Combine(text, $"{fileNameWithoutExtension}_{value}_{Guid.NewGuid():N}{extension}");
		File.WriteAllBytes(text2, bytes);
		return text2;
	}

	private static ActionType ResolveParentArchiveActionType(DiffManifest manifest, string parentRpfRelativePath)
	{
		PatchAction patchAction = manifest.Actions.FirstOrDefault((PatchAction a) => NormalizePath(a.TargetPath) == NormalizePath(parentRpfRelativePath));
		if (patchAction != null && patchAction.Type != ActionType.Delete)
		{
			return patchAction.Type;
		}
		return ActionType.Replace;
	}

	private static string NormalizePath(string path)
	{
		return path.Replace("\\", "/").TrimStart('/');
	}

	private static string ComputeSha256(byte[] data)
	{
		using SHA256 sHA = SHA256.Create();
		return BitConverter.ToString(sHA.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
	}
}
