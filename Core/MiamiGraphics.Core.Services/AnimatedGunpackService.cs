using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.Services.Fx;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class AnimatedGunpackService
{
	public sealed class BundleLayout
	{
		public string Root { get; init; } = string.Empty;

		public List<string> Files { get; init; } = new List<string>();

		public List<string> Ignored { get; init; } = new List<string>();

		public bool HasRootRecipe { get; init; }
	}

	public sealed class Result
	{
		public bool Success { get; init; }

		public string Error { get; init; } = string.Empty;

		public List<string> Warnings { get; init; } = new List<string>();

		public int Touched { get; init; }

		public static Result Fail(string error)
		{
			return new Result
			{
				Success = false,
				Error = error
			};
		}
	}

	public sealed class Snapshot
	{
		public int SchemaVersion { get; set; } = 1;

		public string? GunpackId { get; set; }

		public DateTime CapturedAt { get; set; }

		public List<TouchedFile> Files { get; set; } = new List<TouchedFile>();
	}

	public sealed class TouchedFile
	{
		public string Path { get; set; } = string.Empty;

		public bool HadOriginal { get; set; }

		public long OriginalSize { get; set; }
	}

	public const string RootRpfName = "gunpack.rpf";

	public const string RootYtypName = "guns_anim.ytyp";

	public const string DlcPatchDir = "dlc_patch";

	public const string PatchFilesDir = "patch_files";

	public const string SnapshotManifestName = "snapshot.json";

	private const string SnapshotFilesDir = "files";

	private const string ContentXml = "content.xml";

	private const string UpdatePrefix = "update:/";

	private const string TargetPrefix = "";

	private static readonly (string Name, string FileType)[] Prescriptions = new (string, string)[2]
	{
		("gunpack.rpf", "RPF_FILE"),
		("guns_anim.ytyp", "DLC_ITYP_REQUEST")
	};

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true
	};

	public static string? FindBundleRoot(string dir)
	{
		if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
		{
			return null;
		}
		Queue<(string, int)> queue = new Queue<(string, int)>();
		queue.Enqueue((dir, 0));
		while (queue.Count > 0)
		{
			var (text, num) = queue.Dequeue();
			if (File.Exists(Path.Combine(text, "gunpack.rpf")))
			{
				return text;
			}
			if (Directory.Exists(Path.Combine(text, "dlc_patch")))
			{
				return text;
			}
			if (num >= 3)
			{
				continue;
			}
			IEnumerable<string> enumerable;
			try
			{
				enumerable = Directory.EnumerateDirectories(text);
			}
			catch
			{
				continue;
			}
			foreach (string item in enumerable)
			{
				queue.Enqueue((item, num + 1));
			}
		}
		return null;
	}

	public static BundleLayout Scan(string bundleRoot)
	{
		if (!Directory.Exists(bundleRoot))
		{
			throw new DirectoryNotFoundException(Loc.T("error.animGunpack.bundleDirNotFound", ("bundleRoot", bundleRoot)));
		}
		bool flag = File.Exists(Path.Combine(bundleRoot, "gunpack.rpf"));
		bool flag2 = File.Exists(Path.Combine(bundleRoot, "guns_anim.ytyp"));
		if (flag2 && !flag)
		{
			throw new InvalidOperationException(Loc.T("error.animGunpack.rootRpfMissing", ("rootRpfName", "gunpack.rpf")));
		}
		if (flag && !flag2)
		{
			throw new InvalidOperationException(Loc.T("error.animGunpack.rootYtypMissing", ("rootYtypName", "guns_anim.ytyp")));
		}
		List<string> list = new List<string>();
		List<string> list2 = new List<string>();
		foreach (string item in Directory.EnumerateFiles(bundleRoot, "*", SearchOption.AllDirectories))
		{
			string text = Path.GetRelativePath(bundleRoot, item).Replace('\\', '/');
			if (IsRecipePath(text))
			{
				list.Add(text);
			}
			else
			{
				list2.Add(text);
			}
		}
		list.Sort((string a, string b) =>
		{
			int num = (a.Contains('/') ? 1 : 0);
			int num2 = (b.Contains('/') ? 1 : 0);
			return (num == num2) ? string.CompareOrdinal(a, b) : num.CompareTo(num2);
		});
		if (!flag && !list.Any((string f) => f.StartsWith("dlc_patch/", StringComparison.OrdinalIgnoreCase)))
		{
			throw new InvalidOperationException(Loc.T("error.animGunpack.rootRpfMissing", ("rootRpfName", "gunpack.rpf")));
		}
		return new BundleLayout
		{
			Root = bundleRoot,
			Files = list,
			Ignored = list2,
			HasRootRecipe = flag
		};
	}

	public static string? FindGunsRpf(BundleLayout layout)
	{
		List<string> source = layout.Files.Where((string f) => f.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)).ToList();
		string text = source.FirstOrDefault((string f) => f.Equals("gunpack.rpf", StringComparison.OrdinalIgnoreCase)) ?? source.FirstOrDefault((string f) => f.EndsWith("/gunpack.rpf", StringComparison.OrdinalIgnoreCase)) ?? source.OrderByDescending((string f) => new FileInfo(Path.Combine(layout.Root, f)).Length).FirstOrDefault();
		if (text != null)
		{
			return Path.Combine(layout.Root, text.Replace('/', Path.DirectorySeparatorChar));
		}
		return null;
	}

	private static bool IsRecipePath(string rel)
	{
		if (rel.Equals("gunpack.rpf", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (rel.Equals("guns_anim.ytyp", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (!rel.StartsWith("dlc_patch/", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		string[] array = rel.Split('/');
		if (array.Length < 3)
		{
			return false;
		}
		return array.All((string s) => s.Length > 0 && s != "." && s != "..");
	}

	public static Result Apply(string gtaRoot, string workDir, string snapshotDir, string? gunpackId = null, Action<string, int>? progress = null)
	{
		string text = Path.Combine(gtaRoot, "update", "update.rpf");
		if (!File.Exists(text))
		{
			return Result.Fail(Loc.T("error.updateRpfNotFound"));
		}
		string text2 = Path.Combine(workDir, "patch_files");
		BundleLayout bundleLayout;
		try
		{
			bundleLayout = Scan(text2);
		}
		catch (Exception ex)
		{
			return Result.Fail(Loc.T("error.animPackBadLayout", ("reason", ex.Message)));
		}
		List<string> list = new List<string>();
		progress?.Invoke("snapshot", 5);
		Snapshot snapshot = new Snapshot
		{
			GunpackId = gunpackId,
			CapturedAt = DateTime.UtcNow
		};
		TailLayerScope tailLayerScope = TailLayerScope.For(text);
		string xml;
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = ((tailLayerScope == null) ? RageArchiveWrapper7.OpenRead(text) : null);
			IArchiveDirectory archiveDirectory = tailLayerScope?.View.Root ?? rageArchiveWrapper.Root;
			IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return Result.Fail(Loc.T("error.contentXmlNotAtRoot"));
			}
			xml = ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile));
			string text3 = Path.Combine(snapshotDir, "files");
			Directory.CreateDirectory(text3);
			int num = 0;
			foreach (string file in bundleLayout.Files)
			{
				IArchiveFile archiveFile2 = FindEntry(archiveDirectory, file);
				TouchedFile touchedFile = new TouchedFile
				{
					Path = file,
					HadOriginal = (archiveFile2 != null)
				};
				if (archiveFile2 != null)
				{
					byte[] array = RpfRealBytes.Get(archiveFile2);
					touchedFile.OriginalSize = array.LongLength;
					string path = Path.Combine(text3, file.Replace('/', Path.DirectorySeparatorChar));
					Directory.CreateDirectory(Path.GetDirectoryName(path));
					File.WriteAllBytes(path, array);
					if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
					{
						string path2 = Path.Combine(text2, file.Replace('/', Path.DirectorySeparatorChar));
						byte[] array2 = FxMuzzleMetas.CarryOurs(array, File.ReadAllBytes(path2), out var _);
						if (array2 != null)
						{
							File.WriteAllBytes(path2, array2);
						}
					}
				}
				snapshot.Files.Add(touchedFile);
				num++;
				progress?.Invoke("snapshot", 5 + (int)(20.0 * (double)num / (double)Math.Max(1, bundleLayout.Files.Count)));
			}
		}
		catch (Exception ex2)
		{
			return Result.Fail(Loc.T("error.animPackSnapshotFailed", ("reason", ex2.GetType().Name + ": " + ex2.Message)));
		}
		try
		{
			Directory.CreateDirectory(snapshotDir);
			File.WriteAllText(Path.Combine(snapshotDir, "snapshot.json"), JsonSerializer.Serialize(snapshot, Json));
		}
		catch (Exception ex3)
		{
			return Result.Fail(Loc.T("error.animPackSnapshotFailed", ("reason", ex3.Message)));
		}
		byte[] array3 = null;
		if (bundleLayout.HasRootRecipe)
		{
			string s;
			try
			{
				s = AddPrescriptionsToXml(xml);
			}
			catch (Exception ex4)
			{
				return Result.Fail(Loc.T("error.animPackContentXmlFailed", ("reason", ex4.Message)));
			}
			array3 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(s);
			File.WriteAllBytes(Path.Combine(text2, "content.xml"), array3);
		}
		DiffManifest diffManifest = new DiffManifest
		{
			ReduxName = "animated_gunpack",
			ParsedAt = DateTime.Now,
			Actions = new List<PatchAction>()
		};
		foreach (string file2 in bundleLayout.Files)
		{
			string text4 = Path.Combine(text2, file2.Replace('/', Path.DirectorySeparatorChar));
			bool flag = file2.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase);
			diffManifest.Actions.Add(new PatchAction
			{
				Type = ActionType.Import,
				TargetPath = (file2 ?? ""),
				SourcePath = "patch_files/" + file2,
				Size = new FileInfo(text4).Length,
				Sha256 = Sha256File(text4),
				IsWholeReplaceNestedRpf = flag,
				PreserveAsIs = flag
			});
		}
		if (array3 != null)
		{
			diffManifest.Actions.Add(new PatchAction
			{
				Type = ActionType.Replace,
				TargetPath = "content.xml",
				SourcePath = "patch_files/content.xml",
				Size = array3.LongLength,
				Sha256 = Sha256Bytes(array3)
			});
		}
		PatchCustomizationSupport.RecalculateTotalPatchSize(diffManifest);
		File.WriteAllText(Path.Combine(workDir, "manifest.json"), JsonSerializer.Serialize(diffManifest, Json));
		progress?.Invoke("injecting", 30);
		RpfInjectEngine rpfInjectEngine = new RpfInjectEngine(gtaRoot);
		bool flag2;
		try
		{
			flag2 = rpfInjectEngine.InjectPatch(workDir);
		}
		catch (Exception ex5)
		{
			return Result.Fail(Loc.T("error.injectFailed", ("reason", ex5.GetType().Name + ": " + ex5.Message)));
		}
		if (!flag2)
		{
			return Result.Fail(string.IsNullOrWhiteSpace(rpfInjectEngine.LastError) ? Loc.T("error.injectPatchReturnedFalse") : rpfInjectEngine.LastError);
		}
		progress?.Invoke("verifying", 95);
		if (((tailLayerScope == null) ? TryIsApplied(text, snapshotDir) : ((bool?)null)) == false)
		{
			return Result.Fail(Loc.T("error.animPackNotVisibleAfterInstall"));
		}
		if (bundleLayout.Ignored.Count > 0)
		{
			list.Add($"вне рецепта, пропущено: {bundleLayout.Ignored.Count} ({string.Join(", ", bundleLayout.Ignored.Take(5))})");
		}
		progress?.Invoke("done", 100);
		return new Result
		{
			Success = true,
			Touched = bundleLayout.Files.Count,
			Warnings = list
		};
	}

	public static Result Remove(string gtaRoot, string? snapshotDir, string workDir, Action<string, int>? progress = null)
	{
		string text = Path.Combine(gtaRoot, "update", "update.rpf");
		if (!File.Exists(text))
		{
			return Result.Fail(Loc.T("error.updateRpfNotFound"));
		}
		List<string> list = new List<string>();
		Snapshot snapshot = null;
		if (!string.IsNullOrWhiteSpace(snapshotDir))
		{
			string path = Path.Combine(snapshotDir, "snapshot.json");
			if (File.Exists(path))
			{
				try
				{
					snapshot = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path), Json);
				}
				catch (Exception ex)
				{
					list.Add("snapshot.json не прочитан: " + ex.Message);
				}
			}
		}
		if (snapshot == null)
		{
			list.Add("снимок «до» не найден - снимаю только корневые файлы и прописи; файлы dlc_patch остаются как есть");
			snapshot = new Snapshot
			{
				Files = new List<TouchedFile>
				{
					new TouchedFile
					{
						Path = "gunpack.rpf",
						HadOriginal = false
					},
					new TouchedFile
					{
						Path = "guns_anim.ytyp",
						HadOriginal = false
					}
				}
			};
		}
		progress?.Invoke("preparing", 5);
		string text2 = Path.Combine(workDir, "patch_files");
		if (Directory.Exists(workDir))
		{
			Directory.Delete(workDir, recursive: true);
		}
		Directory.CreateDirectory(text2);
		string xml;
		HashSet<string> hashSet;
		try
		{
			RageArchiveWrapper7 arc = RageArchiveWrapper7.OpenRead(text);
			try
			{
				IArchiveFile archiveFile = arc.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
				if (archiveFile == null)
				{
					return Result.Fail(Loc.T("error.contentXmlNotAtRoot"));
				}
				xml = ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile));
				hashSet = new HashSet<string>(from f in snapshot.Files
					where FindEntry(arc.Root, f.Path) != null
					select f.Path, StringComparer.OrdinalIgnoreCase);
			}
			finally
			{
				if (arc != null)
				{
					((IDisposable)arc).Dispose();
				}
			}
		}
		catch (Exception ex2)
		{
			return Result.Fail(Loc.T("error.contentXmlExtractFailed", ("reason", ex2.Message)));
		}
		DiffManifest diffManifest = new DiffManifest
		{
			ReduxName = "animated_gunpack_remove",
			ParsedAt = DateTime.Now,
			Actions = new List<PatchAction>()
		};
		string text3 = (string.IsNullOrWhiteSpace(snapshotDir) ? null : Path.Combine(snapshotDir, "files"));
		int num = 0;
		foreach (TouchedFile file in snapshot.Files)
		{
			num++;
			progress?.Invoke("preparing", 5 + (int)(20.0 * (double)num / (double)Math.Max(1, snapshot.Files.Count)));
			string text4 = file.Path.Replace('\\', '/');
			if (!IsRecipePath(text4))
			{
				list.Add("путь вне рецепта в снимке, пропущен: " + text4);
				continue;
			}
			if (!file.HadOriginal)
			{
				if (hashSet.Contains(text4))
				{
					diffManifest.Actions.Add(new PatchAction
					{
						Type = ActionType.Delete,
						TargetPath = (text4 ?? ""),
						SourcePath = string.Empty,
						Size = 0L,
						Sha256 = string.Empty
					});
				}
				continue;
			}
			byte[] array = null;
			string text5 = ((text3 == null) ? null : Path.Combine(text3, text4.Replace('/', Path.DirectorySeparatorChar)));
			if (text5 != null && File.Exists(text5))
			{
				try
				{
					array = File.ReadAllBytes(text5);
				}
				catch (Exception ex3)
				{
					list.Add(text4 + ": снимок не прочитан (" + ex3.Message + ")");
				}
			}
			if (array == null)
			{
				array = PatchCustomizationSupport.GetCleanBytesForExactPath(gtaRoot, text4);
				if (array != null)
				{
					list.Add(text4 + ": снимка нет, вернул ванильный файл из чистого update.rpf");
				}
			}
			if (array == null)
			{
				list.Add(text4 + ": ни снимка, ни чистого файла - оставлен как есть");
				continue;
			}
			string path2 = Path.Combine(text2, text4.Replace('/', Path.DirectorySeparatorChar));
			Directory.CreateDirectory(Path.GetDirectoryName(path2));
			File.WriteAllBytes(path2, array);
			bool flag = text4.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase);
			diffManifest.Actions.Add(new PatchAction
			{
				Type = ActionType.Import,
				TargetPath = (text4 ?? ""),
				SourcePath = "patch_files/" + text4,
				Size = array.LongLength,
				Sha256 = Sha256Bytes(array),
				IsWholeReplaceNestedRpf = flag,
				PreserveAsIs = flag
			});
		}
		string s;
		try
		{
			s = RemovePrescriptionsFromXml(xml);
		}
		catch (Exception ex4)
		{
			return Result.Fail(Loc.T("error.animPackContentXmlFailed", ("reason", ex4.Message)));
		}
		byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(s);
		File.WriteAllBytes(Path.Combine(text2, "content.xml"), bytes);
		diffManifest.Actions.Add(new PatchAction
		{
			Type = ActionType.Replace,
			TargetPath = "content.xml",
			SourcePath = "patch_files/content.xml",
			Size = bytes.LongLength,
			Sha256 = Sha256Bytes(bytes)
		});
		PatchCustomizationSupport.RecalculateTotalPatchSize(diffManifest);
		File.WriteAllText(Path.Combine(workDir, "manifest.json"), JsonSerializer.Serialize(diffManifest, Json));
		progress?.Invoke("injecting", 30);
		RpfInjectEngine rpfInjectEngine = new RpfInjectEngine(gtaRoot);
		bool flag2;
		try
		{
			flag2 = rpfInjectEngine.InjectPatch(workDir);
		}
		catch (Exception ex5)
		{
			return Result.Fail(Loc.T("error.injectFailed", ("reason", ex5.GetType().Name + ": " + ex5.Message)));
		}
		if (!flag2)
		{
			return Result.Fail(string.IsNullOrWhiteSpace(rpfInjectEngine.LastError) ? Loc.T("error.injectPatchReturnedFalse") : rpfInjectEngine.LastError);
		}
		progress?.Invoke("verifying", 95);
		if (TryIsApplied(text, snapshotDir) == true)
		{
			return Result.Fail(Loc.T("error.animPackStillPresentAfterRemove"));
		}
		progress?.Invoke("done", 100);
		return new Result
		{
			Success = true,
			Touched = diffManifest.Actions.Count,
			Warnings = list
		};
	}

	public static bool? TryIsApplied(string updateRpfPath, string? snapshotDir = null)
	{
		List<string> list = AddedFilesFromSnapshot(snapshotDir);
		try
		{
			RageArchiveWrapper7 arc = RageArchiveWrapper7.OpenRead(updateRpfPath);
			try
			{
				if (list != null && list.Count > 0 && !list.Any((string p) => p.Equals("gunpack.rpf", StringComparison.OrdinalIgnoreCase)))
				{
					return list.All((string p) => FindEntry(arc.Root, p) != null);
				}
				if (!arc.Root.GetFiles().Any((IArchiveFile f) => f.Name.Equals("gunpack.rpf", StringComparison.OrdinalIgnoreCase)))
				{
					return false;
				}
				IArchiveFile archiveFile = arc.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
				if (archiveFile == null)
				{
					return false;
				}
				return DataFilesHas(XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile))), "update:/gunpack.rpf");
			}
			finally
			{
				if (arc != null)
				{
					((IDisposable)arc).Dispose();
				}
			}
		}
		catch
		{
			return null;
		}
	}

	private static List<string>? AddedFilesFromSnapshot(string? snapshotDir)
	{
		if (string.IsNullOrWhiteSpace(snapshotDir))
		{
			return null;
		}
		try
		{
			string path = Path.Combine(snapshotDir, "snapshot.json");
			if (!File.Exists(path))
			{
				return null;
			}
			return JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path), Json)?.Files.Where((TouchedFile f) => !f.HadOriginal).Select((TouchedFile f) => f.Path.Replace('\\', '/')).ToList();
		}
		catch
		{
			return null;
		}
	}

	public static string AddPrescriptionsToXml(string xml)
	{
		XDocument xDocument = XDocument.Parse(xml);
		XElement xElement = xDocument.Root ?? throw new InvalidOperationException("content.xml has no root.");
		RemovePrescriptions(xDocument);
		XElement xElement2 = xElement.Element("dataFiles");
		if (xElement2 == null)
		{
			xElement2 = new XElement("dataFiles");
			xElement.AddFirst(xElement2);
		}
		XElement xElement3 = ZalazyService.FindTargetFilesToEnable(xElement, createMissing: true) ?? throw new InvalidOperationException("filesToEnable not found.");
		(string, string)[] prescriptions = Prescriptions;
		for (int i = 0; i < prescriptions.Length; i++)
		{
			(string, string) tuple = prescriptions[i];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			string content = "update:/" + item;
			xElement2.Add(new XElement("Item", new XElement("filename", content), new XElement("fileType", item2), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true"))));
			xElement3.Add(new XElement("Item", content));
		}
		return Encoding.UTF8.GetString(ZalazyService.SerializeXml(xDocument));
	}

	public static string RemovePrescriptionsFromXml(string xml)
	{
		XDocument doc = XDocument.Parse(xml);
		RemovePrescriptions(doc);
		return Encoding.UTF8.GetString(ZalazyService.SerializeXml(doc));
	}

	private static void RemovePrescriptions(XDocument doc)
	{
		XElement root = doc.Root;
		if (root == null)
		{
			return;
		}
		List<string> ours = Prescriptions.Select(((string Name, string FileType) p) => "update:/" + p.Name).ToList();
		foreach (XElement item in root.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
		{
			if (IsOurs(item.Element("filename")?.Value ?? string.Empty))
			{
				item.Remove();
			}
		}
		foreach (XElement item2 in root.Descendants("filesToEnable").ToList())
		{
			foreach (XElement item3 in item2.Elements("Item").ToList())
			{
				if (IsOurs(item3.Value))
				{
					item3.Remove();
				}
			}
		}
		bool IsOurs(string value)
		{
			return ours.Any((string o) => string.Equals(value.Trim(), o, StringComparison.OrdinalIgnoreCase));
		}
	}

	private static bool DataFilesHas(XDocument doc, string path)
	{
		return doc.Root?.Element("dataFiles")?.Elements("Item").Any((XElement it) => string.Equals((it.Element("filename")?.Value ?? string.Empty).Trim(), path, StringComparison.OrdinalIgnoreCase)) == true;
	}

	private static IArchiveFile? FindEntry(IArchiveDirectory root, string rel)
	{
		string[] parts = rel.Split('/', StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => (d.Name ?? string.Empty).Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 == null)
			{
				return null;
			}
			archiveDirectory = archiveDirectory2;
		}
		return archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => (f.Name ?? string.Empty).Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
	}

	private static string Sha256File(string path)
	{
		using SHA256 sHA = SHA256.Create();
		using FileStream inputStream = File.OpenRead(path);
		return Convert.ToHexString(sHA.ComputeHash(inputStream)).ToLowerInvariant();
	}

	private static string Sha256Bytes(byte[] data)
	{
		using SHA256 sHA = SHA256.Create();
		return Convert.ToHexString(sHA.ComputeHash(data)).ToLowerInvariant();
	}
}
