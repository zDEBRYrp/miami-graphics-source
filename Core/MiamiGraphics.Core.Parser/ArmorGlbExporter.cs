using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Services;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Parser;

public static class ArmorGlbExporter
{
	private sealed class ResourceCandidate
	{
		public string Path { get; set; }

		public IArchiveFile File { get; set; }
	}

	public const string ArmorGlbFileName = "armor.glb";

	private static readonly Regex YddNameRegex = new Regex("^task_\\d+_u\\.ydd$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex YddNumberRegex = new Regex("^task_(\\d+)_u\\.ydd$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static void Log(string s)
	{
	}

	public static string PickArmorYddPath(IEnumerable<string> yddPaths)
	{
		if (yddPaths == null)
		{
			return null;
		}
		string result = null;
		int num = int.MaxValue;
		foreach (string yddPath in yddPaths)
		{
			if (!string.IsNullOrEmpty(yddPath))
			{
				string fileName = Path.GetFileName(yddPath);
				string dirPart = GetDirPart(yddPath);
				string text = ((dirPart.Length == 0) ? "" : dirPart.Substring(dirPart.LastIndexOf('/') + 1));
				int num2 = ((!text.StartsWith("mp_m_freemode_01", StringComparison.OrdinalIgnoreCase)) ? ((!text.StartsWith("mp_f_freemode_01", StringComparison.OrdinalIgnoreCase)) ? 1 : 2) : 0);
				int num3 = ((!fileName.Equals("task_011_u.ydd", StringComparison.OrdinalIgnoreCase)) ? (YddNameRegex.IsMatch(fileName) ? 1 : 2) : 0);
				int num4 = num2 * 10 + num3;
				if (num4 < num)
				{
					num = num4;
					result = yddPath;
				}
			}
		}
		return result;
	}

	public static bool TryExportFromArmorArchive(IArchive armorArchive, string outputGlb, out string pickedYddPath)
	{
		pickedYddPath = null;
		if (armorArchive == null || string.IsNullOrEmpty(outputGlb))
		{
			return false;
		}
		List<ResourceCandidate> list = new List<ResourceCandidate>();
		List<ResourceCandidate> list2 = new List<ResourceCandidate>();
		CollectResourceCandidates(armorArchive.Root, "", list, list2);
		string pickedPath = PickArmorYddPath(list.Select((ResourceCandidate c) => c.Path));
		if (pickedPath == null)
		{
			Log("TryExportFromArmorArchive: ни одного YDD в архиве");
			return false;
		}
		ResourceCandidate resourceCandidate = list.First((ResourceCandidate c) => c.Path == pickedPath);
		pickedYddPath = resourceCandidate.Path;
		byte[] array;
		using (MemoryStream memoryStream = new MemoryStream())
		{
			resourceCandidate.File.Export(memoryStream);
			array = memoryStream.ToArray();
		}
		List<byte[]> list3 = ExtractMatchingYtdBytes(resourceCandidate, list2);
		Log($"TryExportFromArmorArchive: {resourceCandidate.Path} ({array.Length} bytes) + {list3.Count} YTD -> {outputGlb}");
		Directory.CreateDirectory(Path.GetDirectoryName(outputGlb) ?? ".");
		if (YddToGltfConverter.ConvertBytesAsync(array, list3, outputGlb).GetAwaiter().GetResult())
		{
			return File.Exists(outputGlb);
		}
		return false;
	}

	public static bool TryExportArmorGlb(string workDir, IArchiveDirectory moddedRoot, ResolvedComponentMap componentMap)
	{
		Log("start: workDir=" + workDir);
		if (componentMap == null)
		{
			Log("componentMap==null - пропускаем.");
			return false;
		}
		if (!componentMap.Components.TryGetValue("armor", out ComponentInfo value) || value == null || !value.IsFound)
		{
			Log("armor компонент в этом редуксе не найден - пропускаем.");
			return false;
		}
		string text = Path.Combine(workDir, "components", "armor");
		if (!Directory.Exists(text))
		{
			Directory.CreateDirectory(text);
		}
		byte[] array = null;
		List<byte[]> list = null;
		string value2 = null;
		string value3 = null;
		if (moddedRoot != null && value.InternalPaths != null)
		{
			foreach (string internalPath in value.InternalPaths)
			{
				Log("пробую внутри update.rpf: " + internalPath);
				if (!TryOpenNestedArchive(moddedRoot, internalPath, out IArchive archive) || archive == null)
				{
					Log("  не удалось открыть " + internalPath + " - пропускаю.");
					continue;
				}
				try
				{
					using (archive)
					{
						List<ResourceCandidate> list2 = new List<ResourceCandidate>();
						List<ResourceCandidate> list3 = new List<ResourceCandidate>();
						CollectResourceCandidates(archive.Root, "", list2, list3);
						Log($"  найдено YDD-кандидатов: {list2.Count}, YTD-кандидатов: {list3.Count}");
						foreach (ResourceCandidate item in list2.Take(20))
						{
							Log("    YDD - " + item.Path);
						}
						if (list2.Count > 20)
						{
							Log($"    ... ещё {list2.Count - 20}");
						}
						string pickedPath = PickArmorYddPath(list2.Select((ResourceCandidate c) => c.Path));
						ResourceCandidate resourceCandidate = ((pickedPath == null) ? null : list2.First((ResourceCandidate c) => (object)c.Path == pickedPath || c.Path == pickedPath));
						if (resourceCandidate != null)
						{
							using (MemoryStream memoryStream = new MemoryStream())
							{
								resourceCandidate.File.Export(memoryStream);
								array = memoryStream.ToArray();
								value2 = internalPath;
								value3 = resourceCandidate.Path;
								Log($"  выбран {resourceCandidate.Path} ({array.Length} bytes)");
								list = ExtractMatchingYtdBytes(resourceCandidate, list3);
								Log($"  собрано YTD-байтов для текстур: {list.Count}");
							}
							break;
						}
						Log("  ни одного YDD внутри " + internalPath + " не найдено");
					}
				}
				catch (Exception ex)
				{
					Log($"  ошибка обхода {internalPath}: {ex.GetType().Name}: {ex.Message}");
				}
			}
		}
		else
		{
			Log("moddedRoot==null или InternalPaths пуст - нечего извлекать.");
		}
		if (array == null)
		{
			Log("Ни в одном armor RPF YDD не найден - GLB не будет создан.");
			return false;
		}
		string text2 = Path.Combine(text, "armor.glb");
		Log($"Конвертирую {value3} ({array.Length / 1024} KB из {value2}) + {list?.Count ?? 0} YTD → {text2}");
		bool result;
		try
		{
			result = YddToGltfConverter.ConvertBytesAsync(array, list, text2).GetAwaiter().GetResult();
		}
		catch (Exception ex2)
		{
			Log("Конвертер бросил исключение: " + ex2.GetType().Name + ": " + ex2.Message);
			Log(ex2.StackTrace ?? "(нет stack trace)");
			return false;
		}
		if (!result)
		{
			Log("Конвертер вернул false - GLB не создан.");
			return false;
		}
		if (!File.Exists(text2))
		{
			Log("Конвертер вернул true, но файл " + text2 + " отсутствует - что-то странное.");
			return false;
		}
		Log($"OK: {new FileInfo(text2).Length / 1024} KB");
		return true;
	}

	private static List<byte[]> ExtractMatchingYtdBytes(ResourceCandidate ydd, List<ResourceCandidate> allYtd)
	{
		List<byte[]> list = new List<byte[]>();
		if (allYtd == null || allYtd.Count == 0)
		{
			return list;
		}
		string fileName = Path.GetFileName(ydd.Path);
		string dirPart = GetDirPart(ydd.Path);
		string text = null;
		Match match = YddNumberRegex.Match(fileName);
		if (match.Success)
		{
			text = match.Groups[1].Value;
		}
		Regex regex = ((text != null) ? new Regex("^task_diff_" + text + "_[a-z0-9]+_uni\\.ytd$", RegexOptions.IgnoreCase) : null);
		int num = 0;
		int num2 = 0;
		foreach (ResourceCandidate item in allYtd)
		{
			if (!StringComparer.OrdinalIgnoreCase.Equals(GetDirPart(item.Path), dirPart))
			{
				continue;
			}
			string fileName2 = Path.GetFileName(item.Path);
			if (!(regex?.IsMatch(fileName2) ?? fileName2.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)))
			{
				continue;
			}
			try
			{
				using MemoryStream memoryStream = new MemoryStream();
				item.File.Export(memoryStream);
				list.Add(memoryStream.ToArray());
				if (regex != null)
				{
					num++;
				}
				else
				{
					num2++;
				}
				Log($"    YTD матч: {item.Path} ({memoryStream.Length} bytes)");
			}
			catch (Exception ex)
			{
				Log($"    YTD {item.Path}: ошибка экспорта - {ex.GetType().Name}: {ex.Message}");
			}
		}
		if (num == 0 && regex != null && allYtd.Count > 0)
		{
			Log("    строгий pattern не дал YTD - fallback: все YTD из той же папки");
			foreach (ResourceCandidate item2 in allYtd)
			{
				if (!StringComparer.OrdinalIgnoreCase.Equals(GetDirPart(item2.Path), dirPart))
				{
					continue;
				}
				try
				{
					using MemoryStream memoryStream2 = new MemoryStream();
					item2.File.Export(memoryStream2);
					list.Add(memoryStream2.ToArray());
					Log($"    YTD fallback: {item2.Path} ({memoryStream2.Length} bytes)");
				}
				catch (Exception ex2)
				{
					Log($"    YTD {item2.Path}: ошибка экспорта - {ex2.GetType().Name}: {ex2.Message}");
				}
			}
		}
		return list;
	}

