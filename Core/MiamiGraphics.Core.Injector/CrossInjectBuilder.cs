using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Injector;

public class CrossInjectBuilder
{
	public static readonly string ResultBaseDir = WorkDirDefaults.ResultBaseDir;

	private readonly JsonSerializerOptions _jsonOptions = CreateJsonOptions();

	public ICollection<string>? ExcludeTimecycleModifiers { get; set; }

	public Func<string, byte[]?>? VanillaFileProvider { get; set; }

	public Func<string, bool>? TimecycleTargetFilter { get; set; }

	public IReadOnlyList<ReduxPatchInfo> GetAvailableReduxes()
	{
		if (!Directory.Exists(ResultBaseDir))
		{
			return Array.Empty<ReduxPatchInfo>();
		}
		List<ReduxPatchInfo> list = new List<ReduxPatchInfo>();
		string[] directories = Directory.GetDirectories(ResultBaseDir);
		foreach (string text in directories)
		{
			string fileName = Path.GetFileName(text);
			if (fileName.StartsWith("_", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text2 = Path.Combine(text, "manifest.json");
			if (!File.Exists(text2))
			{
				continue;
			}
			try
			{
				DiffManifest diffManifest = JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(text2), _jsonOptions);
				if (diffManifest != null)
				{
					string text3 = Path.Combine(text, "component_map.json");
					ResolvedComponentMap componentMap = (File.Exists(text3) ? JsonSerializer.Deserialize<ResolvedComponentMap>(File.ReadAllText(text3), _jsonOptions) : null);
					list.Add(new ReduxPatchInfo
					{
						FolderPath = text,
						FolderName = fileName,
						ReduxName = (string.IsNullOrWhiteSpace(diffManifest.ReduxName) ? fileName : diffManifest.ReduxName),
						ParsedAt = diffManifest.ParsedAt,
						ManifestPath = text2,
						ComponentMapPath = text3,
						ComponentMap = componentMap
					});
				}
			}
			catch (Exception ex)
			{
				Console.WriteLine("[CrossInject] Пропуск " + fileName + ": " + ex.Message);
			}
		}
		return list.OrderByDescending((ReduxPatchInfo x) => x.ParsedAt).ThenBy((ReduxPatchInfo x) => x.FolderName, StringComparer.OrdinalIgnoreCase).ToList();
	}

	public IReadOnlyList<ReduxPatchInfo> GetDonorCandidates(string baseReduxPath, string componentName)
	{
		return (from x in GetAvailableReduxes()
			where !x.FolderPath.Equals(baseReduxPath, StringComparison.OrdinalIgnoreCase)
			where HasComponent(x, componentName)
			select x).ToList();
	}

	public string CreateWorkingPatchCopy(string baseReduxPath)
	{
		return BuildCrossInjectedPatch(baseReduxPath, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
	}

	public string BuildCrossInjectedPatch(string baseReduxPath, IReadOnlyDictionary<string, string> donorSelections)
	{
		string text = Path.Combine(baseReduxPath, "manifest.json");
		string text2 = Path.Combine(baseReduxPath, "patch_files");
		if (!File.Exists(text))
		{
			throw new FileNotFoundException(Loc.T("error.baseReduxManifestMissing"), text);
		}
		if (!Directory.Exists(text2))
		{
			throw new DirectoryNotFoundException(Loc.T("error.baseReduxPatchFilesMissing", ("dir", text2)));
		}
		DiffManifest diffManifest = JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(text), _jsonOptions) ?? throw new InvalidOperationException(Loc.T("error.baseReduxManifestUnreadable"));
		ReduxPatchInfo reduxPatchInfo = GetAvailableReduxes().FirstOrDefault((ReduxPatchInfo x) => x.FolderPath.Equals(baseReduxPath, StringComparison.OrdinalIgnoreCase)) ?? CreatePatchInfoFromDirectory(baseReduxPath, diffManifest);
		string text3 = Path.Combine(Path.GetTempPath(), "MiamiGraphics.CrossInject", $"{Path.GetFileName(baseReduxPath)}_{DateTime.Now:yyyyMMdd_HHmmss}");
		string text4 = Path.Combine(text3, "patch_files");
		Directory.CreateDirectory(text3);
		CopyDirectory(text2, text4);
		foreach (KeyValuePair<string, string> donorSelection in donorSelections)
		{
			MergeComponent(diffManifest, text4, donorSelection.Key, donorSelection.Value, reduxPatchInfo);
		}
		diffManifest.TotalPatchSize = diffManifest.Actions.Where((PatchAction a) => a.Type != ActionType.Delete).Sum((PatchAction a) => a.Size);
		File.WriteAllText(Path.Combine(text3, "manifest.json"), JsonSerializer.Serialize(diffManifest, _jsonOptions));
		if (File.Exists(reduxPatchInfo.ComponentMapPath))
		{
			File.Copy(reduxPatchInfo.ComponentMapPath, Path.Combine(text3, "component_map.json"), overwrite: true);
		}
		string text5 = Path.Combine(baseReduxPath, "content_info.json");
		if (File.Exists(text5))
		{
			File.Copy(text5, Path.Combine(text3, "content_info.json"), overwrite: true);
		}
		File.Copy(text, Path.Combine(text3, "manifest.base.json"), overwrite: true);
		return text3;
	}

	public void AddFilesToMergedPatch(string mergedDir, IReadOnlyDictionary<string, byte[]> files)
	{
		if (files.Count == 0)
		{
			return;
		}
		string path = Path.Combine(mergedDir, "manifest.json");
		DiffManifest diffManifest = JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(path), _jsonOptions) ?? throw new InvalidOperationException(Loc.T("error.baseReduxManifestUnreadable"));
		string path2 = Path.Combine(mergedDir, "patch_files");
		foreach (var (path3, array2) in files)
		{
			string rel = NormalizePath(path3);
			string path4 = Path.Combine(path2, RpfDiffEngine.DiskSafePath(rel).Replace("/", "\\"));
			Directory.CreateDirectory(Path.GetDirectoryName(path4));
			File.WriteAllBytes(path4, array2);
			PatchAction patchAction = diffManifest.Actions.FirstOrDefault((PatchAction a) => NormalizePath(a.TargetPath) == rel);
			if (patchAction != null)
			{
				diffManifest.Actions.Remove(patchAction);
			}
			diffManifest.Actions.Add(new PatchAction
			{
				Type = ((patchAction != null && patchAction.Type == ActionType.Replace) ? ActionType.Replace : ActionType.Import),
				TargetPath = rel,
				SourcePath = "patch_files/" + RpfDiffEngine.DiskSafePath(rel),
				Size = array2.LongLength,
				Sha256 = ComputeSha256(array2),
				IsWholeReplaceNestedRpf = false
			});
		}
		diffManifest.TotalPatchSize = diffManifest.Actions.Where((PatchAction a) => a.Type != ActionType.Delete).Sum((PatchAction a) => a.Size);
		File.WriteAllText(path, JsonSerializer.Serialize(diffManifest, _jsonOptions));
	}

