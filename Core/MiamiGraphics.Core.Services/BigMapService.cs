#define TRACE
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class BigMapService
{
	public sealed record MutateResult(bool Ok, string? Error, IReadOnlyCollection<string> TouchedNestedRpfNames);

	internal sealed class ImagesMetaSwap
	{
		public string Filename { get; set; } = "";

		public bool ReplacedWithCanonical { get; set; }

		public string? ItemXml { get; set; }
	}

	private sealed class BackupEntry
	{
		public bool Existed { get; set; }

		public string Kind { get; set; } = "binary";

		public bool IsCompressed { get; set; }

		public bool IsEncrypted { get; set; }

		public uint UncompressedSize { get; set; }

		public string? BlobFile { get; set; }
	}

	private sealed class BackupState
	{
		public Dictionary<string, BackupEntry> Entries { get; } = new Dictionary<string, BackupEntry>(StringComparer.OrdinalIgnoreCase);

		public string? PendingDir { get; private set; }

		public static BackupState Load(string dir)
		{
			BackupState backupState = new BackupState
			{
				PendingDir = dir
			};
			string path = Path.Combine(dir, "backup.json");
			if (!File.Exists(path))
			{
				return backupState;
			}
			try
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(path));
				foreach (JsonProperty item in jsonDocument.RootElement.GetProperty("entries").EnumerateObject())
				{
					JsonElement value = item.Value;
					backupState.Entries[item.Name] = new BackupEntry
					{
						Existed = value.GetProperty("existed").GetBoolean(),
						Kind = (value.GetProperty("kind").GetString() ?? "binary"),
						IsCompressed = value.GetProperty("isCompressed").GetBoolean(),
						IsEncrypted = value.GetProperty("isEncrypted").GetBoolean(),
						UncompressedSize = value.GetProperty("uncompressedSize").GetUInt32(),
						BlobFile = (value.TryGetProperty("blobFile", out var value2) ? value2.GetString() : null)
					};
				}
			}
			catch
			{
				backupState.Entries.Clear();
			}
			backupState.Entries.Remove(Norm("content.xml"));
			return backupState;
		}

		public void Save(string dir)
		{
			Directory.CreateDirectory(dir);
			var value = new
			{
				schema = 1,
				entries = Entries.ToDictionary((KeyValuePair<string, BackupEntry> kv) => kv.Key, (KeyValuePair<string, BackupEntry> kv) => new
				{
					existed = kv.Value.Existed,
					kind = kv.Value.Kind,
					isCompressed = kv.Value.IsCompressed,
					isEncrypted = kv.Value.IsEncrypted,
					uncompressedSize = kv.Value.UncompressedSize,
					blobFile = kv.Value.BlobFile
				})
			};
			File.WriteAllText(Path.Combine(dir, "backup.json"), JsonSerializer.Serialize(value, new JsonSerializerOptions
			{
				WriteIndented = true
			}), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		}

		public static void Delete(string dir)
		{
			try
			{
				if (Directory.Exists(dir))
				{
					Directory.Delete(dir, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	private static readonly string[] MarkerPaths = new string[2] { "x64/levels/gta5/minimap.rpf", "x64/levels/gta5/spexvector.rpf" };

	public const string BisectEnvVar = "MG_BIGMAP_SKIP";

	private const string ContentXmlTarget = "content.xml";

	private const string StreamingChangeSet = "CCS_TITLE_UPDATE_STREAMING";

	private const string ReduxHostsFile = "redux_map_hosts.json";

	internal const string CanonicalImagesMetaMap = "platform:/levels/gta5/minimap.rpf";

	private const string ReduxImagesMetaFile = "redux_images_meta.json";

	private static readonly Regex ImagesMetaRpfRx = new Regex("<filename>\\s*([^<]+?\\.rpf)\\s*</filename>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly string[] CanonicalHudArchives = new string[4] { "x64/data/cdimages/scaleform_generic.rpf", "x64/patch/data/cdimages/scaleform_generic.rpf", "x64/patch/data/cdimages/scaleform_minimap.rpf", "x64/data/cdimages/scaleform_minimap.rpf" };

	private static readonly string[] GenericHudArchives = new string[2] { "x64/data/cdimages/scaleform_generic.rpf", "x64/patch/data/cdimages/scaleform_generic.rpf" };

	public static bool IsInstalled(string updateRpfPath)
	{
		try
		{
			using FileStream stream = new FileStream(updateRpfPath, FileMode.Open, FileAccess.Read, FileShare.Read);
			RageArchiveWrapper7 arc = RageArchiveWrapper7.Open(stream, "update.rpf", leaveOpen: true);
			try
			{
				return MarkerPaths.Any((string p) => FindPlainFile(arc.Root, p) != null);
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
			return false;
		}
	}

	internal static List<BigMapAnalyzer.PlanEntry> ApplyBisectSkip(List<BigMapAnalyzer.PlanEntry> entries, string? skip)
	{
		if (string.IsNullOrWhiteSpace(skip))
		{
			return entries;
		}
		HashSet<string> tokens = new HashSet<string>(skip.Split(new char[3] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), StringComparer.OrdinalIgnoreCase);
		List<BigMapAnalyzer.PlanEntry> list = entries.Where((BigMapAnalyzer.PlanEntry e) => !Skipped(e.TargetPath)).ToList();
		Trace.WriteLine($"[bigmap.bisect] {"MG_BIGMAP_SKIP"}={skip}: из плана убрано {entries.Count - list.Count} из {entries.Count} файлов");
		return list;
		bool Skipped(string target)
		{
			string text = target.Replace('\\', '/');
			string text2 = text;
			int num = text.LastIndexOf('/') + 1;
			string text3 = text2.Substring(num, text2.Length - num);
			if (tokens.Contains("ymt") && text.Equals("x64/data/tune/minimap.ymt", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
			if (tokens.Contains("zoom") && text.Equals("common/data/ui/mapzoomdata.meta", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
			if (tokens.Contains("images") && (text.Equals("common/data/levels/gta5/images.meta", StringComparison.OrdinalIgnoreCase) || text.Equals("common/data/images.meta", StringComparison.OrdinalIgnoreCase)))
			{
				return true;
			}
			if (text3.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase))
			{
				if (tokens.Contains("gfx"))
				{
					return true;
				}
				if (tokens.Contains("gfx-main") && text3.Equals("minimap_main_map.gfx", StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
				if (tokens.Contains("gfx-int") && text3.Equals("int3232302352.gfx", StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
			if (tokens.Contains("tiles") && text.StartsWith("x64/data/cdimages/scaleform_generic.rpf/", StringComparison.OrdinalIgnoreCase) && text3.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
			return false;
		}
	}

	public static MutateResult Apply(string updateRpfPath, string packageDir, string backupDir, string? cleanRpfPath, bool freshBase = false, Action<IReadOnlyList<KeyValuePair<string, byte[]>>>? onWrites = null)
	{
		if (!File.Exists(updateRpfPath))
		{
			return new MutateResult(Ok: false, Loc.T("error.updateRpfNotFoundAt", ("path", updateRpfPath)), Array.Empty<string>());
		}
		List<BigMapAnalyzer.PlanEntry> list = BigMapAnalyzer.ReadManifest(packageDir);
		if (list.Count == 0)
		{
			return new MutateResult(Ok: false, Loc.T("error.mapPackageManifestEmpty"), Array.Empty<string>());
		}
		list = list.Select((BigMapAnalyzer.PlanEntry e) => (!string.Equals(e.TargetPath, "common/data/images.meta", StringComparison.OrdinalIgnoreCase)) ? e : e with
		{
			TargetPath = "common/data/levels/gta5/images.meta"
		}).ToList();
		list = ExpandWholeGeneric(list, packageDir);
		list = ExpandMapRpfTiles(list, packageDir);
		list = ApplyBisectSkip(list, Environment.GetEnvironmentVariable("MG_BIGMAP_SKIP"));
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			if (freshBase)
			{
				BackupState.Delete(backupDir);
			}
			BackupState backupState = BackupState.Load(backupDir);
			SplitWholeGenericBackup(backupState);
			RageArchiveWrapper7 arc = PatchCustomizationSupport.OpenLiveArchiveWithRetry(updateRpfPath);
			try
			{
				if (!freshBase && MarkerPaths.Any((string p) => FindPlainFile(arc.Root, p) != null) && backupState.Entries.Count == 0)
				{
					if (string.IsNullOrWhiteSpace(cleanRpfPath) || !File.Exists(cleanRpfPath))
					{
						return new MutateResult(Ok: false, Loc.T("error.foreignMapNoCleanRpfInstall"), Array.Empty<string>());
					}
					SeedBackupFromClean(backupState, cleanRpfPath, list.Select((BigMapAnalyzer.PlanEntry e) => e.TargetPath));
				}
				else if (backupState.Entries.Count > 0)
				{
					RestoreEntries(arc.Root, backupState, hashSet);
				}
				foreach (BigMapAnalyzer.PlanEntry item in list)
				{
					if (!backupState.Entries.ContainsKey(Norm(item.TargetPath)))
					{
						backupState.Entries[Norm(item.TargetPath)] = CaptureEntry(arc.Root, item.TargetPath, backupDir);
					}
				}
				DropReduxVectorTilesFromGeneric(arc.Root, backupState, backupDir, list, hashSet);
				backupState.Save(backupDir);
				arc.Flush();
			}
			finally
			{
				if (arc != null)
				{
					((IDisposable)arc).Dispose();
				}
			}
			List<KeyValuePair<string, byte[]>> list2 = new List<KeyValuePair<string, byte[]>>(list.Count);
			foreach (BigMapAnalyzer.PlanEntry item2 in list)
			{
				string path = SafePath.ResolveInside(packageDir, item2.SourceRel, Loc.T("misc.mapPackageFile"));
				list2.Add(new KeyValuePair<string, byte[]>(item2.TargetPath, File.ReadAllBytes(path)));
				foreach (string item3 in item2.TargetPath.Replace('\\', '/').Split('/').SkipLast(1))
				{
					if (item3.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
					{
						hashSet.Add(item3);
					}
				}
			}
			onWrites?.Invoke(list2);
			if (!PatchCustomizationSupport.ReplaceFilesInLiveArchive(updateRpfPath, list2, out int appliedCount, out List<string> skippedPaths, addMissingPlainPaths: true) || appliedCount != list2.Count)
			{
				return new MutateResult(Ok: false, Loc.T("error.mapPartialWrite", ("applied", appliedCount.ToString()), ("total", list2.Count.ToString()), ("skipped", (skippedPaths.Count == 0) ? "-" : string.Join(", ", skippedPaths))), hashSet);
			}
			DisableReduxVectorMaps(updateRpfPath, backupDir);
			DisableReduxImagesMetaMaps(updateRpfPath, backupDir);
			return new MutateResult(Ok: true, null, hashSet);
		}
		catch (Exception ex)
		{
			return new MutateResult(Ok: false, ex.GetType().Name + ": " + ex.Message, hashSet);
		}
	}

	public static void ForgetBackup(string backupDir)
	{
		BackupState.Delete(backupDir);
	}

	public static MutateResult Remove(string updateRpfPath, string backupDir, string? cleanRpfPath)
	{
		if (!File.Exists(updateRpfPath))
		{
			return new MutateResult(Ok: false, Loc.T("error.updateRpfNotFoundAt", ("path", updateRpfPath)), Array.Empty<string>());
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			BackupState backupState = BackupState.Load(backupDir);
			SplitWholeGenericBackup(backupState);
			RageArchiveWrapper7 arc = PatchCustomizationSupport.OpenLiveArchiveWithRetry(updateRpfPath);
			try
			{
				if (!MarkerPaths.Any((string p) => FindPlainFile(arc.Root, p) != null) && backupState.Entries.Count == 0)
				{
					return new MutateResult(Ok: true, null, hashSet);
				}
				if (backupState.Entries.Count == 0)
				{
					if (string.IsNullOrWhiteSpace(cleanRpfPath) || !File.Exists(cleanRpfPath))
					{
						return new MutateResult(Ok: false, Loc.T("error.foreignMapNoCleanRpfRemove"), Array.Empty<string>());
					}
					SeedBackupFromClean(backupState, cleanRpfPath, AllCanonicalTargets());
				}
				RestoreEntries(arc.Root, backupState, hashSet);
				arc.Flush();
			}
			finally
			{
				if (arc != null)
				{
					((IDisposable)arc).Dispose();
				}
			}
			ReEnableReduxVectorMaps(updateRpfPath, backupDir);
			ReEnableReduxImagesMetaMaps(updateRpfPath, backupDir);
			using (FileStream stream = new FileStream(updateRpfPath, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				RageArchiveWrapper7 arc2 = RageArchiveWrapper7.Open(stream, "update.rpf", leaveOpen: true);
				try
				{
					string text = MarkerPaths.FirstOrDefault((string p) => FindPlainFile(arc2.Root, p) != null);
					if (text != null)
					{
						return new MutateResult(Ok: false, Loc.T("error.cannotRemoveFromUpdateRpf", ("file", text)), hashSet);
					}
				}
				finally
				{
					if (arc2 != null)
					{
						((IDisposable)arc2).Dispose();
					}
				}
			}
			BackupState.Delete(backupDir);
			return new MutateResult(Ok: true, null, hashSet);
		}
		catch (Exception ex)
		{
			return new MutateResult(Ok: false, ex.GetType().Name + ": " + ex.Message, hashSet);
		}
	}

	private static void DisableReduxVectorMaps(string updateRpfPath, string backupDir)
	{
		try
		{
			List<string> list = FindStreamedRpfsWithMinimap(updateRpfPath);
			Trace.WriteLine($"[bigmap.redux-override] архивов с картой: {list.Count} ({string.Join(", ", list)})");
			List<string> list2 = LoadReduxHosts(backupDir);
			List<string> wrongly = list2.Where((string h) => IsCanonicalHudArchive(ResolvePlatform(h))).ToList();
			if (list.Count == 0 && wrongly.Count == 0)
			{
				return;
			}
			byte[] array;
			using (RageArchiveWrapper7 rageArchiveWrapper = PatchCustomizationSupport.OpenLiveArchiveWithRetry(updateRpfPath))
			{
				array = ReadEntryBytes(rageArchiveWrapper.Root, "content.xml");
			}
			if (array == null)
			{
				return;
			}
			string text = Encoding.UTF8.GetString(array);
			string text2 = text;
			foreach (string item in wrongly)
			{
				text2 = AddToStreamingFilesToEnable(text2, item);
			}
			List<string> list3 = new List<string>();
			foreach (string item2 in list)
			{
				string text3 = RemoveFromFilesToEnable(text2, item2);
				if (!(text3 == text2))
				{
					text2 = text3;
					list3.Add(item2);
				}
			}
			if (list3.Count == 0 && wrongly.Count == 0)
			{
				Trace.WriteLine("[bigmap.redux-override] строки в filesToEnable не найдены - content.xml не тронут");
				return;
			}
			list2.RemoveAll((string h) => wrongly.Contains(h, StringComparer.OrdinalIgnoreCase));
			foreach (string item3 in list3)
			{
				if (!list2.Contains(item3, StringComparer.OrdinalIgnoreCase))
				{
					list2.Add(item3);
				}
			}
			SaveReduxHosts(backupDir, list2);
			if (wrongly.Count > 0)
			{
				Trace.WriteLine("[bigmap.redux-override] включены обратно ванильные HUD-архивы: " + string.Join(", ", wrongly));
			}
			if (!(text2 == text))
			{
				PatchCustomizationSupport.ReplaceFilesInLiveArchive(updateRpfPath, new KeyValuePair<string, byte[]>[1]
				{
					new KeyValuePair<string, byte[]>("content.xml", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text2))
				}, out int appliedCount, out List<string> _);
				Trace.WriteLine($"[bigmap.redux-override] карта редукса выключена, content.xml переписан: {appliedCount}");
			}
		}
		catch (Exception value)
		{
			Trace.WriteLine($"[bigmap.redux-override] {value}");
		}
	}

	private static string RemoveFromFilesToEnable(string xml, string hostPath)
	{
		string needle = "update:/" + hostPath;
		IEnumerable<string> values = from line in xml.Split('\n')
			where !line.Contains("<Item>", StringComparison.OrdinalIgnoreCase) || !line.Contains(needle, StringComparison.OrdinalIgnoreCase)
			select line;
		return string.Join('\n'.ToString(), values);
	}

	private static void ReEnableReduxVectorMaps(string updateRpfPath, string backupDir)
	{
		try
		{
			List<string> list = LoadReduxHosts(backupDir);
			if (list.Count == 0)
			{
				return;
			}
			byte[] array;
			using (RageArchiveWrapper7 rageArchiveWrapper = PatchCustomizationSupport.OpenLiveArchiveWithRetry(updateRpfPath))
			{
				array = ReadEntryBytes(rageArchiveWrapper.Root, "content.xml");
			}
			if (array == null)
			{
				return;
			}
			string text = Encoding.UTF8.GetString(array);
			string text2 = text;
			foreach (string item in list)
			{
				text2 = AddToStreamingFilesToEnable(text2, item);
			}
			if (text2 == text)
			{
				Trace.WriteLine("[bigmap.redux-override] возвращать нечего - строки уже на месте");
				return;
			}
			PatchCustomizationSupport.ReplaceFilesInLiveArchive(updateRpfPath, new KeyValuePair<string, byte[]>[1]
			{
				new KeyValuePair<string, byte[]>("content.xml", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text2))
			}, out int appliedCount, out List<string> _);
			Trace.WriteLine($"[bigmap.redux-override] карта редукса включена обратно ({list.Count}), content.xml переписан: {appliedCount}");
		}
		catch (Exception value)
		{
			Trace.WriteLine($"[bigmap.redux-override] {value}");
		}
	}

	private static string AddToStreamingFilesToEnable(string xml, string hostPath)
	{
		string needle = "update:/" + hostPath;
		List<string> list = xml.Split('\n').ToList();
		if (list.Any((string l) => l.Contains("<Item>", StringComparison.OrdinalIgnoreCase) && l.Contains(needle, StringComparison.OrdinalIgnoreCase)))
		{
			return xml;
		}
		int num = list.FindIndex((string l) => l.Contains("CCS_TITLE_UPDATE_STREAMING", StringComparison.OrdinalIgnoreCase));
		if (num < 0)
		{
			return xml;
		}
		int num2 = list.FindIndex(num, (string l) => l.Contains("</filesToEnable>", StringComparison.OrdinalIgnoreCase));
		if (num2 < 0)
		{
			return xml;
		}
		if (list[num2].Contains("<filesToEnable>", StringComparison.OrdinalIgnoreCase))
		{
			string text = list[num2];
			int num3 = text.IndexOf("</filesToEnable>", StringComparison.OrdinalIgnoreCase);
			list[num2] = text.Substring(0, num3);
			int index = num2 + 1;
			string text2 = text;
			int num4 = num3;
			list.Insert(index, text2.Substring(num4, text2.Length - num4));
			num2++;
		}
		string text3 = list[num2];
		string value = new string(' ', text3.Length - text3.TrimStart().Length + 4);
		string value2 = (text3.EndsWith("\r", StringComparison.Ordinal) ? "\r" : "");
		list.Insert(num2, $"{value}<Item>{needle}</Item>{value2}");
		return string.Join('\n'.ToString(), list);
	}

	private static List<string> LoadReduxHosts(string backupDir)
	{
		try
		{
			string path = Path.Combine(backupDir, "redux_map_hosts.json");
			if (!File.Exists(path))
			{
				return new List<string>();
			}
			return JsonSerializer.Deserialize<List<string>>(File.ReadAllText(path)) ?? new List<string>();
		}
		catch
		{
			return new List<string>();
		}
	}

	private static void SaveReduxHosts(string backupDir, IEnumerable<string> hosts)
	{
		Directory.CreateDirectory(backupDir);
		File.WriteAllText(Path.Combine(backupDir, "redux_map_hosts.json"), JsonSerializer.Serialize(hosts, new JsonSerializerOptions
		{
			WriteIndented = true
		}), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
	}

	internal static List<string> FindStreamedRpfsWithMinimap(string updateRpfPath)
	{
		using FileStream stream = new FileStream(updateRpfPath, FileMode.Open, FileAccess.Read, FileShare.Read);
		RageArchiveWrapper7 arc = RageArchiveWrapper7.Open(stream, "update.rpf", leaveOpen: true);
		try
		{
			byte[] array = ReadEntryBytes(arc.Root, "content.xml");
			if (array == null)
			{
				return new List<string>();
			}
			return FindStreamedRpfsWithMinimap(Encoding.UTF8.GetString(array), (string path) => ListEntryNames(arc.Root, path));
		}
		finally
		{
			if (arc != null)
			{
				((IDisposable)arc).Dispose();
			}
		}
	}

	internal static List<string> FindStreamedRpfsWithMinimap(string contentXml, Func<string, IReadOnlyCollection<string>?> listRoot)
	{
		List<string> list = new List<string>();
		foreach (string item in ExtractUpdateRpfPaths(contentXml))
		{
			string real = ResolvePlatform(item);
			if (MarkerPaths.Any((string m) => m.Equals(real, StringComparison.OrdinalIgnoreCase)) || IsCanonicalHudArchive(real))
			{
				continue;
			}
			IReadOnlyCollection<string> readOnlyCollection = listRoot(real);
			if (readOnlyCollection == null)
			{
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(real);
				bool flag = (fileNameWithoutExtension.Contains("map", StringComparison.OrdinalIgnoreCase) && !fileNameWithoutExtension.Contains("mini", StringComparison.OrdinalIgnoreCase)) || fileNameWithoutExtension.Contains("vector", StringComparison.OrdinalIgnoreCase);
				Trace.WriteLine("[bigmap.redux-override] " + item + ": архив не прочитался, по имени " + (flag ? "карта" : "не карта"));
				if (flag)
				{
					list.Add(item);
				}
			}
			else if (readOnlyCollection.Any(LooksLikeMinimapAsset))
			{
				list.Add(item);
			}
		}
		return list;
	}

	private static void DisableReduxImagesMetaMaps(string updateRpfPath, string backupDir)
	{
		try
		{
			string text;
			bool bom;
			List<string> list;
			using (FileStream stream = new FileStream(updateRpfPath, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				RageArchiveWrapper7 arc = RageArchiveWrapper7.Open(stream, "update.rpf", leaveOpen: true);
				try
				{
					text = ReadImagesMeta(arc.Root, out bom);
					if (text == null)
					{
						return;
					}
					list = FindImagesMetaMapHosts(text, (string p) => ListEntryNames(arc.Root, p));
				}
				finally
				{
					if (arc != null)
					{
						((IDisposable)arc).Dispose();
					}
				}
			}
			Trace.WriteLine($"[bigmap.redux-override] images.meta: архивов с картой {list.Count} ({string.Join(", ", list)})");
			if (list.Count == 0)
			{
				return;
			}
			List<ImagesMetaSwap> list2 = new List<ImagesMetaSwap>();
			string text2 = SwapImagesMetaMapHosts(text, list, list2);
			if (list2.Count != 0 && !(text2 == text))
			{
				List<ImagesMetaSwap> list3 = LoadImagesMetaSwaps(backupDir);
				list3.AddRange(list2);
				SaveImagesMetaSwaps(backupDir, list3);
				PatchCustomizationSupport.ReplaceFilesInLiveArchive(updateRpfPath, new KeyValuePair<string, byte[]>[1]
				{
					new KeyValuePair<string, byte[]>("common/data/levels/gta5/images.meta", new UTF8Encoding(bom).GetBytes(text2))
				}, out int appliedCount, out List<string> _);
				Trace.WriteLine($"[bigmap.redux-override] images.meta: карта редукса выключена ({string.Join(", ", list2.Select((ImagesMetaSwap s) => s.Filename))}), записано: {appliedCount}");
			}
		}
		catch (Exception value)
		{
			Trace.WriteLine($"[bigmap.redux-override] images.meta: {value}");
		}
	}

	private static void ReEnableReduxImagesMetaMaps(string updateRpfPath, string backupDir)
	{
		try
		{
			List<ImagesMetaSwap> list = LoadImagesMetaSwaps(backupDir);
			if (list.Count == 0)
			{
				return;
			}
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			string text;
			bool bom;
			using (FileStream stream = new FileStream(updateRpfPath, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, "update.rpf", leaveOpen: true);
				text = ReadImagesMeta(rageArchiveWrapper.Root, out bom);
				if (text == null)
				{
					return;
				}
				foreach (ImagesMetaSwap item in list)
				{
					if (FindPlainFile(rageArchiveWrapper.Root, ImagesMetaArchivePath(item.Filename)) != null)
					{
						hashSet.Add(item.Filename);
					}
				}
			}
			string text2 = UnswapImagesMetaMapHosts(text, list, hashSet.Contains);
			if (text2 == text)
			{
				Trace.WriteLine("[bigmap.redux-override] images.meta: возвращать нечего - строки уже на месте или архива автора нет");
				return;
			}
			PatchCustomizationSupport.ReplaceFilesInLiveArchive(updateRpfPath, new KeyValuePair<string, byte[]>[1]
			{
				new KeyValuePair<string, byte[]>("common/data/levels/gta5/images.meta", new UTF8Encoding(bom).GetBytes(text2))
			}, out int appliedCount, out List<string> _);
			Trace.WriteLine($"[bigmap.redux-override] images.meta: карта редукса включена обратно, записано: {appliedCount}");
		}
		catch (Exception value)
		{
			Trace.WriteLine($"[bigmap.redux-override] images.meta: {value}");
		}
	}

	private static List<ImagesMetaSwap> LoadImagesMetaSwaps(string backupDir)
	{
		try
		{
			string path = Path.Combine(backupDir, "redux_images_meta.json");
			if (!File.Exists(path))
			{
				return new List<ImagesMetaSwap>();
			}
			return JsonSerializer.Deserialize<List<ImagesMetaSwap>>(File.ReadAllText(path)) ?? new List<ImagesMetaSwap>();
		}
		catch
		{
			return new List<ImagesMetaSwap>();
		}
	}

	private static void SaveImagesMetaSwaps(string backupDir, List<ImagesMetaSwap> swaps)
	{
		Directory.CreateDirectory(backupDir);
		File.WriteAllText(Path.Combine(backupDir, "redux_images_meta.json"), JsonSerializer.Serialize(swaps, new JsonSerializerOptions
		{
			WriteIndented = true
		}), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
	}

	private static string? ReadImagesMeta(IArchiveDirectory root, out bool bom)
	{
		bom = false;
		IArchiveFile archiveFile = FindPlainFile(root, "common/data/levels/gta5/images.meta");
		if (archiveFile == null)
		{
			return null;
		}
		byte[] array = ZalazyService.ReadEntryDecoded(archiveFile);
		bom = array.Length >= 3 && array[0] == 239 && array[1] == 187 && array[2] == 191;
		return Encoding.UTF8.GetString(array, bom ? 3 : 0, array.Length - (bom ? 3 : 0));
	}

	internal static string ImagesMetaArchivePath(string filename)
	{
		string text = filename.Trim().Replace('\\', '/');
		(string, string)[] array = new (string, string)[3]
		{
			("update:/%PLATFORM%/", "x64/"),
			("platform:/", "x64/"),
			("update:/", "")
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (text2, text3) = array[i];
			if (text.StartsWith(text2, StringComparison.OrdinalIgnoreCase))
			{
				string text4 = text;
				int length = text2.Length;
				return text3 + text4.Substring(length, text4.Length - length);
			}
		}
		return text;
	}

	internal static List<string> FindImagesMetaMapHosts(string imagesMeta, Func<string, IReadOnlyCollection<string>?> listRoot)
	{
		List<string> list = new List<string>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (Match item in ImagesMetaRpfRx.Matches(imagesMeta))
		{
			string text = item.Groups[1].Value.Trim();
			if (!hashSet.Add(text))
			{
				continue;
			}
			string real = ImagesMetaArchivePath(text);
			if (MarkerPaths.Any((string p) => p.Equals(real, StringComparison.OrdinalIgnoreCase)) || IsCanonicalHudArchive(real))
			{
				continue;
			}
			IReadOnlyCollection<string> readOnlyCollection = listRoot(real);
			if (readOnlyCollection == null)
			{
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(real);
				bool flag = fileNameWithoutExtension.Contains("map", StringComparison.OrdinalIgnoreCase) || fileNameWithoutExtension.Contains("vector", StringComparison.OrdinalIgnoreCase);
				Trace.WriteLine("[bigmap.redux-override] images.meta " + text + ": архив не прочитался, по имени " + (flag ? "карта" : "не карта"));
				if (flag)
				{
					list.Add(text);
				}
			}
			else if (readOnlyCollection.Any(LooksLikeMinimapAsset))
			{
				list.Add(text);
			}
		}
		return list;
	}

	private static Regex ImagesMetaFilenameRx(string filename)
	{
		return new Regex("<filename>\\s*" + Regex.Escape(filename) + "\\s*</filename>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
	}

	private static Regex ImagesMetaItemRx(string filename)
	{
		return new Regex("[ \\t]*<Item>\\s*<filename>\\s*" + Regex.Escape(filename) + "\\s*</filename>.*?</Item>[ \\t]*\\r?\\n?", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);
	}

	internal static string SwapImagesMetaMapHosts(string xml, IEnumerable<string> hosts, List<ImagesMetaSwap> done)
	{
		bool flag = ImagesMetaFilenameRx("platform:/levels/gta5/minimap.rpf").IsMatch(xml);
		foreach (string host in hosts)
		{
			if (!flag)
			{
				Match match = ImagesMetaFilenameRx(host).Match(xml);
				if (match.Success)
				{
					string text = xml.Substring(0, match.Index);
					string text2 = xml;
					int num = match.Index + match.Length;
					xml = text + "<filename>platform:/levels/gta5/minimap.rpf</filename>" + text2.Substring(num, text2.Length - num);
					flag = true;
					done.Add(new ImagesMetaSwap
					{
						Filename = host,
						ReplacedWithCanonical = true
					});
				}
			}
			else
			{
				Match match2 = ImagesMetaItemRx(host).Match(xml);
				if (match2.Success)
				{
					xml = xml.Remove(match2.Index, match2.Length);
					done.Add(new ImagesMetaSwap
					{
						Filename = host,
						ReplacedWithCanonical = false,
						ItemXml = match2.Value
					});
				}
			}
		}
		return xml;
	}

	internal static string UnswapImagesMetaMapHosts(string xml, IReadOnlyList<ImagesMetaSwap> done, Func<string, bool> hostPresent)
	{
		for (int num = done.Count - 1; num >= 0; num--)
		{
			ImagesMetaSwap imagesMetaSwap = done[num];
			if (!ImagesMetaFilenameRx(imagesMetaSwap.Filename).IsMatch(xml) && hostPresent(imagesMetaSwap.Filename))
			{
				if (imagesMetaSwap.ReplacedWithCanonical)
				{
					Match match = ImagesMetaFilenameRx("platform:/levels/gta5/minimap.rpf").Match(xml);
					if (match.Success)
					{
						string[] array = new string[5]
						{
							xml.Substring(0, match.Index),
							"<filename>",
							imagesMetaSwap.Filename,
							"</filename>",
							null
						};
						string text = xml;
						int num2 = match.Index + match.Length;
						array[4] = text.Substring(num2, text.Length - num2);
						xml = string.Concat(array);
					}
				}
				else if (!string.IsNullOrEmpty(imagesMetaSwap.ItemXml))
				{
					int num3 = xml.LastIndexOf("</dataFiles>", StringComparison.OrdinalIgnoreCase);
					if (num3 >= 0)
					{
						int num4 = xml.LastIndexOf('\n', num3) + 1;
						string text2 = xml;
						int num2 = num4;
						bool flag = string.IsNullOrWhiteSpace(text2.Substring(num2, num3 - num2));
						string value = (imagesMetaSwap.ItemXml.EndsWith('\n') ? imagesMetaSwap.ItemXml : (imagesMetaSwap.ItemXml + "\n"));
						xml = xml.Insert(flag ? num4 : num3, value);
					}
				}
			}
		}
		return xml;
	}

	internal static bool IsCanonicalHudArchive(string realPath)
	{
		return CanonicalHudArchives.Any((string p) => p.Equals(Norm(realPath), StringComparison.OrdinalIgnoreCase));
	}

	private static void DropReduxVectorTilesFromGeneric(IArchiveDirectory root, BackupState backup, string backupDir, IReadOnlyCollection<BigMapAnalyzer.PlanEntry> entries, ISet<string> touched)
	{
		HashSet<string> ours = new HashSet<string>(entries.Select((BigMapAnalyzer.PlanEntry e) => Norm(e.TargetPath)), StringComparer.OrdinalIgnoreCase);
		string[] genericHudArchives = GenericHudArchives;
		foreach (string host in genericHudArchives)
		{
			IReadOnlyCollection<string> readOnlyCollection = ListEntryNames(root, host);
			if (readOnlyCollection == null)
			{
				continue;
			}
			List<string> list = readOnlyCollection.Where((string n) => IsVectorTile(n) && !ours.Contains(Norm(host + "/" + n))).ToList();
			if (list.Count == 0)
			{
				continue;
			}
			foreach (string item in list)
			{
				string text = Norm(host + "/" + item);
				if (!backup.Entries.ContainsKey(text))
				{
					backup.Entries[text] = CaptureEntry(root, text, backupDir);
				}
			}
			backup.Save(backupDir);
			int dropped = 0;
			WalkTo(root, Norm(host + "/_").Split('/'), 0, (IArchiveDirectory dir, string _, bool _) =>
			{
				foreach (IArchiveFile item2 in (from f in dir.GetFiles()
					where IsVectorTile(f.Name) && !ours.Contains(Norm(host + "/" + f.Name))
					select f).ToList())
				{
					dir.DeleteFile(item2);
					dropped++;
				}
			}, touched, write: true);
			Trace.WriteLine($"[bigmap.redux-override] {host}: векторная карта редукса убрана ({dropped} .ydd, в бэкапе)");
		}
	}

	internal static void DropReduxVectorTilesForTest(IArchiveDirectory root, string backupDir, ISet<string> touched)
	{
		DropReduxVectorTilesFromGeneric(root, BackupState.Load(backupDir), backupDir, Array.Empty<BigMapAnalyzer.PlanEntry>(), touched);
	}

	internal static void RestoreBackupForTest(IArchiveDirectory root, string backupDir, ISet<string> touched)
	{
		RestoreEntries(root, BackupState.Load(backupDir), touched);
	}

	private static bool IsVectorTile(string name)
	{
		if (name.StartsWith("minimap", StringComparison.OrdinalIgnoreCase))
		{
			return name.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static string ResolvePlatform(string contentXmlPath)
	{
		return contentXmlPath.Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase);
	}

	internal static bool LooksLikeMinimapAsset(string fileName)
	{
		if (!fileName.StartsWith("minimap", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		if (fileName.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (!BigMapAnalyzer.CanonTiles.Any((string t) => t.Equals(fileName, StringComparison.OrdinalIgnoreCase)))
		{
			if (fileName.StartsWith("minimap_", StringComparison.OrdinalIgnoreCase))
			{
				return fileName.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
		return true;
	}

	private static IReadOnlyCollection<string>? ListEntryNames(IArchiveDirectory root, string path)
	{
		IReadOnlyCollection<string> result = Array.Empty<string>();
		try
		{
			WalkTo(root, path.Split('/'), 0, (IArchiveDirectory dir, string name, bool _) =>
			{
				if (!(dir.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
				{
					return;
				}
				result = null;
				using Stream stream = archiveBinaryFile.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				result = (from x in rageArchiveWrapper.Root.GetFiles()
					select x.Name).ToList();
			}, null, write: false);
		}
		catch (Exception ex)
		{
			Trace.WriteLine($"[bigmap.redux-override] {path}: {ex.GetType().Name}: {ex.Message}");
			return null;
		}
		return result;
	}

	private static byte[]? ReadEntryBytes(IArchiveDirectory root, string path)
	{
		byte[] result = null;
		WalkTo(root, path.Split('/'), 0, (IArchiveDirectory dir, string name, bool _) =>
		{
			IArchiveFile archiveFile = dir.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return;
			}
			using MemoryStream memoryStream = new MemoryStream();
			if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
			{
				using Stream stream = archiveBinaryFile.GetStream();
				stream.CopyTo(memoryStream);
			}
			else
			{
				archiveFile.Export(memoryStream);
			}
			result = memoryStream.ToArray();
		}, null, write: false);
		return result;
	}

	private static IEnumerable<string> ExtractUpdateRpfPaths(string contentXml)
	{
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		int i = 0;
		while (true)
		{
			int num;
			i = (num = contentXml.IndexOf("update:/", i, StringComparison.OrdinalIgnoreCase));
			if (num >= 0)
			{
				int num2 = i + "update:/".Length;
				int num3 = contentXml.IndexOfAny(new char[5] { '<', '"', ' ', '\r', '\n' }, num2);
				if (num3 >= 0)
				{
					num = num2;
					string text = contentXml.Substring(num, num3 - num).Trim().Replace('\\', '/');
					i = num3;
					if (text.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && seen.Add(text))
					{
						yield return text;
					}
					continue;
				}
				break;
			}
			break;
		}
	}

	private static void WriteNestedBlob(string archivePath, string internalPath, byte[] bytes)
	{
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(archivePath);
		WalkTo(rageArchiveWrapper.Root, internalPath.Split('/'), 0, (IArchiveDirectory dir, string name, bool _) =>
		{
			if (dir.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile)
			{
				archiveBinaryFile.Import(new MemoryStream(bytes));
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.UncompressedSize = bytes.LongLength;
			}
		}, null, write: true);
		rageArchiveWrapper.Flush();
	}

	private static List<string> RootFileNames(string archivePath)
	{
		using FileStream stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read);
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, Path.GetFileName(archivePath), leaveOpen: true);
		return (from f in rageArchiveWrapper.Root.GetFiles()
			select f.Name).ToList();
	}

	private static Dictionary<string, byte[]> ReadPackMapRpfEntries(string packageDir, IReadOnlyList<BigMapAnalyzer.PlanEntry> entries)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		BigMapAnalyzer.PlanEntry planEntry = entries.FirstOrDefault((BigMapAnalyzer.PlanEntry e) => e.TargetPath.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase));
		if ((object)planEntry == null)
		{
			return dictionary;
		}
		string text = SafePath.ResolveInside(packageDir, planEntry.SourceRel, Loc.T("misc.mapPackageFile"));
		if (!File.Exists(text))
		{
			return dictionary;
		}
		string text2 = NgContainer.MakeReadableCopy(text);
		string path = text2 ?? text;
		try
		{
			using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, Path.GetFileName(path), leaveOpen: true);
			IArchiveFile[] files = rageArchiveWrapper.Root.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				try
				{
					using MemoryStream memoryStream = new MemoryStream();
					archiveFile.Export(memoryStream);
					dictionary[archiveFile.Name] = memoryStream.ToArray();
				}
				catch
				{
				}
			}
			return dictionary;
		}
		finally
		{
			NgContainer.DropCopy(text2);
		}
	}

	private static bool IsCornerTile(string name)
	{
		if (name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
		{
			return LooksLikeMinimapAsset(name);
		}
		return false;
	}

	internal static List<BigMapAnalyzer.PlanEntry> ExpandWholeGeneric(List<BigMapAnalyzer.PlanEntry> entries, string packageDir)
	{
		string key = Norm("x64/data/cdimages/scaleform_generic.rpf");
		BigMapAnalyzer.PlanEntry whole = entries.FirstOrDefault((BigMapAnalyzer.PlanEntry e) => Norm(e.TargetPath) == key);
		if ((object)whole == null)
		{
			return entries;
		}
		try
		{
			string path = SafePath.ResolveInside(packageDir, whole.SourceRel, Loc.T("misc.mapPackageFile"));
			Directory.CreateDirectory(Path.Combine(packageDir, "_generic_tiles"));
			List<BigMapAnalyzer.PlanEntry> list = new List<BigMapAnalyzer.PlanEntry>();
			using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, "scaleform_generic.rpf", leaveOpen: true);
				IArchiveFile[] files = rageArchiveWrapper.Root.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					if (IsCornerTile(archiveFile.Name))
					{
						using MemoryStream memoryStream = new MemoryStream();
						archiveFile.Export(memoryStream);
						string text = archiveFile.Name.ToLowerInvariant();
						File.WriteAllBytes(Path.Combine(packageDir, "_generic_tiles", text), memoryStream.ToArray());
						list.Add(new BigMapAnalyzer.PlanEntry("_generic_tiles/" + text, "x64/data/cdimages/scaleform_generic.rpf/" + text, memoryStream.Length, ""));
					}
				}
			}
			if (list.Count == 0)
			{
				Trace.WriteLine("[bigmap] целый scaleform_generic.rpf без тайлов - кладём целиком");
				return entries;
			}
			Trace.WriteLine($"[bigmap] целый scaleform_generic.rpf пакета -> {list.Count} тайлов, HUD редукса не трогаем");
			return entries.Where((BigMapAnalyzer.PlanEntry e) => (object)e != whole).Concat(list).ToList();
		}
		catch (Exception ex)
		{
			Trace.WriteLine("[bigmap] тайлы из scaleform_generic.rpf не достались, кладём целиком: " + ex.Message);
			return entries;
		}
	}

	internal static List<BigMapAnalyzer.PlanEntry> ExpandMapRpfTiles(List<BigMapAnalyzer.PlanEntry> entries, string packageDir)
	{
		string genericPrefix = Norm("x64/data/cdimages/scaleform_generic.rpf") + "/";
		if (entries.Any((BigMapAnalyzer.PlanEntry e) => Norm(e.TargetPath).StartsWith(genericPrefix, StringComparison.Ordinal) && IsCornerTile(Path.GetFileName(e.TargetPath))))
		{
			return entries;
		}
		BigMapAnalyzer.PlanEntry planEntry = entries.FirstOrDefault((BigMapAnalyzer.PlanEntry e) => Norm(e.TargetPath) == Norm("x64/levels/gta5/minimap.rpf")) ?? entries.FirstOrDefault((BigMapAnalyzer.PlanEntry e) => Norm(e.TargetPath) == Norm("x64/levels/gta5/spexvector.rpf"));
		if ((object)planEntry == null)
		{
			return entries;
		}
		string text = null;
		try
		{
			string text2 = SafePath.ResolveInside(packageDir, planEntry.SourceRel, Loc.T("misc.mapPackageFile"));
			if (!File.Exists(text2))
			{
				return entries;
			}
			text = NgContainer.MakeReadableCopy(text2);
			List<BigMapAnalyzer.PlanEntry> list = new List<BigMapAnalyzer.PlanEntry>();
			using (FileStream stream = new FileStream(text ?? text2, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, Path.GetFileName(planEntry.TargetPath), leaveOpen: true);
				IArchiveFile[] files = rageArchiveWrapper.Root.GetFiles();
				foreach (IArchiveFile f in files)
				{
					if (BigMapAnalyzer.CanonTiles.Any((string t) => t.Equals(f.Name, StringComparison.OrdinalIgnoreCase)))
					{
						using MemoryStream memoryStream = new MemoryStream();
						f.Export(memoryStream);
						string text3 = f.Name.ToLowerInvariant();
						Directory.CreateDirectory(Path.Combine(packageDir, "_maprpf_tiles"));
						File.WriteAllBytes(Path.Combine(packageDir, "_maprpf_tiles", text3), memoryStream.ToArray());
						list.Add(new BigMapAnalyzer.PlanEntry("_maprpf_tiles/" + text3, "x64/data/cdimages/scaleform_generic.rpf/" + text3, memoryStream.Length, ""));
					}
				}
			}
			if (list.Count == 0)
			{
				return entries;
			}
			Trace.WriteLine($"[bigmap] растр паузы только в {Path.GetFileName(planEntry.TargetPath)} пакета -> {list.Count} тайлов в scaleform_generic.rpf");
			return entries.Concat(list).ToList();
		}
		catch (Exception ex)
		{
			Trace.WriteLine("[bigmap] тайлы из карты пакета не достались, ставим без них: " + ex.Message);
			return entries;
		}
		finally
		{
			NgContainer.DropCopy(text);
		}
	}

	private static void SplitWholeGenericBackup(BackupState backup)
	{
		string key = Norm("x64/data/cdimages/scaleform_generic.rpf");
		if (!backup.Entries.TryGetValue(key, out BackupEntry value))
		{
			return;
		}
		string text = backup.PendingDir ?? throw new InvalidOperationException("backup dir not set");
		string text2 = ((value.Existed && value.BlobFile != null) ? Path.Combine(text, value.BlobFile) : null);
		int num = 0;
		try
		{
			if (text2 != null && File.Exists(text2))
			{
				using FileStream stream = new FileStream(text2, FileMode.Open, FileAccess.Read, FileShare.Read);
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, "scaleform_generic.rpf", leaveOpen: true);
				IArchiveFile[] files = rageArchiveWrapper.Root.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					if (IsCornerTile(archiveFile.Name))
					{
						string text3 = Norm("x64/data/cdimages/scaleform_generic.rpf/" + archiveFile.Name);
						if (!backup.Entries.ContainsKey(text3))
						{
							backup.Entries[text3] = CaptureEntry(rageArchiveWrapper.Root, archiveFile.Name, text, text3);
							num++;
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			Trace.WriteLine("[bigmap] снимок целого scaleform_generic.rpf не разобрался: " + ex.Message);
		}
		backup.Entries.Remove(key);
		backup.Save(text);
		if (text2 != null)
		{
			try
			{
				File.Delete(text2);
			}
			catch
			{
			}
		}
		Trace.WriteLine($"[bigmap] бэкап: целый scaleform_generic.rpf -> {num} тайлов");
	}

	private static IEnumerable<string> AllCanonicalTargets()
	{
		yield return "x64/levels/gta5/minimap.rpf";
		yield return "x64/levels/gta5/spexvector.rpf";
		yield return "common/data/levels/gta5/images.meta";
		yield return "common/data/images.meta";
		yield return "x64/data/tune/minimap.ymt";
		yield return "common/data/ui/mapzoomdata.meta";
		string[] canonTiles = BigMapAnalyzer.CanonTiles;
		foreach (string text in canonTiles)
		{
			yield return "x64/data/cdimages/scaleform_generic.rpf/" + text;
		}
		yield return "x64/patch/data/cdimages/scaleform_minimap.rpf/minimap_main_map.gfx";
		yield return "x64/patch/data/cdimages/scaleform_minimap.rpf/int3232302352.gfx";
	}

	private static BackupEntry CaptureEntry(IArchiveDirectory root, string targetPath, string backupDir, string? blobKey = null)
	{
		BackupEntry result = new BackupEntry
		{
			Existed = false
		};
		WalkTo(root, Norm(targetPath).Split('/'), 0, (IArchiveDirectory dir, string name, bool _) =>
		{
			IArchiveFile archiveFile = dir.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return;
			}
			Directory.CreateDirectory(backupDir);
			string text = "blob_" + Norm(blobKey ?? targetPath).Replace('/', '_') + ".bin";
			using MemoryStream memoryStream = new MemoryStream();
			if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
			{
				using Stream stream = archiveBinaryFile.GetStream();
				stream.CopyTo(memoryStream);
			}
			else
			{
				archiveFile.Export(memoryStream);
			}
			File.WriteAllBytes(Path.Combine(backupDir, text), memoryStream.ToArray());
			result.Existed = true;
			result.BlobFile = text;
			if (archiveFile is IArchiveBinaryFile archiveBinaryFile2)
			{
				result.Kind = "binary";
				result.IsCompressed = archiveBinaryFile2.IsCompressed;
				result.IsEncrypted = archiveBinaryFile2.IsEncrypted;
				result.UncompressedSize = (uint)archiveBinaryFile2.UncompressedSize;
			}
			else
			{
				result.Kind = "resource";
			}
		}, null, write: false);
		return result;
	}

	private static void SeedBackupFromClean(BackupState backup, string cleanRpfPath, IEnumerable<string> targets)
	{
		using FileStream stream = new FileStream(cleanRpfPath, FileMode.Open, FileAccess.Read, FileShare.Read);
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, "update.rpf", leaveOpen: true);
		string backupDir = backup.PendingDir ?? throw new InvalidOperationException("backup dir not set");
		foreach (string target in targets)
		{
			if (!backup.Entries.ContainsKey(Norm(target)))
			{
				backup.Entries[Norm(target)] = CaptureEntry(rageArchiveWrapper.Root, target, backupDir);
			}
		}
	}

	private static string Norm(string p)
	{
		return p.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
	}

	private static IArchiveFile? FindPlainFile(IArchiveDirectory root, string path)
	{
		string[] parts = Norm(path).Split('/');
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			archiveDirectory = archiveDirectory?.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		return archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
	}

	private static void UpsertFile(IArchiveDirectory root, string path, byte[] bytes, ISet<string> touched)
	{
		WalkTo(root, Norm(path).Split('/'), 0, (IArchiveDirectory dir, string name, bool _) =>
		{
			UpsertInDirectory(dir, name, bytes);
		}, touched, write: true);
		string text = Norm(path).Split('/')[^1];
		if (text.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && IsOpenRpf(bytes))
		{
			touched.Add(text);
		}
	}

	private static bool IsOpenRpf(byte[] b)
	{
		if (b.Length < 16)
		{
			return false;
		}
		uint num = BitConverter.ToUInt32(b, 12);
		if (num != 0)
		{
			return num == 1313165391;
		}
		return true;
	}

	private static void RestoreEntries(IArchiveDirectory root, BackupState backup, ISet<string> touched)
	{
		foreach (KeyValuePair<string, BackupEntry> entry in backup.Entries)
		{
			var (text2, e) = entry;
			if (e.Existed)
			{
				byte[] blob = File.ReadAllBytes(Path.Combine(backup.PendingDir, e.BlobFile));
				WalkTo(root, text2.Split('/'), 0, (IArchiveDirectory dir, string name, bool _) =>
				{
					RestoreInDirectory(dir, name, blob, e);
				}, touched, write: true);
				continue;
			}
			WalkTo(root, text2.Split('/'), 0, (IArchiveDirectory dir, string name, bool _) =>
			{
				IArchiveFile archiveFile = dir.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
				if (archiveFile != null)
				{
					dir.DeleteFile(archiveFile);
				}
			}, touched, write: true);
		}
	}

	private static void WalkTo(IArchiveDirectory dir, string[] parts, int index, Action<IArchiveDirectory, string, bool> callback, ISet<string>? touched, bool write, bool insideNested = false)
	{
		string part = parts[index];
		if (index == parts.Length - 1)
		{
			callback(dir, part, insideNested);
			return;
		}
		IArchiveDirectory archiveDirectory = dir.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			WalkTo(archiveDirectory, parts, index + 1, callback, touched, write, insideNested);
		}
		else if (part.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			if (dir.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(part, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile)
			{
				using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(archiveBinaryFile.GetStream(), archiveBinaryFile.Name, leaveOpen: true))
				{
					WalkTo(rageArchiveWrapper.Root, parts, index + 1, callback, touched, write, insideNested: true);
					if (write)
					{
						rageArchiveWrapper.Flush();
						touched?.Add(archiveBinaryFile.Name);
					}
					return;
				}
			}
			if (write)
			{
				throw new FileNotFoundException(Loc.T("error.nestedRpfNotFound", ("name", part)));
			}
		}
		else if (write)
		{
			IArchiveDirectory archiveDirectory2 = dir.CreateDirectory();
			archiveDirectory2.Name = part;
			WalkTo(archiveDirectory2, parts, index + 1, callback, touched, write, insideNested);
		}
	}

	private static void UpsertInDirectory(IArchiveDirectory dir, string name, byte[] bytes)
	{
		bool flag = bytes.Length >= 4 && bytes[0] == 82 && bytes[1] == 83 && bytes[2] == 67;
		IArchiveFile archiveFile = dir.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
		if (archiveFile is IArchiveResourceFile archiveResourceFile)
		{
			archiveResourceFile.Import(new MemoryStream(bytes));
		}
		else if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
		{
			archiveBinaryFile.Import(new MemoryStream(bytes));
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.UncompressedSize = (uint)bytes.Length;
		}
		else if (flag)
		{
			IArchiveResourceFile archiveResourceFile2 = dir.CreateResourceFile();
			archiveResourceFile2.Name = name;
			archiveResourceFile2.Import(new MemoryStream(bytes));
		}
		else
		{
			IArchiveBinaryFile archiveBinaryFile2 = dir.CreateBinaryFile();
			archiveBinaryFile2.Name = name;
			archiveBinaryFile2.Import(new MemoryStream(bytes));
			archiveBinaryFile2.IsCompressed = false;
			archiveBinaryFile2.IsEncrypted = false;
			archiveBinaryFile2.UncompressedSize = (uint)bytes.Length;
		}
	}

	private static void RestoreInDirectory(IArchiveDirectory dir, string name, byte[] rawBytes, BackupEntry meta)
	{
		IArchiveFile archiveFile = dir.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
		if (meta.Kind == "resource")
		{
			if (archiveFile is IArchiveResourceFile archiveResourceFile)
			{
				archiveResourceFile.Import(new MemoryStream(rawBytes));
				return;
			}
			if (archiveFile != null)
			{
				dir.DeleteFile(archiveFile);
			}
			IArchiveResourceFile archiveResourceFile2 = dir.CreateResourceFile();
			archiveResourceFile2.Name = name;
			archiveResourceFile2.Import(new MemoryStream(rawBytes));
			return;
		}
		if (archiveFile != null && !(archiveFile is IArchiveBinaryFile))
		{
			dir.DeleteFile(archiveFile);
			archiveFile = null;
		}
		IArchiveBinaryFile archiveBinaryFile = (archiveFile as IArchiveBinaryFile) ?? dir.CreateBinaryFile();
		if (archiveFile == null)
		{
			archiveBinaryFile.Name = name;
		}
		archiveBinaryFile.Import(new MemoryStream(rawBytes));
		SetRawHeader(archiveBinaryFile, rawBytes.Length, meta.IsCompressed, meta.UncompressedSize);
		archiveBinaryFile.IsEncrypted = meta.IsEncrypted;
	}

	internal static void SetRawHeader(IArchiveBinaryFile b, long rawLength, bool compressed, long uncompressedSize)
	{
		b.IsCompressed = false;
		b.UncompressedSize = rawLength;
		if (compressed)
		{
			b.IsCompressed = true;
			b.UncompressedSize = uncompressedSize;
		}
	}
}
