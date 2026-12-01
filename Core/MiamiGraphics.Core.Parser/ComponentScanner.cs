using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Parser;

public class ComponentScanner
{
	public static readonly string[] SkyTexturePaths = new string[3] { "x64/textures/skydome.ytd", "x64/textures/graphics.ytd", "x64/textures/fxweather.ytd" };

	public ResolvedComponentMap BuildResolvedComponentMap(IArchiveDirectory moddedRoot, ContentXmlInfo contentInfo)
	{
		ResolvedComponentMap resolvedComponentMap = new ResolvedComponentMap();
		resolvedComponentMap.Components["minimap"] = ResolveComponent(moddedRoot, contentInfo, "minimap.gfx", new string[2] { "importable", "replaceable" }, new string[2] { "x64/patch/data/cdimages/scaleform_minimap.rpf", "x64/data/cdimages/scaleform_minimap.rpf" });
		resolvedComponentMap.Components["crosshair"] = ResolveComponent(moddedRoot, contentInfo, "hud_reticle.gfx", new string[2] { "importable", "replaceable" }, new string[2] { "x64/patch/data/cdimages/scaleform_generic.rpf", "x64/data/cdimages/scaleform_generic.rpf" }, null, "reticle");
		resolvedComponentMap.Components["tracers"] = ResolveTracersComponent(moddedRoot, contentInfo);
		resolvedComponentMap.Components["bloodfx"] = ResolveLooseFileComponent(moddedRoot, contentInfo, "bloodfx.dat", "common/data/effects/bloodfx.dat", new string[2] { "importable", "replaceable" });
		ComponentInfo componentInfo = FindTimecyclePaths(moddedRoot);
		if (componentInfo != null)
		{
			resolvedComponentMap.Components["timecycle"] = componentInfo;
		}
		return resolvedComponentMap;
	}