	public int ApplyModifierBlocks(string patchDir, IReadOnlyDictionary<string, string> blocks)
	{
		if (blocks.Count == 0)
		{
			return 0;
		}
		string path = Path.Combine(patchDir, "manifest.json");
		DiffManifest diffManifest = JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(path), _jsonOptions) ?? throw new InvalidOperationException(Loc.T("error.baseReduxManifestUnreadable"));
		string path2 = Path.Combine(patchDir, "patch_files");
		List<string> list = (from a in diffManifest.Actions
			where a.Type != ActionType.Delete
			select NormalizePath(a.TargetPath) into text2
			where text2.StartsWith("common/data/timecycle/", StringComparison.Ordinal) && TimecycleModsMerger.IsModsFile(Path.GetFileName(text2))
			select text2).Distinct(StringComparer.Ordinal).ToList();
		if (VanillaFileProvider != null)
		{
			for (int num = 1; num <= 4; num++)
			{
				string p = $"common/data/timecycle/timecycle_mods_{num}.xml";
				if (!list.Contains(p) && !diffManifest.Actions.Any((PatchAction a) => NormalizePath(a.TargetPath) == p))
				{
					list.Add(p);
				}
			}
		}
		int num2 = 0;
		foreach (string rel in list)
		{
			string path3 = Path.Combine(path2, RpfDiffEngine.DiskSafePath(rel).Replace("/", "\\"));
			bool flag = false;
			if (!File.Exists(path3))
			{
				byte[] array = VanillaFileProvider?.Invoke(rel);
				if (array == null)
				{
					continue;
				}
				Directory.CreateDirectory(Path.GetDirectoryName(path3));
				File.WriteAllBytes(path3, array);
				flag = true;
			}
			string text = TimecycleModsMerger.MergeModsXml(TimecycleModsMerger.ReadAllTextPreserving(path3, out var hadBom), blocks, out int replacedCount, out string error);
			if (text == null)
			{
				if (flag)
				{
					try
					{
						File.Delete(path3);
					}
					catch
					{
					}
				}
				if (error != null)
				{
					Console.WriteLine($"[CrossInject][modifiers] '{rel}' - подстановка отменена ({error}).");
				}
				continue;
			}
			TimecycleModsMerger.WriteAllTextPreserving(path3, text, hadBom);
			num2 += replacedCount;
			Console.WriteLine($"[CrossInject][modifiers] '{rel}' - заменено блоков: {replacedCount}{(flag ? " (ванильный файл)" : "")}.");
			byte[] array2 = File.ReadAllBytes(path3);
			PatchAction patchAction = diffManifest.Actions.FirstOrDefault((PatchAction a) => NormalizePath(a.TargetPath) == rel);
			if (patchAction != null)
			{
				diffManifest.Actions.Remove(patchAction);
			}
			diffManifest.Actions.Add(new PatchAction
			{
				Type = ((patchAction == null || patchAction.Type != ActionType.Import) ? ActionType.Replace : ActionType.Import),
				TargetPath = rel,
				SourcePath = "patch_files/" + RpfDiffEngine.DiskSafePath(rel),
				Size = array2.LongLength,
				Sha256 = ComputeSha256(array2),
				IsWholeReplaceNestedRpf = false
			});
		}
		diffManifest.TotalPatchSize = diffManifest.Actions.Where((PatchAction a) => a.Type != ActionType.Delete).Sum((PatchAction a) => a.Size);
		File.WriteAllText(path, JsonSerializer.Serialize(diffManifest, _jsonOptions));
		return num2;
	}

	private void MergeComponent(DiffManifest manifest, string mergedPatchDir, string componentName, string donorReduxPath, ReduxPatchInfo baseRedux)
	{
		ReduxPatchInfo reduxPatchInfo = GetAvailableReduxes().FirstOrDefault((ReduxPatchInfo x) => x.FolderPath.Equals(donorReduxPath, StringComparison.OrdinalIgnoreCase)) ?? CreatePatchInfoFromDonorPath(donorReduxPath);
		if (reduxPatchInfo.ComponentMap?.Components == null || !reduxPatchInfo.ComponentMap.Components.TryGetValue(componentName, out ComponentInfo value) || value == null || !value.IsFound)
		{
			throw new InvalidOperationException(Loc.T("error.donorComponentUnavailable", ("donor", reduxPatchInfo.FolderName), ("component", componentName)));
		}
		string text = Path.Combine(donorReduxPath, "components", componentName);
		if (!Directory.Exists(text))
		{
			throw new DirectoryNotFoundException(Loc.T("error.donorComponentDirMissing", ("dir", text)));
		}
		ILookup<string, string> donorFilesByName = Directory.GetFiles(text, "*", SearchOption.AllDirectories).ToLookup((string path) => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);
		List<string> targetPaths = GetTargetPaths(baseRedux, componentName, value);
		bool flag = componentName.Equals("timecycle", StringComparison.OrdinalIgnoreCase);
		Dictionary<string, string> dictionary = (flag ? TimecycleModsMerger.CollectDonorModifierBlocks(text) : null);
		if (dictionary != null)
		{
			ICollection<string> excludeTimecycleModifiers = ExcludeTimecycleModifiers;
			if (excludeTimecycleModifiers != null && excludeTimecycleModifiers.Count > 0)
			{
				foreach (string item in excludeTimecycleModifiers)
				{
					dictionary.Remove(item);
				}
			}
		}
		foreach (string item2 in targetPaths)
		{
			string fileName = Path.GetFileName(item2.Replace('/', '\\'));
			if (flag)
			{
				Func<string, bool> timecycleTargetFilter = TimecycleTargetFilter;
				if (timecycleTargetFilter != null && !timecycleTargetFilter(NormalizePath(item2)))
				{
					Console.WriteLine("[CrossInject][timecycle] SKIP '" + fileName + "' - эту часть таймцикла донора не брали.");
					continue;
				}
			}
			if (flag && TimecycleModsMerger.IsModsFile(fileName))
			{
				MergeTimecycleModsFile(manifest, mergedPatchDir, item2, fileName, dictionary);
				continue;
			}
			string text2 = ResolveDonorFilePath(text, donorFilesByName, value, item2, fileName);
			if (text2 == null)
			{
				Console.WriteLine($"[CrossInject] SKIP '{fileName}' - донор не предоставляет этот файл (target='{item2}'). Оставляю файл базового редукса.");
				continue;
			}
			string patchRelativePath = NormalizePath(item2);
			PatchAction patchAction = manifest.Actions.FirstOrDefault((PatchAction a) => NormalizePath(a.TargetPath) == patchRelativePath);
			if (TryResolvePhysicalParentRpf(mergedPatchDir, patchRelativePath, out string parentRpfPhysicalPath, out string internalPathInRpf))
			{
				ReplaceFileInsideArchive(parentRpfPhysicalPath, internalPathInRpf, File.ReadAllBytes(text2));
				if (patchAction != null)
				{
					manifest.Actions.Remove(patchAction);
				}
				continue;
			}
			string text3 = Path.Combine(mergedPatchDir, RpfDiffEngine.DiskSafePath(patchRelativePath).Replace("/", "\\"));
			string directoryName = Path.GetDirectoryName(text3);
			if (!string.IsNullOrWhiteSpace(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			File.Copy(text2, text3, overwrite: true);
			byte[] array = File.ReadAllBytes(text3);
			if (patchAction != null)
			{
				manifest.Actions.Remove(patchAction);
			}
			bool flag2 = patchAction == null && VanillaFileProvider != null;
			manifest.Actions.Add(new PatchAction
			{
				Type = ((!((patchAction != null && patchAction.Type == ActionType.Import) | flag2)) ? ActionType.Replace : ActionType.Import),
				TargetPath = patchRelativePath,
				SourcePath = "patch_files/" + RpfDiffEngine.DiskSafePath(patchRelativePath),
				Size = array.LongLength,
				Sha256 = ComputeSha256(array),
				IsWholeReplaceNestedRpf = false
			});
		}
	}

	private void MergeTimecycleModsFile(DiffManifest manifest, string mergedPatchDir, string targetPath, string fileName, IReadOnlyDictionary<string, string> donorModifierBlocks)
	{
		string patchRelativePath = NormalizePath(targetPath);
		string path = Path.Combine(mergedPatchDir, RpfDiffEngine.DiskSafePath(patchRelativePath).Replace("/", "\\"));
		bool flag = false;
		if (!File.Exists(path))
		{
			byte[] array = VanillaFileProvider?.Invoke(patchRelativePath);
			if (array == null)
			{
				Console.WriteLine("[CrossInject][timecycle] SKIP '" + fileName + "' - базовый редукс не заменяет этот файл, ванильная таблица сохранена.");
				return;
			}
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllBytes(path, array);
			flag = true;
		}
		string text = TimecycleModsMerger.MergeModsXml(TimecycleModsMerger.ReadAllTextPreserving(path, out var hadBom), donorModifierBlocks, out int replacedCount, out string error);
		if (text == null)
		{
			if (flag)
			{
				try
				{
					File.Delete(path);
				}
				catch
				{
				}
			}
			Console.WriteLine((error == null) ? ("[CrossInject][timecycle] '" + fileName + "' - у донора нет одноимённых модификаторов, файл базы оставлен как есть.") : $"[CrossInject][timecycle] '{fileName}' - merge отменён ({error}), файл базы оставлен как есть.");
			return;
		}
		TimecycleModsMerger.WriteAllTextPreserving(path, text, hadBom);
		Console.WriteLine($"[CrossInject][timecycle] '{fileName}' - перенесены значения {replacedCount} одноимённых модификаторов, таблица имён базы сохранена.");
		byte[] array2 = File.ReadAllBytes(path);
		PatchAction patchAction = manifest.Actions.FirstOrDefault((PatchAction a) => NormalizePath(a.TargetPath) == patchRelativePath);
		if (patchAction != null)
		{
			manifest.Actions.Remove(patchAction);
		}
		manifest.Actions.Add(new PatchAction
		{
			Type = ((patchAction == null || patchAction.Type != ActionType.Import) ? ActionType.Replace : ActionType.Import),
			TargetPath = patchRelativePath,
			SourcePath = "patch_files/" + RpfDiffEngine.DiskSafePath(patchRelativePath),
			Size = array2.LongLength,
			Sha256 = ComputeSha256(array2),
			IsWholeReplaceNestedRpf = false
		});
	}

	private static List<string> GetTargetPaths(ReduxPatchInfo baseRedux, string componentName, ComponentInfo donorComponent)
	{
		if (baseRedux.ComponentMap?.Components != null && baseRedux.ComponentMap.Components.TryGetValue(componentName, out ComponentInfo value) && value != null && value.IsFound && value.InternalPaths.Count > 0)
		{
			return value.InternalPaths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		}
		return donorComponent.InternalPaths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	private static string? ResolveDonorFilePath(string componentRoot, ILookup<string, string> donorFilesByName, ComponentInfo donorComponent, string targetPath, string fileName)
	{
		string text = donorFilesByName[fileName].FirstOrDefault();
		if (!string.IsNullOrWhiteSpace(text))
		{
			Console.WriteLine("[CrossInject][resolve] '" + fileName + "' → exact match: " + text);
			return text;
		}
		List<string> source = donorFilesByName.SelectMany((IGrouping<string, string> g) => g).ToList();
		string targetDir = GetNormalizedDir(targetPath);
		string text2 = source.FirstOrDefault((string p) =>
		{
			string fileName2 = Path.GetFileName(p);
			if (fileName2.Length <= fileName.Length)
			{
				return false;
			}
			if (!fileName2.EndsWith(fileName, StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			return !char.IsLetterOrDigit(fileName2[fileName2.Length - fileName.Length - 1]) && DirsSuffixCompatible(GetDonorRelativeDir(componentRoot, p), targetDir);
		});
		if (!string.IsNullOrWhiteSpace(text2))
		{
			Console.WriteLine("[CrossInject][resolve] '" + fileName + "' → suffix match: " + text2);
			return text2;
		}
		string text3 = donorComponent.InternalPaths.FirstOrDefault((string path) => Path.GetFileName(path.Replace('/', '\\')).Equals(fileName, StringComparison.OrdinalIgnoreCase));
		if (!string.IsNullOrWhiteSpace(text3))
		{
			if (!SafePath.TryResolveInside(componentRoot, text3, out string fullPath, out string error))
			{
				Console.WriteLine($"[CrossInject][resolve] '{fileName}': InternalPath '{text3}' отклонён ({error}) - пропуск.");
			}
			else if (File.Exists(fullPath))
			{
				Console.WriteLine("[CrossInject][resolve] '" + fileName + "' → InternalPath fallback: " + fullPath);
				return fullPath;
			}
		}
		string value = string.Join(", ", (from n in source.Select(Path.GetFileName)
			where !string.IsNullOrEmpty(n)
			select n).Cast<string>().Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase)
			.Take(20));
		string value2 = string.Join(", ", (donorComponent.InternalPaths ?? new List<string>()).Take(10));
		Console.WriteLine($"[CrossInject] WARN: файл '{fileName}' для подмены пути '{targetPath}' не найден у донора (componentRoot={componentRoot}). Файлы у донора: [{value}]. InternalPaths у донора: [{value2}]. Пропускаю - файл базового редукса остаётся.");
		return null;
	}

	private static bool HasComponent(ReduxPatchInfo redux, string componentName)
	{
		if (redux.ComponentMap?.Components == null)
		{
			return false;
		}
		if (redux.ComponentMap.Components.TryGetValue(componentName, out ComponentInfo value) && value != null && value.IsFound)
		{
			return value.InternalPaths.Count > 0;
		}
		return false;
	}

	private static string NormalizePath(string path)
	{
		return path.Replace("\\", "/").TrimStart('/').ToLowerInvariant();
	}

	private static string GetNormalizedDir(string path)
	{
		string text = NormalizePath(path);
		int num = text.LastIndexOf('/');
		if (num > 0)
		{
			return text.Substring(0, num);
		}
		return "";
	}

	private static string GetDonorRelativeDir(string componentRoot, string donorFilePath)
	{
		string text = Path.GetDirectoryName(donorFilePath) ?? "";
		string text2 = componentRoot.TrimEnd('\\', '/');
		if (text.StartsWith(text2, StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring(text2.Length);
		}
		return NormalizePath(text);
	}

	private static bool DirsSuffixCompatible(string donorDir, string targetDir)
	{
		if (donorDir.Length == 0)
		{
			return true;
		}
		if (targetDir.Length == 0)
		{
			return false;
		}
		if (string.Equals(donorDir, targetDir, StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (!targetDir.EndsWith("/" + donorDir, StringComparison.OrdinalIgnoreCase))
		{
			return donorDir.EndsWith("/" + targetDir, StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static string ComputeSha256(byte[] data)
	{
		using SHA256 sHA = SHA256.Create();
		return BitConverter.ToString(sHA.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
	}

	private static bool TryResolvePhysicalParentRpf(string mergedPatchDir, string patchRelativePath, out string parentRpfPhysicalPath, out string internalPathInRpf)
	{
		int num = patchRelativePath.IndexOf(".rpf/", StringComparison.OrdinalIgnoreCase);
		if (num < 0)
		{
			parentRpfPhysicalPath = "";
			internalPathInRpf = "";
			return false;
		}
		string targetPath = patchRelativePath.Substring(0, num + 4);
		internalPathInRpf = patchRelativePath.Substring(num + 5);
		parentRpfPhysicalPath = Path.Combine(mergedPatchDir, RpfDiffEngine.DiskSafePath(targetPath).Replace("/", "\\"));
		if (!string.IsNullOrWhiteSpace(internalPathInRpf))
		{
			return File.Exists(parentRpfPhysicalPath);
		}
		return false;
	}

	private static void ReplaceFileInsideArchive(string archivePath, string internalPath, byte[] bytes)
	{
		using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(archivePath))
		{
			if (!TryReplaceRecursive(rageArchiveWrapper.Root, NormalizePath(internalPath).Split('/'), 0, bytes))
			{
				throw new FileNotFoundException($"Could not find internal file {internalPath} inside {archivePath}.", archivePath);
			}
			rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
			rageArchiveWrapper.Flush();
		}
		ArchiveFixer.FixOrThrow(archivePath, Path.GetFileName(archivePath));
	}

	private static bool TryReplaceRecursive(IArchiveDirectory currentDirectory, string[] parts, int index, byte[] bytes)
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
				return false;
			}
			if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
			{
				archiveBinaryFile.Import(new MemoryStream(bytes));
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.UncompressedSize = (uint)bytes.Length;
				return true;
			}
			if (archiveFile is IArchiveResourceFile archiveResourceFile)
			{
				archiveResourceFile.Import(new MemoryStream(bytes));
				return true;
			}
			return false;
		}
		IArchiveDirectory archiveDirectory = currentDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(currentPart, StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			return TryReplaceRecursive(archiveDirectory, parts, index + 1, bytes);
		}
		if (currentDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(currentPart, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile2 && currentPart.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			string text = Path.Combine(Path.GetTempPath(), "mg_ci_nested_" + Guid.NewGuid().ToString("N"));
			string text2 = SafePath.ResolveLeafInside(text, archiveBinaryFile2.Name, Loc.T("misc.patchNestedRpfName"));
			Directory.CreateDirectory(text);
			try
			{
				using (Stream stream = archiveBinaryFile2.GetStream())
				{
					using FileStream destination = new FileStream(text2, FileMode.Create, FileAccess.ReadWrite);
					stream.CopyTo(destination);
				}
				using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text2))
				{
					if (!TryReplaceRecursive(rageArchiveWrapper.Root, parts, index + 1, bytes))
					{
						return false;
					}
					rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
					rageArchiveWrapper.Flush();
				}
				ArchiveFixer.FixOrThrow(text2, archiveBinaryFile2.Name);
				byte[] array = File.ReadAllBytes(text2);
				archiveBinaryFile2.Import(new MemoryStream(array));
				archiveBinaryFile2.IsCompressed = false;
				archiveBinaryFile2.IsEncrypted = false;
				archiveBinaryFile2.UncompressedSize = (uint)array.Length;
				return true;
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
		return false;
	}

	private static void CopyDirectory(string sourceDir, string destinationDir)
	{
		Directory.CreateDirectory(destinationDir);
		string[] directories = Directory.GetDirectories(sourceDir, "*", SearchOption.AllDirectories);
		foreach (string path in directories)
		{
			string relativePath = Path.GetRelativePath(sourceDir, path);
			Directory.CreateDirectory(Path.Combine(destinationDir, relativePath));
		}
		directories = Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories);
		foreach (string text in directories)
		{
			string relativePath2 = Path.GetRelativePath(sourceDir, text);
			string text2 = Path.Combine(destinationDir, relativePath2);
			string directoryName = Path.GetDirectoryName(text2);
			if (!string.IsNullOrWhiteSpace(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			File.Copy(text, text2, overwrite: true);
		}
	}

	private static JsonSerializerOptions CreateJsonOptions()
	{
		return new JsonSerializerOptions
		{
			PropertyNameCaseInsensitive = true,
			WriteIndented = true,
			Converters = { (JsonConverter)new JsonStringEnumConverter() }
		};
	}

	private ReduxPatchInfo CreatePatchInfoFromDirectory(string patchDirectory, DiffManifest manifest)
	{
		string text = Path.Combine(patchDirectory, "component_map.json");
		ResolvedComponentMap componentMap = (File.Exists(text) ? JsonSerializer.Deserialize<ResolvedComponentMap>(File.ReadAllText(text), _jsonOptions) : null);
		return new ReduxPatchInfo
		{
			FolderPath = patchDirectory,
			FolderName = Path.GetFileName(patchDirectory),
			ReduxName = (string.IsNullOrWhiteSpace(manifest.ReduxName) ? Path.GetFileName(patchDirectory) : manifest.ReduxName),
			ParsedAt = manifest.ParsedAt,
			ManifestPath = Path.Combine(patchDirectory, "manifest.json"),
			ComponentMapPath = text,
			ComponentMap = componentMap
		};
	}

	private ReduxPatchInfo CreatePatchInfoFromDonorPath(string donorReduxPath)
	{
		if (!Directory.Exists(donorReduxPath))
		{
			throw new DirectoryNotFoundException(Loc.T("error.donorReduxNotFound", ("path", donorReduxPath)));
		}
		string path = Path.Combine(donorReduxPath, "manifest.json");
		DiffManifest manifest = ((!File.Exists(path)) ? new DiffManifest
		{
			ReduxName = Path.GetFileName(donorReduxPath)
		} : (JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(path), _jsonOptions) ?? new DiffManifest()));
		return CreatePatchInfoFromDirectory(donorReduxPath, manifest);
	}
}