	private static string GetDirPart(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return "";
		}
		int num = path.LastIndexOf('/');
		if (num >= 0)
		{
			return path.Substring(0, num);
		}
		return "";
	}

	private static bool TryOpenNestedArchive(IArchiveDirectory root, string rpfInternalPath, out IArchive archive)
	{
		archive = null;
		if (string.IsNullOrWhiteSpace(rpfInternalPath))
		{
			return false;
		}
		string[] parts = rpfInternalPath.Split(new char[2] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length == 0)
		{
			return false;
		}
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			archiveDirectory = archiveDirectory?.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return false;
			}
		}
		if (!(archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[parts.Length - 1], StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
		{
			return false;
		}
		try
		{
			Stream stream = archiveBinaryFile.GetStream();
			archive = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static void CollectResourceCandidates(IArchiveDirectory dir, string prefix, List<ResourceCandidate> ydd, List<ResourceCandidate> ytd)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			string text = (string.IsNullOrEmpty(prefix) ? archiveFile.Name : (prefix + "/" + archiveFile.Name));
			if (archiveFile.Name.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase))
			{
				ydd.Add(new ResourceCandidate
				{
					Path = text,
					File = archiveFile
				});
			}
			else if (archiveFile.Name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
			{
				ytd.Add(new ResourceCandidate
				{
					Path = text,
					File = archiveFile
				});
			}
			if (!archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(archiveFile is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			try
			{
				using Stream stream = archiveBinaryFile.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				CollectResourceCandidates(rageArchiveWrapper.Root, text, ydd, ytd);
			}
			catch (Exception ex)
			{
				Log($"  nested RPF {text} не открылся: {ex.GetType().Name}: {ex.Message}");
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			string prefix2 = (string.IsNullOrEmpty(prefix) ? archiveDirectory.Name : (prefix + "/" + archiveDirectory.Name));
			CollectResourceCandidates(archiveDirectory, prefix2, ydd, ytd);
		}
	}
}