	public static bool IsSkyTexturePath(string path)
	{
		string text = path.Replace('\\', '/').TrimStart('/');
		string[] skyTexturePaths = SkyTexturePaths;
		foreach (string value in skyTexturePaths)
		{
			if (text.EndsWith(value, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	public static bool IsTimecyclePath(string p)
	{
		if (!p.Contains("common/data/timecycle/", StringComparison.OrdinalIgnoreCase) && !p.EndsWith("common/data/visualsettings.dat", StringComparison.OrdinalIgnoreCase) && !p.EndsWith("common/data/cloudkeyframes.xml", StringComparison.OrdinalIgnoreCase) && !p.EndsWith("common/data/clouds.xml", StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(p, "timecycle_mods_.*\\.xml$", RegexOptions.IgnoreCase) && (!p.Contains("weather/", StringComparison.OrdinalIgnoreCase) || !p.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) && (!p.Contains("clouds/", StringComparison.OrdinalIgnoreCase) || !p.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
		{
			return IsSkyTexturePath(p);
		}
		return true;
	}

	private ComponentInfo FindTimecyclePaths(IArchiveDirectory moddedRoot)
	{
		List<string> source = FindFilesByGroupRulesRecursive(moddedRoot, new Func<string, bool>[1] { IsTimecyclePath });
		source = (from x in source.Distinct(StringComparer.OrdinalIgnoreCase)
			orderby x
			select x).ToList();
		if (source.Any())
		{
			return new ComponentInfo
			{
				IsFound = true,
				SourceRpf = "common.rpf / direct",
				InternalPaths = source,
				Flags = new List<string> { "importable", "replaceable" }
			};
		}
		return null;
	}

	private ComponentInfo ResolveComponent(IArchiveDirectory root, ContentXmlInfo contentInfo, string targetFile, string[] flags, string[] fallbackRpfs, string[] additionalRelatedFiles = null, string relatedFilePattern = null)
	{
		ComponentInfo componentInfo = new ComponentInfo
		{
			Flags = flags.ToList()
		};
		string text = null;
		foreach (string customRpf in contentInfo.CustomRpfs)
		{
			if (CheckIfFileExistsInRpfRecursive(root, customRpf, targetFile, out string exactInternalPath))
			{
				text = customRpf + "/" + exactInternalPath;
				componentInfo.SourceRpf = customRpf;
				break;
			}
		}
		if (text == null)
		{
			foreach (string text2 in fallbackRpfs)
			{
				if (CheckIfFileExistsInRpfRecursive(root, text2, targetFile, out string exactInternalPath2))
				{
					text = text2 + "/" + exactInternalPath2;
					componentInfo.SourceRpf = text2;
					break;
				}
			}
		}
		if (text != null)
		{
			componentInfo.IsFound = true;
			componentInfo.InternalPaths.Add(text);
			if (additionalRelatedFiles != null || relatedFilePattern != null)
			{
				List<string> relatedFilesInRpfRecursive = GetRelatedFilesInRpfRecursive(root, componentInfo.SourceRpf, additionalRelatedFiles, relatedFilePattern);
				componentInfo.InternalPaths.AddRange(relatedFilesInRpfRecursive);
			}
			componentInfo.InternalPaths = (from x in componentInfo.InternalPaths.Distinct(StringComparer.OrdinalIgnoreCase)
				orderby x
				select x).ToList();
		}
		return componentInfo;
	}

	private ComponentInfo ResolveTracersComponent(IArchiveDirectory root, ContentXmlInfo contentInfo)
	{
		ComponentInfo componentInfo = new ComponentInfo
		{
			Flags = new List<string> { "importable", "replaceable" }
		};
		string[] array = new string[3] { "ptfx.rpf", "ptfx_hi.rpf", "ptfx_lo.rpf" };
		List<string> list = new List<string>();
		foreach (string customRpf in contentInfo.CustomRpfs)
		{
			string fileName = customRpf.Split('/').Last();
			if (array.Any((string n) => fileName.Equals(n, StringComparison.OrdinalIgnoreCase)))
			{
				list.Add(customRpf);
			}
		}
		string[] array2 = array;
		foreach (string text in array2)
		{
			list.Add("x64/patch/data/effects/" + text);
			list.Add("x64/data/effects/" + text);
		}
		string text2 = null;
		foreach (string item in list.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			if (CheckIfFileExistsInRpfRecursive(root, item, "core.ypt", out string exactInternalPath))
			{
				componentInfo.InternalPaths.Add(item + "/" + exactInternalPath);
				if (text2 == null)
				{
					text2 = item;
				}
			}
		}
		if (componentInfo.InternalPaths.Count > 0)
		{
			componentInfo.IsFound = true;
			componentInfo.SourceRpf = text2;
			componentInfo.InternalPaths = (from x in componentInfo.InternalPaths.Distinct(StringComparer.OrdinalIgnoreCase)
				orderby x
				select x).ToList();
		}
		return componentInfo;
	}

	private ComponentInfo ResolveLooseFileComponent(IArchiveDirectory root, ContentXmlInfo contentInfo, string targetFile, string defaultPath, string[] flags)
	{
		ComponentInfo componentInfo = new ComponentInfo
		{
			Flags = flags.ToList()
		};
		string path = contentInfo.AllFilesToEnable.FirstOrDefault((string text) => text.EndsWith(targetFile, StringComparison.OrdinalIgnoreCase));
		path = NormalizeLooseFilePath(path);
		if (path == null && FileExistsByPathRecursive(root, defaultPath))
		{
			path = defaultPath;
		}
		else if (path != null && !FileExistsByPathRecursive(root, path))
		{
			path = null;
		}
		if (path != null)
		{
			componentInfo.IsFound = true;
			componentInfo.SourceRpf = (path.StartsWith("update.rpf/", StringComparison.OrdinalIgnoreCase) ? "update.rpf" : "update.rpf / filesToEnable");
			componentInfo.InternalPaths.Add(path);
		}
		return componentInfo;
	}

	private string NormalizeLooseFilePath(string path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return null;
		}
		string text = path.Replace("\\", "/").Trim();
		if (text.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring("update:/".Length);
		}
		if (text.StartsWith("update.rpf/", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring("update.rpf/".Length);
		}
		return text.TrimStart('/');
	}

	private bool CheckIfFileExistsInRpfRecursive(IArchiveDirectory root, string rpfPath, string targetFile, out string exactInternalPath)
	{
		exactInternalPath = null;
		IArchive archive = OpenNestedArchiveByPath(root, rpfPath);
		if (archive == null)
		{
			return false;
		}
		using (archive)
		{
			exactInternalPath = FindFileInDirectoryRecursive(archive.Root, targetFile, "");
			return exactInternalPath != null;
		}
	}

	private string FindFileInDirectoryRecursive(IArchiveDirectory dir, string targetFileName, string currentPath)
	{
		IArchiveFile[] files = dir.GetFiles();
		IArchiveFile archiveFile = files.FirstOrDefault((IArchiveFile f) => f.Name.Equals(targetFileName, StringComparison.OrdinalIgnoreCase));
		if (archiveFile != null)
		{
			return currentPath + archiveFile.Name;
		}
		IArchiveFile archiveFile2 = files.FirstOrDefault((IArchiveFile f) =>
		{
			if (f.Name.Length <= targetFileName.Length)
			{
				return false;
			}
			return f.Name.EndsWith(targetFileName, StringComparison.OrdinalIgnoreCase) && !char.IsLetterOrDigit(f.Name[f.Name.Length - targetFileName.Length - 1]);
		});
		if (archiveFile2 != null)
		{
			return currentPath + archiveFile2.Name;
		}
		IArchiveFile[] array = files;
		foreach (IArchiveFile archiveFile3 in array)
		{
			if (!archiveFile3.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(archiveFile3 is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			try
			{
				using Stream stream = archiveBinaryFile.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				string text = FindFileInDirectoryRecursive(rageArchiveWrapper.Root, targetFileName, currentPath + archiveFile3.Name + "/");
				if (text != null)
				{
					return text;
				}
			}
			catch
			{
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			string text2 = FindFileInDirectoryRecursive(archiveDirectory, targetFileName, currentPath + archiveDirectory.Name + "/");
			if (text2 != null)
			{
				return text2;
			}
		}
		return null;
	}

	private List<string> GetRelatedFilesInRpfRecursive(IArchiveDirectory root, string rpfPath, string[] exactNames, string pattern)
	{
		List<string> list = new List<string>();
		IArchive archive = OpenNestedArchiveByPath(root, rpfPath);
		if (archive == null)
		{
			return list;
		}
		using (archive)
		{
			SearchRelatedFilesRecursive(archive.Root, exactNames, pattern, "", rpfPath, list);
		}
		return (from x in list.Distinct(StringComparer.OrdinalIgnoreCase)
			orderby x
			select x).ToList();
	}

	private void SearchRelatedFilesRecursive(IArchiveDirectory dir, string[] exactNames, string pattern, string internalPath, string basePath, List<string> results)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile file in files)
		{
			bool num = exactNames?.Any((string n) => n.Equals(file.Name, StringComparison.OrdinalIgnoreCase)) ?? false;
			bool flag = pattern != null && file.Name.IndexOf(pattern, StringComparison.OrdinalIgnoreCase) >= 0;
			if (num | flag)
			{
				results.Add(basePath + "/" + internalPath + file.Name);
			}
			if (!file.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(file is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			try
			{
				using Stream stream = archiveBinaryFile.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				SearchRelatedFilesRecursive(rageArchiveWrapper.Root, exactNames, pattern, internalPath + file.Name + "/", basePath, results);
			}
			catch
			{
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			SearchRelatedFilesRecursive(archiveDirectory, exactNames, pattern, internalPath + archiveDirectory.Name + "/", basePath, results);
		}
	}

	private List<string> FindFilesByGroupRulesRecursive(IArchiveDirectory dir, Func<string, bool>[] rules, string currentPath = "")
	{
		List<string> list = new List<string>();
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			string fullPath = currentPath + archiveFile.Name;
			if (rules.Any((Func<string, bool> rule) => rule(fullPath)))
			{
				list.Add(fullPath);
			}
			if (!archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(archiveFile is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			try
			{
				using Stream stream = archiveBinaryFile.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveFile.Name, leaveOpen: true);
				list.AddRange(FindFilesByGroupRulesRecursive(rageArchiveWrapper.Root, rules, fullPath + "/"));
			}
			catch
			{
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			list.AddRange(FindFilesByGroupRulesRecursive(archiveDirectory, rules, currentPath + archiveDirectory.Name + "/"));
		}
		return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	private bool FileExistsByPathRecursive(IArchiveDirectory root, string fullPath)
	{
		string[] array = fullPath.Split(new char[1] { '/' }, StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			return false;
		}
		return FileExistsByPathRecursive(root, array, 0);
	}

	private bool FileExistsByPathRecursive(IArchiveDirectory currentDir, string[] parts, int index)
	{
		if (index >= parts.Length)
		{
			return false;
		}
		string current = parts[index];
		if (index == parts.Length - 1)
		{
			return currentDir.GetFiles().Any((IArchiveFile f) => f.Name.Equals(current, StringComparison.OrdinalIgnoreCase));
		}
		IArchiveDirectory archiveDirectory = currentDir.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(current, StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			return FileExistsByPathRecursive(archiveDirectory, parts, index + 1);
		}
		if (currentDir.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(current, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile && current.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			try
			{
				using Stream stream = archiveBinaryFile.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				return FileExistsByPathRecursive(rageArchiveWrapper.Root, parts, index + 1);
			}
			catch
			{
				return false;
			}
		}
		return false;
	}

	private IArchive OpenNestedArchiveByPath(IArchiveDirectory root, string rpfPath)
	{
		string[] parts = rpfPath.Split(new char[1] { '/' }, StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = root;
		foreach (string part in parts.Take(parts.Length - 1))
		{
			archiveDirectory = archiveDirectory?.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		if (!(archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts.Last(), StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
		{
			return null;
		}
		try
		{
			return RageArchiveWrapper7.Open(archiveBinaryFile.GetStream(), archiveBinaryFile.Name, leaveOpen: true);
		}
		catch
		{
			return null;
		}
	}
}
