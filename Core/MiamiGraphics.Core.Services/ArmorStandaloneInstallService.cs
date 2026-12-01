using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Services;

public sealed class ArmorStandaloneInstallService
{
	public sealed class InstallResult
	{
		public bool Success { get; init; }

		public string ErrorMessage { get; init; } = "";

		public string WorkDir { get; init; } = "";
	}

	private readonly BackupService _backupService;

	public const string CanonicalArmorRpfPath = "miamigraphics/miami_graphics_armor.rpf";

	private const string ArmorComponentPrefix = "task";

	private static readonly Regex DrawableRx = new Regex("^([a-z]+)_(\\d{3})_([a-z])\\.ydd$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex TextureRx = new Regex("^([a-z]+)_diff_(\\d{3})_", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public ArmorStandaloneInstallService(BackupService backupService)
	{
		_backupService = backupService;
	}

	public async Task<InstallResult> InstallAsync(string gtaRoot, string donorPatchRoot, Action<string, int> progress = null, CancellationToken ct = default(CancellationToken), bool restoreFromClean = true)
	{
		string updateRpf = Path.Combine(gtaRoot, "update", "update.rpf");
		if (!File.Exists(updateRpf))
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = Loc.T("error.updateRpfNotFound"),
				WorkDir = ""
			};
		}
		if (restoreFromClean)
		{
			progress?.Invoke("preparing", 5);
			try
			{
				if (!(await _backupService.RestoreFromCleanAsync(gtaRoot, ct)))
				{
					return new InstallResult
					{
						Success = false,
						ErrorMessage = Loc.T("error.cleanUpdateRpfMissingLocally"),
						WorkDir = ""
					};
				}
			}
			catch (Exception ex)
			{
				return new InstallResult
				{
					Success = false,
					ErrorMessage = Loc.T("error.cleanUpdateRpfRestoreFailed", ("reason", ex.Message)),
					WorkDir = ""
				};
			}
		}
		else
		{
			progress?.Invoke("preparing", 5);
		}
		string workDir = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "armor_only_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
		Directory.CreateDirectory(workDir);
		string text = Path.Combine(workDir, "patch_files");
		Directory.CreateDirectory(text);
		progress?.Invoke("preparing", 15);
		string text2 = Path.Combine(text, "content.xml");
		try
		{
			ExtractContentXml(updateRpf, text2);
		}
		catch (Exception ex2)
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = Loc.T("error.contentXmlExtractFailed", ("reason", ex2.Message)),
				WorkDir = workDir
			};
		}
		if (!File.Exists(text2))
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = Loc.T("error.contentXmlNotAtRoot"),
				WorkDir = workDir
			};
		}
		List<string> list = DiscoverExistingArmorEntries(text2);
		List<string> list2 = new List<string> { "miamigraphics/miami_graphics_armor.rpf" };
		foreach (string item in list)
		{
			if (!list2.Contains(item, StringComparer.OrdinalIgnoreCase))
			{
				list2.Add(item);
			}
		}
		Console.WriteLine($"[ArmorStandalone] sweep: discovered {list.Count} existing armor entries → seed {list2.Count} for removal");
		DiffManifest diffManifest = new DiffManifest
		{
			ReduxName = "armor_standalone",
			ParsedAt = DateTime.Now,
			Actions = new List<PatchAction>()
		};
		ResolvedComponentMap resolvedComponentMap = new ResolvedComponentMap();
		resolvedComponentMap.Components["armor"] = new ComponentInfo
		{
			IsFound = true,
			SourceRpf = "miamigraphics/miami_graphics_armor.rpf",
			InternalPaths = list2,
			Flags = new List<string> { "transferable", "clearable" }
		};
		File.WriteAllText(Path.Combine(workDir, "component_map.json"), JsonSerializer.Serialize(resolvedComponentMap, new JsonSerializerOptions
		{
			WriteIndented = true
		}));
		try
		{
			CanonicalizeDonor(donorPatchRoot);
		}
		catch (Exception ex3)
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = Loc.T("error.donorCanonicalPathFailed", ("reason", ex3.Message)),
				WorkDir = workDir
			};
		}
		progress?.Invoke("applying", 30);
		ArmorTransferResult armorTransferResult = new ArmorTransferService().Transfer(new ArmorTransferRequest
		{
			RecipientPatchRoot = workDir,
			RecipientManifest = diffManifest,
			DonorPatchRoot = donorPatchRoot
		});
		if (!armorTransferResult.Success)
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = "ArmorTransfer: " + armorTransferResult.Message,
				WorkDir = workDir
			};
		}
		try
		{
			int num = ExpandArmorDrawables(text);
			if (num > 0)
			{
				Console.WriteLine($"[ArmorStandalone] model-fix: duplicated drawable(s) to {num} extra index(es)");
			}
		}
		catch (Exception ex4)
		{
			Console.WriteLine("[ArmorStandalone] model-fix skipped: " + ex4.GetType().Name + ": " + ex4.Message);
		}
		progress?.Invoke("applying", 50);
		try
		{
			byte[] array = File.ReadAllBytes(text2);
			diffManifest.Actions.Add(new PatchAction
			{
				Type = ActionType.Replace,
				TargetPath = "content.xml",
				SourcePath = "patch_files/content.xml",
				Size = array.LongLength,
				Sha256 = ComputeSha256(array),
				IsWholeReplaceNestedRpf = false
			});
		}
		catch (Exception ex5)
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = Loc.T("error.manifestAddContentXmlFailed", ("reason", ex5.Message)),
				WorkDir = workDir
			};
		}
		try
		{
			File.WriteAllText(Path.Combine(workDir, "manifest.json"), JsonSerializer.Serialize(diffManifest, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
		}
		catch (Exception ex6)
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = Loc.T("error.manifestJsonWriteFailed", ("reason", ex6.Message)),
				WorkDir = workDir
			};
		}
		progress?.Invoke("injecting", 65);
		try
		{
			RpfInjectEngine engine = new RpfInjectEngine(gtaRoot);
			if (!(await Task.Run(() => engine.InjectPatch(workDir), ct)))
			{
				return new InstallResult
				{
					Success = false,
					ErrorMessage = (string.IsNullOrWhiteSpace(engine.LastError) ? Loc.T("error.injectPatchReturnedFalse") : engine.LastError),
					WorkDir = workDir
				};
			}
		}
		catch (Exception ex7)
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = Loc.T("error.injectFailed", ("reason", ex7.GetType().Name + ": " + ex7.Message)),
				WorkDir = workDir
			};
		}
		progress?.Invoke("done", 100);
		return new InstallResult
		{
			Success = true,
			ErrorMessage = "",
			WorkDir = workDir
		};
	}

	public async Task<InstallResult> InstallClearAsync(string gtaRoot, Action<string, int> progress = null, CancellationToken ct = default(CancellationToken))
	{
		string text = Path.Combine(gtaRoot, "update", "update.rpf");
		if (!File.Exists(text))
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = Loc.T("error.updateRpfNotFound"),
				WorkDir = ""
			};
		}
		progress?.Invoke("preparing", 10);
		string workDir = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "armor_clear_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
		Directory.CreateDirectory(workDir);
		string text2 = Path.Combine(workDir, "patch_files");
		Directory.CreateDirectory(text2);
		progress?.Invoke("preparing", 20);
		string text3 = Path.Combine(text2, "content.xml");
		try
		{
			ExtractContentXml(text, text3);
		}
		catch (Exception ex)
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = Loc.T("error.contentXmlExtractFailed", ("reason", ex.Message)),
				WorkDir = workDir
			};
		}
		if (!File.Exists(text3))
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = Loc.T("error.contentXmlNotAtRoot"),
				WorkDir = workDir
			};
		}
		progress?.Invoke("preparing", 30);
		string text4 = Path.Combine(workDir, "synth_donor");
		string text5 = Path.Combine(text4, "components", "armor");
		Directory.CreateDirectory(text5);
		string text6 = Path.Combine(text5, "miamigraphics/miami_graphics_armor.rpf".Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(text6));
		try
		{
			CreateEmptyRpf7(text6);
		}
		catch (Exception ex2)
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = Loc.T("error.emptyArmorRpfFailed", ("reason", ex2.Message)),
				WorkDir = workDir
			};
		}
		ResolvedComponentMap resolvedComponentMap = new ResolvedComponentMap();
		resolvedComponentMap.Components["armor"] = new ComponentInfo
		{
			IsFound = true,
			SourceRpf = "miamigraphics/miami_graphics_armor.rpf",
			InternalPaths = new List<string> { "miamigraphics/miami_graphics_armor.rpf" },
			Flags = new List<string> { "transferable", "clearable" }
		};
		File.WriteAllText(Path.Combine(text4, "component_map.json"), JsonSerializer.Serialize(resolvedComponentMap, new JsonSerializerOptions
		{
			WriteIndented = true
		}));
		DiffManifest diffManifest = new DiffManifest
		{
			ReduxName = "armor_clear_overlay",
			ParsedAt = DateTime.Now,
			Actions = new List<PatchAction>()
		};
		List<string> list = DiscoverExistingArmorEntries(text3);
		List<string> list2 = new List<string> { "miamigraphics/miami_graphics_armor.rpf" };
		foreach (string item in list)
		{
			if (!list2.Contains(item, StringComparer.OrdinalIgnoreCase))
			{
				list2.Add(item);
			}
		}
		Console.WriteLine($"[ArmorClear] sweep: discovered {list.Count} existing armor entries → seed {list2.Count} for removal");
		ResolvedComponentMap resolvedComponentMap2 = new ResolvedComponentMap();
		resolvedComponentMap2.Components["armor"] = new ComponentInfo
		{
			IsFound = true,
			SourceRpf = "miamigraphics/miami_graphics_armor.rpf",
			InternalPaths = list2,
			Flags = new List<string> { "transferable", "clearable" }
		};
		File.WriteAllText(Path.Combine(workDir, "component_map.json"), JsonSerializer.Serialize(resolvedComponentMap2, new JsonSerializerOptions
		{
			WriteIndented = true
		}));
		progress?.Invoke("applying", 50);
		ArmorTransferResult armorTransferResult = new ArmorTransferService().Transfer(new ArmorTransferRequest
		{
			RecipientPatchRoot = workDir,
			RecipientManifest = diffManifest,
			DonorPatchRoot = text4
		});
		if (!armorTransferResult.Success)
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = "ArmorTransfer (clear): " + armorTransferResult.Message,
				WorkDir = workDir
			};
		}
		progress?.Invoke("applying", 60);
		try
		{
			byte[] array = File.ReadAllBytes(text3);
			diffManifest.Actions.Add(new PatchAction
			{
				Type = ActionType.Replace,
				TargetPath = "content.xml",
				SourcePath = "patch_files/content.xml",
				Size = array.LongLength,
				Sha256 = ComputeSha256(array),
				IsWholeReplaceNestedRpf = false
			});
		}
		catch (Exception ex3)
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = Loc.T("error.manifestAddContentXmlFailed", ("reason", ex3.Message)),
				WorkDir = workDir
			};
		}
		try
		{
			File.WriteAllText(Path.Combine(workDir, "manifest.json"), JsonSerializer.Serialize(diffManifest, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
		}
		catch (Exception ex4)
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = Loc.T("error.manifestJsonWriteFailed", ("reason", ex4.Message)),
				WorkDir = workDir
			};
		}
		progress?.Invoke("injecting", 75);
		try
		{
			RpfInjectEngine engine = new RpfInjectEngine(gtaRoot);
			if (!(await Task.Run(() => engine.InjectPatch(workDir), ct)))
			{
				return new InstallResult
				{
					Success = false,
					ErrorMessage = (string.IsNullOrWhiteSpace(engine.LastError) ? Loc.T("error.injectPatchClearReturnedFalse") : engine.LastError),
					WorkDir = workDir
				};
			}
		}
		catch (Exception ex5)
		{
			return new InstallResult
			{
				Success = false,
				ErrorMessage = Loc.T("error.injectClearFailed", ("reason", ex5.GetType().Name + ": " + ex5.Message)),
				WorkDir = workDir
			};
		}
		progress?.Invoke("done", 100);
		return new InstallResult
		{
			Success = true,
			ErrorMessage = "",
			WorkDir = workDir
		};
	}

	private static void ExtractContentXml(string updateRpfPath, string outputPath)
	{
		TailLayerScope tailLayerScope = TailLayerScope.For(updateRpfPath);
		if (tailLayerScope != null)
		{
			byte[] array = tailLayerScope.Read("content.xml");
			if (array != null)
			{
				File.WriteAllBytes(outputPath, array);
			}
			return;
		}
		using FileStream stream = File.Open(updateRpfPath, FileMode.Open, FileAccess.Read, FileShare.Read);
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, Path.GetFileName(updateRpfPath), leaveOpen: true);
		IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile == null)
		{
			return;
		}
		byte[] bytes;
		if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
		{
			using MemoryStream memoryStream = new MemoryStream();
			archiveBinaryFile.Export(memoryStream);
			byte[] array2 = memoryStream.ToArray();
			if (archiveBinaryFile.IsEncrypted)
			{
				uint num = (uint)((int)GTA5Hash.CalculateHash(archiveBinaryFile.Name) + (int)archiveBinaryFile.UncompressedSize + 61) % 101u;
				byte[][] pC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
				byte[] array3 = ((pC_NG_KEYS != null) ? pC_NG_KEYS[num] : null);
				if (array3 != null && array3.Length != 0)
				{
					array2 = GTA5Crypto.Decrypt(array2, array3);
				}
			}
			if (archiveBinaryFile.IsCompressed)
			{
				using DeflateStream deflateStream = new DeflateStream(new MemoryStream(array2), CompressionMode.Decompress);
				using MemoryStream memoryStream2 = new MemoryStream();
				deflateStream.CopyTo(memoryStream2);
				bytes = memoryStream2.ToArray();
			}
			else
			{
				bytes = array2;
			}
		}
		else
		{
			using MemoryStream memoryStream3 = new MemoryStream();
			archiveFile.Export(memoryStream3);
			bytes = memoryStream3.ToArray();
		}
		Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
		File.WriteAllBytes(outputPath, bytes);
	}

	private static string ComputeSha256(byte[] data)
	{
		using SHA256 sHA = SHA256.Create();
		return Convert.ToHexString(sHA.ComputeHash(data)).ToLowerInvariant();
	}

	private static List<string> DiscoverExistingArmorEntries(string contentXmlPath)
	{
		List<string> list = new List<string>();
		if (!File.Exists(contentXmlPath))
		{
			return list;
		}
		try
		{
			XElement xElement = ArmorTransferService.LoadXmlTolerant(contentXmlPath).Root?.Element("dataFiles");
			if (xElement == null)
			{
				return list;
			}
			foreach (XElement item in xElement.Elements("Item"))
			{
				string text = item.Element("filename")?.Value?.Trim() ?? "";
				if (!string.IsNullOrEmpty(text) && text.EndsWith("armor.rpf", StringComparison.OrdinalIgnoreCase))
				{
					string text2 = text;
					if (text2.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
					{
						text2 = text2.Substring("update:/".Length);
					}
					if (!list.Contains(text2, StringComparer.OrdinalIgnoreCase))
					{
						list.Add(text2);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[ArmorStandalone] DiscoverExistingArmorEntries failed: " + ex.Message);
		}
		return list;
	}

	private static void CreateEmptyRpf7(string targetPath)
	{
		if (File.Exists(targetPath))
		{
			File.Delete(targetPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Create(targetPath);
		rageArchiveWrapper.FileName = Path.GetFileName(targetPath);
		rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
		rageArchiveWrapper.Flush();
	}

	internal static bool ExpandsDrawables(string folderName)
	{
		return folderName.IndexOf("_apt01", StringComparison.OrdinalIgnoreCase) < 0;
	}

	internal static int ExpandArmorDrawables(string patchFilesDir)
	{
		string text = (Directory.Exists(patchFilesDir) ? Directory.EnumerateFiles(patchFilesDir, "*armor.rpf", SearchOption.AllDirectories).FirstOrDefault() : null);
		if (string.IsNullOrEmpty(text) || !File.Exists(text))
		{
			return 0;
		}
		string text2 = text + ".expand_tmp";
		if (File.Exists(text2))
		{
			File.Delete(text2);
		}
		int added = 0;
		using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text))
		{
			using RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Create(text2);
			ExpandDir(rageArchiveWrapper.Root, rageArchiveWrapper2.Root, ref added, "");
			rageArchiveWrapper2.FileName = Path.GetFileName(text);
			rageArchiveWrapper2.archive_.Encryption = RageArchiveEncryption7.None;
			rageArchiveWrapper2.Flush();
		}
		if (added > 0)
		{
			File.Delete(text);
			File.Move(text2, text);
		}
		else
		{
			try
			{
				File.Delete(text2);
			}
			catch
			{
			}
		}
		return added;
	}

	private static void ExpandDir(IArchiveDirectory src, IArchiveDirectory dst, ref int added, string folderName)
	{
		Dictionary<string, (byte[], string)> dictionary = new Dictionary<string, (byte[], string)>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, HashSet<string>> dictionary2 = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, HashSet<string>> dictionary3 = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
		IArchiveFile[] files = src.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (archiveFile is IArchiveResourceFile archiveResourceFile)
			{
				using MemoryStream memoryStream = new MemoryStream();
				archiveResourceFile.Export(memoryStream);
				byte[] array = memoryStream.ToArray();
				IArchiveResourceFile archiveResourceFile2 = dst.CreateResourceFile();
				archiveResourceFile2.Name = archiveFile.Name;
				archiveResourceFile2.Import(new MemoryStream(array));
				Match match = DrawableRx.Match(archiveFile.Name);
				if (match.Success)
				{
					string key = match.Groups[1].Value.ToLowerInvariant();
					if (!dictionary2.TryGetValue(key, out var value))
					{
						value = (dictionary2[key] = new HashSet<string>());
					}
					value.Add(match.Groups[2].Value);
					if (!dictionary.ContainsKey(key))
					{
						dictionary[key] = (array, match.Groups[3].Value);
					}
				}
				Match match2 = TextureRx.Match(archiveFile.Name);
				if (match2.Success)
				{
					string key2 = match2.Groups[1].Value.ToLowerInvariant();
					if (!dictionary3.TryGetValue(key2, out var value2))
					{
						value2 = (dictionary3[key2] = new HashSet<string>());
					}
					value2.Add(match2.Groups[2].Value);
				}
			}
			else if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
			{
				IArchiveBinaryFile archiveBinaryFile2 = dst.CreateBinaryFile();
				archiveBinaryFile2.Name = archiveFile.Name;
				using MemoryStream memoryStream2 = new MemoryStream();
				archiveBinaryFile.Export(memoryStream2);
				memoryStream2.Position = 0L;
				archiveBinaryFile2.Import(memoryStream2);
				archiveBinaryFile2.IsCompressed = archiveBinaryFile.IsCompressed;
				archiveBinaryFile2.IsEncrypted = archiveBinaryFile.IsEncrypted;
				archiveBinaryFile2.UncompressedSize = archiveBinaryFile.UncompressedSize;
			}
		}
		foreach (KeyValuePair<string, (byte[], string)> item in ExpandsDrawables(folderName) ? dictionary : new Dictionary<string, (byte[], string)>())
		{
			string key3 = item.Key;
			if (!key3.Equals("task", StringComparison.OrdinalIgnoreCase) || !dictionary3.TryGetValue(key3, out var value3))
			{
				continue;
			}
			dictionary2.TryGetValue(key3, out var value4);
			foreach (string item2 in value3)
			{
				if (value4 == null || !value4.Contains(item2))
				{
					IArchiveResourceFile archiveResourceFile3 = dst.CreateResourceFile();
					archiveResourceFile3.Name = $"{key3}_{item2}_{item.Value.Item2}.ydd";
					archiveResourceFile3.Import(new MemoryStream(item.Value.Item1));
					added++;
				}
			}
		}
		IArchiveDirectory[] directories = src.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			IArchiveDirectory archiveDirectory2 = dst.CreateDirectory();
			archiveDirectory2.Name = archiveDirectory.Name;
			ExpandDir(archiveDirectory, archiveDirectory2, ref added, archiveDirectory.Name);
		}
	}

	private static void CanonicalizeDonor(string donorPatchRoot)
	{
		string text = Path.Combine(donorPatchRoot, "component_map.json");
		if (!File.Exists(text))
		{
			throw new FileNotFoundException(Loc.T("error.donorComponentMapMissing"), text);
		}
		ResolvedComponentMap resolvedComponentMap = JsonSerializer.Deserialize<ResolvedComponentMap>(File.ReadAllText(text), new JsonSerializerOptions
		{
			PropertyNameCaseInsensitive = true
		});
		if (resolvedComponentMap?.Components == null || !resolvedComponentMap.Components.TryGetValue("armor", out ComponentInfo value) || value == null || !value.IsFound || value.InternalPaths.Count == 0)
		{
			throw new InvalidOperationException(Loc.T("error.donorNoArmorComponent"));
		}
		string text2 = Path.Combine(donorPatchRoot, "components", "armor");
		string text3 = Path.Combine(donorPatchRoot, "patch_files");
		string donorRoot = (Directory.Exists(text2) ? text2 : text3);
		string text4 = "miamigraphics/miami_graphics_armor.rpf";
		string text5 = Path.Combine(donorRoot, text4.Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(text5));
		bool flag = false;
		foreach (string internalPath in value.InternalPaths)
		{
			if (!SafePath.TryResolveInside(donorRoot, internalPath, out string fullPath, out string error))
			{
				Console.WriteLine($"[CanonicalizeDonor] WARN: путь донора '{internalPath}' отклонён ({error}) - пропуск.");
			}
			else if (!File.Exists(fullPath))
			{
				Console.WriteLine("[CanonicalizeDonor] WARN: исходный файл не найден: " + fullPath + " - пропуск.");
			}
			else if (string.Equals(Path.GetFullPath(fullPath), Path.GetFullPath(text5), StringComparison.OrdinalIgnoreCase))
			{
				flag = true;
			}
			else if (!flag)
			{
				RpfCheck rpfCheck = RpfEncryptionCheck.Inspect(fullPath);
				if (!RpfEncryptionCheck.WillSurviveRename(fullPath, "miami_graphics_armor.rpf"))
				{
					if (!RpfEncryptionCheck.TryConvertToOpen(fullPath, out string error2))
					{
						throw new InvalidOperationException(Loc.T("error.donorArmorNotConvertible", ("file", internalPath), ("reason", error2)));
					}
					Console.WriteLine($"[CanonicalizeDonor] {internalPath}: {rpfCheck.Declared} → OPEN (иначе имя ломает ключ)");
				}
				File.Move(fullPath, text5, overwrite: true);
				flag = true;
				Console.WriteLine("[CanonicalizeDonor] " + internalPath + " → " + text4);
				RpfCheck rpfCheck2 = RpfEncryptionCheck.Inspect(text5);
				if (!rpfCheck2.GameCanRead)
				{
					throw new InvalidOperationException(Loc.T("error.donorArmorUnreadable", ("file", text4), ("reason", rpfCheck2.Detail)));
				}
			}
			else
			{
				try
				{
					File.Delete(fullPath);
				}
				catch (Exception ex)
				{
					Console.WriteLine("[CanonicalizeDonor] не удалось удалить лишний файл " + fullPath + ": " + ex.Message);
				}
				Console.WriteLine("[CanonicalizeDonor] лишний armor-файл отброшен: " + internalPath);
			}
		}
		if (!flag && File.Exists(text5))
		{
			Console.WriteLine("[CanonicalizeDonor] броня уже под каноническим именем (" + text4 + ") - чиню опись после прерванного запуска.");
			flag = true;
		}
		if (!flag)
		{
			string baseDir = (string.Equals(Path.GetFullPath(donorRoot), Path.GetFullPath(text2), StringComparison.OrdinalIgnoreCase) ? text3 : text2);
			foreach (string item2 in value.InternalPaths.Concat(new string[1] { text4 }))
			{
				if (SafePath.TryResolveInside(baseDir, item2, out string fullPath2, out string _) && File.Exists(fullPath2))
				{
					Directory.CreateDirectory(Path.GetDirectoryName(text5));
					File.Move(fullPath2, text5, overwrite: true);
					Console.WriteLine("[CanonicalizeDonor] найдено во втором корне: " + fullPath2 + " → " + text4);
					flag = true;
					break;
				}
			}
		}
		if (!flag)
		{
			string item = string.Join(" | ", from p in value.InternalPaths.Concat(new string[1] { text4 })
				select Path.Combine(donorRoot, p.Replace('/', Path.DirectorySeparatorChar)));
			throw new FileNotFoundException(Loc.T("error.donorArmorRpfMissing") + " " + Loc.T("error.donorArmorRpfLookedIn", ("paths", item)), text);
		}
		value.SourceRpf = text4;
		value.InternalPaths = new List<string> { text4 };
		resolvedComponentMap.Components["armor"] = value;
		File.WriteAllText(text, JsonSerializer.Serialize(resolvedComponentMap, new JsonSerializerOptions
		{
			WriteIndented = true
		}));
	}
}
