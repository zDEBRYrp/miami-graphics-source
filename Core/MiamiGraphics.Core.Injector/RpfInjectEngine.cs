using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.Services.Mapping;
using MiamiGraphics.Core.Services.SvoyRedux;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Injector;

public class RpfInjectEngine
{
	private readonly string _gtaRootPath;

	private long _sanitizeMs;

	private long _sanitizeRemoved;

	private long _sanitizeShrunk;

	private long _sanitizePacks;

	private Func<uint, bool>? _knownItyp;

	internal const string UpdateRpfRelative = "update\\update.rpf";

	public string? LastError { get; private set; }

	public (long Ms, long Removed, long Shrunk, long Packs) SanitizeStats => (Ms: Interlocked.Read(in _sanitizeMs), Removed: Interlocked.Read(in _sanitizeRemoved), Shrunk: Interlocked.Read(in _sanitizeShrunk), Packs: Interlocked.Read(in _sanitizePacks));

	public RpfInjectEngine(string gtaRootPath)
	{
		_gtaRootPath = gtaRootPath;
	}

	public bool InjectPatch(string patchDirectory)
	{
		LastError = null;
		string text = Path.Combine(patchDirectory, "manifest.json");
		if (!File.Exists(text))
		{
			SetError(Loc.T("error.manifestNotFound", ("path", text)));
			return false;
		}
		JsonSerializerOptions jsonSerializerOptions = new JsonSerializerOptions
		{
			PropertyNameCaseInsensitive = true
		};
		jsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
		DiffManifest diffManifest = JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(text), jsonSerializerOptions);
		if (diffManifest == null || diffManifest.Actions == null || diffManifest.Actions.Count == 0)
		{
			Console.WriteLine("[Injector] Манифест пуст. Нет действий для инжекта.");
			return true;
		}
		Dictionary<string, List<PatchAction>> dictionary = GroupActionsByRootRpf(diffManifest.Actions);
		bool result = true;
		_knownItyp = BuildKnownItyps(diffManifest.Actions, patchDirectory);
		TailLayerScope tailLayerScope = TailLayerScope.ForGame(_gtaRootPath);
		if (tailLayerScope != null)
		{
			return CaptureIntoLayer(tailLayerScope, diffManifest.Actions, patchDirectory);
		}
		foreach (KeyValuePair<string, List<PatchAction>> item in dictionary)
		{
			string key = item.Key;
			string fullPath = "";
			string error = "не .rpf";
			if (!key.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !SafePath.TryResolveInside(_gtaRootPath, key, out fullPath, out error))
			{
				Console.WriteLine("[Injector] корневой архив '" + key + "' отклонён: " + error);
				SetError(Loc.T("error.patchRootArchiveRejected", ("path", key)));
				result = false;
				continue;
			}
			if (!File.Exists(fullPath))
			{
				SetError(Loc.T("error.rootArchiveNotFound", ("path", fullPath)));
				result = false;
				continue;
			}
			Console.WriteLine("\n[Injector] >>> Запуск Smart Rebuild для: " + key);
			if (InjectSmartRebuild(fullPath, item.Value, patchDirectory))
			{
				if (!FixArchive(fullPath))
				{
					SetError(Loc.T("error.archiveFixFailedRoot", ("file", key)));
					result = false;
				}
				else if (!VerifyAndRepairPlainWrites(fullPath, item.Value, patchDirectory))
				{
					result = false;
				}
				if (!UpdateRpfLimits.IsUpdateRpf(fullPath))
				{
					continue;
				}
				string text2 = UpdateRpfLimits.Describe(fullPath);
				if (text2.Length > 0)
				{
					Console.WriteLine("[Injector] " + text2);
				}
				DeclarationCheck declarationCheck = UpdateRpfDeclarationCheck.Run(fullPath);
				if (declarationCheck.Error.Length > 0)
				{
					Console.WriteLine("[Injector] сверка объявлений не отработала: " + declarationCheck.Error);
				}
				else if (!declarationCheck.Ok)
				{
					Console.WriteLine($"[Injector] в content.xml объявлено, но в архиве нет ({declarationCheck.Missing.Count} из {declarationCheck.Declared.Count}): {string.Join(", ", declarationCheck.Missing.Take(8))}");
					ContentXmlRepairResult contentXmlRepairResult = ContentXmlRepair.Run(fullPath);
					if (contentXmlRepairResult.Changed)
					{
						Console.WriteLine($"[Injector] content.xml починен, снято объявлений: {contentXmlRepairResult.Removed.Count} ({string.Join(", ", contentXmlRepairResult.Removed.Take(8))})" + ((contentXmlRepairResult.Left.Count > 0) ? $"; осталось незакрытых: {contentXmlRepairResult.Left.Count}" : ""));
					}
					else if (contentXmlRepairResult.Error.Length > 0)
					{
						Console.WriteLine("[Injector] починить content.xml не вышло: " + contentXmlRepairResult.Error);
					}
				}
			}
			else
			{
				result = false;
			}
		}
		return result;
	}

	public bool InjectSmartRebuild(string sourceArchivePath, List<PatchAction> actions, string patchDirectory)
	{
		RemoveReadOnly(sourceArchivePath);
		CoreReduxState.BeforeLegacyReplace(sourceArchivePath);
		string text = sourceArchivePath + ".hnt_temp";
		string text2 = sourceArchivePath + ".bak";
		Dictionary<string, PatchAction> actionMap = BuildActionMap(actions);
		try
		{
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(sourceArchivePath))
			{
				RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Create(text);
				Console.WriteLine("[Injector] Пересборка файлового дерева...");
				RebuildDirectory(rageArchiveWrapper.Root, rageArchiveWrapper2.Root, "", actionMap, patchDirectory);
				rageArchiveWrapper2.FileName = Path.GetFileName(text);
				rageArchiveWrapper2.archive_.Encryption = RageArchiveEncryption7.None;
				Console.WriteLine("[Injector] Сохранение нового архива...");
				rageArchiveWrapper2.Flush();
				rageArchiveWrapper2.Dispose();
			}
			try
			{
				if (File.Exists(text2))
				{
					File.Delete(text2);
				}
			}
			catch
			{
			}
			AtomicFile.FlushToDisk(text);
			MoveOverwriteWhenReleased(text, sourceArchivePath);
			return true;
		}
		catch (Exception ex)
		{
			string text3 = DiskFaultHint(ex, sourceArchivePath);
			if (text3 != null)
			{
				Console.WriteLine($"[Injector] Rebuild '{sourceArchivePath}': {ex.GetType().Name}: {ex.Message}");
			}
			SetError(text3 ?? Loc.T("error.rebuildFailed", ("archive", sourceArchivePath), ("detail", ex.GetType().Name + ": " + ex.Message)));
			try
			{
				if (File.Exists(text2) && !File.Exists(sourceArchivePath))
				{
					File.Move(text2, sourceArchivePath);
				}
			}
			catch (Exception ex2)
			{
				SetError(LastError + Loc.T("error.tempRollbackFailedSuffix", ("detail", ex2.GetType().Name + ": " + ex2.Message)));
			}
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
			catch
			{
			}
			return false;
		}
	}

	internal static void MoveOverwriteWhenReleased(string source, string dest, int budgetMs = 60000)
	{
		FileSwap.MoveOverwriteWhenReleased(source, dest, budgetMs);
	}

	private void RebuildDirectory(IArchiveDirectory sourceDir, IArchiveDirectory destDir, string currentPath, Dictionary<string, PatchAction> actionMap, string patchDirectory)
	{
		List<string> list = new List<string>();
		if (sourceDir != null)
		{
			list.AddRange(from archiveDirectory2 in sourceDir.GetDirectories()
				select archiveDirectory2.Name);
		}
		IEnumerable<string> enumerable = from x in actionMap
			where x.Value.Type == ActionType.Import && x.Key.StartsWith(currentPath, StringComparison.OrdinalIgnoreCase) && x.Key.Length > currentPath.Length
			select GetNextFolder(x.Key, currentPath) into value2
			where !string.IsNullOrEmpty(value2)
			select value2;
		List<string> list2 = new List<string>();
		foreach (string d in enumerable)
		{
			if (d.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				bool num = sourceDir?.GetFiles().Any((IArchiveFile f) => f.Name.Equals(d, StringComparison.OrdinalIgnoreCase)) ?? false;
				bool flag = actionMap.ContainsKey(currentPath + d.ToLower());
				if (!num && !flag && !list2.Contains(d, StringComparer.OrdinalIgnoreCase))
				{
					list2.Add(d);
				}
			}
			else if (!list.Contains(d, StringComparer.OrdinalIgnoreCase))
			{
				list.Add(d);
			}
		}
		foreach (string dirName in list.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			IArchiveDirectory sourceDir2 = sourceDir?.GetDirectories().FirstOrDefault((IArchiveDirectory archiveDirectory2) => archiveDirectory2.Name.Equals(dirName, StringComparison.OrdinalIgnoreCase));
			IArchiveDirectory archiveDirectory = destDir.CreateDirectory();
			archiveDirectory.Name = dirName;
			RebuildDirectory(sourceDir2, archiveDirectory, currentPath + dirName.ToLower() + "/", actionMap, patchDirectory);
		}
		List<string> list3 = new List<string>();
		if (sourceDir != null)
		{
			IArchiveFile[] files = sourceDir.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				string text = currentPath + archiveFile.Name.ToLower();
				list3.Add(archiveFile.Name.ToLower());
				if (actionMap.TryGetValue(text, out PatchAction value))
				{
					if (value.Type == ActionType.Delete)
					{
						string deletedRpfPrefix = text + "/";
						if (archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && actionMap.Any((KeyValuePair<string, PatchAction> x) => x.Key.StartsWith(deletedRpfPrefix, StringComparison.OrdinalIgnoreCase) && (x.Value.Type == ActionType.Replace || x.Value.Type == ActionType.Import)))
						{
							Console.WriteLine("[Injector] Delete '" + text + "' отменён: в манифесте есть вложенные правки внутри - ванильный rpf оставлен базой, правки применяются поверх.");
							CopyFile(archiveFile, destDir, text, actionMap, patchDirectory);
						}
						else
						{
							Console.ForegroundColor = ConsoleColor.Magenta;
							Console.WriteLine("[Injector] Удален: " + text);
							Console.ResetColor();
						}
						continue;
					}
					if (value.Type == ActionType.Replace || value.Type == ActionType.Import)
					{
						if (!TryAddModdedRpfMergingNestedActions(destDir, archiveFile.Name, value, text, actionMap, patchDirectory))
						{
							AddModdedFile(destDir, archiveFile.Name, value, patchDirectory, archiveFile as IArchiveBinaryFile);
						}
						continue;
					}
				}
				CopyFile(archiveFile, destDir, text, actionMap, patchDirectory);
			}
		}
		foreach (string item in list2)
		{
			CreateNestedRpfFromImports(destDir, item, currentPath + item.ToLower() + "/", actionMap, patchDirectory);
		}
		foreach (KeyValuePair<string, PatchAction> item2 in actionMap.Where((KeyValuePair<string, PatchAction> x) => x.Value.Type == ActionType.Import && GetParentPath(x.Key).Equals(currentPath, StringComparison.OrdinalIgnoreCase)))
		{
			string fileName = GetFileName(item2.Key);
			if (!list3.Contains(fileName, StringComparer.OrdinalIgnoreCase) && !TryAddModdedRpfMergingNestedActions(destDir, fileName, item2.Value, item2.Key, actionMap, patchDirectory))
			{
				AddModdedFile(destDir, fileName, item2.Value, patchDirectory, null);
			}
		}
	}

	private void CreateNestedRpfFromImports(IArchiveDirectory destDir, string name, string nestedPrefix, Dictionary<string, PatchAction> actionMap, string patchDirectory)
	{
		int num = Enumerable.Count(actionMap, (KeyValuePair<string, PatchAction> x) => x.Key.StartsWith(nestedPrefix, StringComparison.OrdinalIgnoreCase) && x.Value.Type == ActionType.Import);
		if (num == 0)
		{
			return;
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_newrpf_" + Guid.NewGuid().ToString("N"));
		string text2 = SafePath.ResolveLeafInside(text, name, Loc.T("misc.patchNestedRpfName"));
		try
		{
			Directory.CreateDirectory(text);
			using (FileStream stream = new FileStream(text2, FileMode.Create, FileAccess.ReadWrite))
			{
				RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Create(stream, name);
				RebuildDirectory(null, rageArchiveWrapper.Root, nestedPrefix, actionMap, patchDirectory);
				rageArchiveWrapper.FileName = name;
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
				rageArchiveWrapper.Dispose();
			}
			if (!FixArchive(text2))
			{
				throw new InvalidOperationException(Loc.T("error.archiveFixFailedNested", ("file", name)));
			}
			IArchiveBinaryFile archiveBinaryFile = destDir.CreateBinaryFile();
			archiveBinaryFile.Name = name;
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.UncompressedSize = (uint)new FileInfo(text2).Length;
			using (FileStream stream2 = new FileStream(text2, FileMode.Open, FileAccess.Read))
			{
				archiveBinaryFile.Import(stream2);
			}
			Console.WriteLine($"  -> Создан вложенный RPF: {name} (файлов внутри: {num})");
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

	private bool TryAddModdedRpfMergingNestedActions(IArchiveDirectory destDir, string name, PatchAction action, string path, Dictionary<string, PatchAction> actionMap, string patchDirectory)
	{
		if (!name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		string nestedPrefix = path + "/";
		if (!actionMap.Keys.Any((string k) => k.StartsWith(nestedPrefix, StringComparison.OrdinalIgnoreCase)))
		{
			return false;
		}
		if (!SafePath.TryResolveInside(patchDirectory, action.SourcePath, out string fullPath, out string _))
		{
			return false;
		}
		if (!File.Exists(fullPath))
		{
			return false;
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_nested_" + Guid.NewGuid().ToString("N"));
		string text2 = SafePath.ResolveLeafInside(text, name, Loc.T("misc.patchNestedRpfName"));
		try
		{
			Directory.CreateDirectory(text);
			using (FileStream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read))
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, name);
				using FileStream stream2 = new FileStream(text2, FileMode.Create, FileAccess.ReadWrite);
				RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Create(stream2, name);
				RebuildDirectory(rageArchiveWrapper.Root, rageArchiveWrapper2.Root, nestedPrefix, actionMap, patchDirectory);
				rageArchiveWrapper2.FileName = name;
				rageArchiveWrapper2.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper2.Flush();
				rageArchiveWrapper2.Dispose();
			}
			if (!FixArchive(text2))
			{
				throw new InvalidOperationException(Loc.T("error.archiveFixFailedNestedMerge", ("file", name)));
			}
			IArchiveBinaryFile archiveBinaryFile = destDir.CreateBinaryFile();
			archiveBinaryFile.Name = name;
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.UncompressedSize = (uint)new FileInfo(text2).Length;
			using (FileStream stream3 = new FileStream(text2, FileMode.Open, FileAccess.Read))
			{
				archiveBinaryFile.Import(stream3);
			}
			Console.WriteLine("  -> Заменен (RPF целиком + вложенные правки поверх): " + name);
			return true;
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[Injector] WARN: merge вложенных правок в '{path}' не удался ({ex.GetType().Name}: {ex.Message}) - целиковая замена без вложенных правок.");
			return false;
		}
		finally
		{
			try
			{
				if (Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	private void CopyFile(IArchiveFile file, IArchiveDirectory destDir, string path, Dictionary<string, PatchAction> actionMap, string patchDirectory)
	{
		bool flag = file.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase);
		bool flag2 = false;
		if (flag)
		{
			string rpfPrefix = path + "/";
			flag2 = actionMap.Keys.Any((string k) => k.StartsWith(rpfPrefix, StringComparison.OrdinalIgnoreCase));
		}
		if ((flag & flag2) && file is IArchiveBinaryFile archiveBinaryFile)
		{
			string text = Path.Combine(Path.GetTempPath(), "mg_nested_" + Guid.NewGuid().ToString("N"));
			string text2 = SafePath.ResolveLeafInside(text, file.Name, Loc.T("misc.patchNestedRpfName"));
			Directory.CreateDirectory(text);
			try
			{
				using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(archiveBinaryFile.GetStream(), file.Name))
				{
					using FileStream stream = new FileStream(text2, FileMode.Create, FileAccess.ReadWrite);
					RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Create(stream, file.Name);
					RebuildDirectory(rageArchiveWrapper.Root, rageArchiveWrapper2.Root, path + "/", actionMap, patchDirectory);
					rageArchiveWrapper2.FileName = file.Name;
					rageArchiveWrapper2.archive_.Encryption = RageArchiveEncryption7.None;
					rageArchiveWrapper2.Flush();
					rageArchiveWrapper2.Dispose();
				}
				if (!FixArchive(text2))
				{
					throw new InvalidOperationException(Loc.T("error.archiveFixFailedNested", ("file", file.Name)));
				}
				IArchiveBinaryFile archiveBinaryFile2 = destDir.CreateBinaryFile();
				archiveBinaryFile2.Name = file.Name;
				archiveBinaryFile2.IsCompressed = false;
				archiveBinaryFile2.IsEncrypted = false;
				archiveBinaryFile2.UncompressedSize = (uint)new FileInfo(text2).Length;
				using FileStream stream2 = new FileStream(text2, FileMode.Open, FileAccess.Read);
				archiveBinaryFile2.Import(stream2);
				return;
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
		if (file is IArchiveBinaryFile archiveBinaryFile3)
		{
			IArchiveBinaryFile archiveBinaryFile4 = destDir.CreateBinaryFile();
			archiveBinaryFile4.Name = file.Name;
			if (flag && TryRealignNestedRpf(archiveBinaryFile3, file.Name, path, out byte[] aligned))
			{
				archiveBinaryFile4.IsCompressed = false;
				archiveBinaryFile4.IsEncrypted = false;
				archiveBinaryFile4.UncompressedSize = aligned.Length;
				archiveBinaryFile4.Import(new MemoryStream(aligned));
			}
			else
			{
				archiveBinaryFile4.Import(archiveBinaryFile3.GetStream());
				archiveBinaryFile4.IsCompressed = archiveBinaryFile3.IsCompressed;
				archiveBinaryFile4.IsEncrypted = archiveBinaryFile3.IsEncrypted;
				archiveBinaryFile4.UncompressedSize = archiveBinaryFile3.UncompressedSize;
			}
		}
		else
		{
			if (!(file is IArchiveResourceFile archiveResourceFile))
			{
				return;
			}
			IArchiveResourceFile archiveResourceFile2 = destDir.CreateResourceFile();
			archiveResourceFile2.Name = file.Name;
			if (!(archiveResourceFile is RageArchiveResourceFileWrapper7 rageArchiveResourceFileWrapper) || !(archiveResourceFile2 is RageArchiveResourceFileWrapper7 rageArchiveResourceFileWrapper2))
			{
				using (MemoryStream memoryStream = new MemoryStream())
				{
					archiveResourceFile.Export(memoryStream);
					memoryStream.Position = 0L;
					archiveResourceFile2.Import(memoryStream);
					return;
				}
			}
			byte[] raw = rageArchiveResourceFileWrapper.ExportRawBytes(out var systemFlags, out var graphicsFlags);
			rageArchiveResourceFileWrapper2.ImportRaw(raw, systemFlags, graphicsFlags);
		}
	}

	private static bool TryRealignNestedRpf(IArchiveBinaryFile bin, string name, string path, out byte[] aligned)
	{
		aligned = Array.Empty<byte>();
		if (bin.IsCompressed || bin.IsEncrypted)
		{
			return false;
		}
		long uncompressedSize = bin.UncompressedSize;
		if (uncompressedSize <= 0 || uncompressedSize % 512 == 0L)
		{
			return false;
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_align_" + Guid.NewGuid().ToString("N"));
		if (!SafePath.TryResolveInside(text, name, out string fullPath, out string _) || name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0)
		{
			return false;
		}
		Directory.CreateDirectory(text);
		try
		{
			using (FileStream stream = new FileStream(fullPath, FileMode.Create, FileAccess.Write))
			{
				bin.Export(stream);
			}
			using (FileStream stream2 = new FileStream(fullPath, FileMode.Open, FileAccess.ReadWrite))
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream2, name, leaveOpen: true);
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
			}
			if (!ArchiveFixer.Fix(fullPath))
			{
				Console.WriteLine($"[Injector] {path}: рваный хвост ({uncompressedSize} байт), ArchiveFix не отработал - копирую как есть");
				return false;
			}
			byte[] array = File.ReadAllBytes(fullPath);
			RpfIntegrityProbe.Verdict verdict = RpfIntegrityProbe.CheckBytes(array, name);
			if (array.Length % 512 != 0 || !verdict.Ok)
			{
				Console.WriteLine($"[Injector] {path}: рваный хвост ({uncompressedSize} байт), выровненный архив не прошёл проверку ({(verdict.Ok ? ("длина " + array.Length) : verdict.Reason)}) - копирую как есть");
				return false;
			}
			Console.WriteLine($"[Injector] {path}: рваный хвост ({uncompressedSize} байт) - выровнен до {array.Length} и перешифрован");
			aligned = array;
			return true;
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[Injector] {path}: рваный хвост ({uncompressedSize} байт), выровнять не вышло ({ex.GetType().Name}: {ex.Message}) - копирую как есть");
			return false;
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

	private bool VerifyAndRepairPlainWrites(string archivePath, List<PatchAction> actions, string patchDirectory)
	{
		List<(string, string)> list = new List<(string, string)>();
		foreach (PatchAction action in actions)
		{
			if ((action.Type != ActionType.Replace && action.Type != ActionType.Import) || action.IsWholeReplaceNestedRpf)
			{
				continue;
			}
			string text = (action.TargetPath ?? "").Replace('\\', '/').TrimStart('/');
			if (text.Length == 0 || text.Split('/')[^1].EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !SafePath.TryResolveInside(patchDirectory, action.SourcePath, out string fullPath, out string _) || !File.Exists(fullPath))
			{
				continue;
			}
			byte[] array = new byte[4];
			using (FileStream fileStream = File.OpenRead(fullPath))
			{
				if (fileStream.Read(array, 0, 4) < 4)
				{
					continue;
				}
			}
			if (array[0] != 82 || array[1] != 83 || array[2] != 67)
			{
				list.Add((text, fullPath));
			}
		}
		if (list.Count == 0)
		{
			return true;
		}
		List<KeyValuePair<string, byte[]>> list2 = new List<KeyValuePair<string, byte[]>>();
		try
		{
			using FileStream stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, Path.GetFileName(archivePath), leaveOpen: true);
			foreach (var item2 in list)
			{
				string item = item2.Item1;
				byte[] array2 = File.ReadAllBytes(item2.Item2);
				byte[] array3 = ReadPlainFileBytes(rageArchiveWrapper.Root, item.Split('/'));
				if (array3 == null || array3.Length != array2.Length || !array3.AsSpan().SequenceEqual(array2))
				{
					if (list2.Count < 3)
					{
						Console.WriteLine($"[Injector.verify] {item}: в архиве {((array3 == null) ? "НЕТ" : array3.Length.ToString())}, в патче {array2.Length}");
					}
					list2.Add(new KeyValuePair<string, byte[]>(item, array2));
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[Injector] сверка груза не удалась: " + ex.GetType().Name + ": " + ex.Message);
			return true;
		}
		if (list2.Count == 0)
		{
			return true;
		}
		Console.WriteLine($"[Injector] пересборка не донесла {list2.Count} из {list.Count} файлов - дописываю");
		if (!PatchCustomizationSupport.ReplaceFilesInLiveArchive(archivePath, list2, out int appliedCount, out List<string> skippedPaths, addMissingPlainPaths: true) || appliedCount != list2.Count)
		{
			SetError(Loc.T("error.rebuildFailed", ("archive", archivePath), ("detail", (skippedPaths.Count > 0) ? Loc.T("error.rebuildPayloadIncompleteSkipped", ("applied", appliedCount), ("total", list2.Count), ("files", string.Join(", ", skippedPaths))) : Loc.T("error.rebuildPayloadIncomplete", ("applied", appliedCount), ("total", list2.Count)))));
			return false;
		}
		Console.WriteLine($"[Injector] дописано {appliedCount} файлов");
		return true;
	}

	private static byte[]? ReadPlainFileBytes(IArchiveDirectory root, string[] parts, int index = 0)
	{
		IArchiveDirectory archiveDirectory = root;
		while (index < parts.Length - 1)
		{
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[index], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 != null)
			{
				archiveDirectory = archiveDirectory2;
				index++;
				continue;
			}
			if (!(archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(parts[index], StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile) || !parts[index].EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			try
			{
				using Stream stream = archiveBinaryFile.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				return ReadPlainFileBytes(rageArchiveWrapper.Root, parts, index + 1);
			}
			catch
			{
				return null;
			}
		}
		IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
		if (archiveFile == null)
		{
			return null;
		}
		return RpfRealBytes.Get(archiveFile);
	}

	private bool CaptureIntoLayer(TailLayerScope scope, List<PatchAction> actions, string patchDirectory)
	{
		Dictionary<string, List<PatchAction>> dictionary = GroupActionsByRootRpf(actions);
		foreach (string key2 in dictionary.Keys)
		{
			if (!key2.Equals("update\\update.rpf", StringComparison.OrdinalIgnoreCase))
			{
				throw new NotSupportedException("tail.layer_other_root");
			}
		}
		if (!dictionary.TryGetValue("update\\update.rpf", out var value))
		{
			return true;
		}
		Dictionary<string, PatchAction> dictionary2 = BuildActionMap(value);
		SvoyLayerView view = scope.View;
		foreach (KeyValuePair<string, PatchAction> item in dictionary2)
		{
			item.Deconstruct(out var key, out var value2);
			string text = key;
			PatchAction patchAction = value2;
			string text2 = text.Replace('\\', '/').Trim('/');
			if (text2.Length == 0)
			{
				continue;
			}
			key = text2;
			int num = text2.LastIndexOf('/') + 1;
			string text3 = key.Substring(num, key.Length - num);
			bool flag = text3.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase);
			string nestedPrefix = text + "/";
			if (patchAction.Type == ActionType.Delete)
			{
				if ((!flag || !dictionary2.Any((KeyValuePair<string, PatchAction> x) => x.Key.StartsWith(nestedPrefix, StringComparison.OrdinalIgnoreCase) && (x.Value.Type == ActionType.Replace || x.Value.Type == ActionType.Import))) && view.Exists(text2))
				{
					view.DeleteDeep(text2);
				}
			}
			else
			{
				if (patchAction.Type != ActionType.Replace && patchAction.Type != ActionType.Import)
				{
					continue;
				}
				if (flag && dictionary2.Keys.Any((string k) => k.StartsWith(nestedPrefix, StringComparison.OrdinalIgnoreCase)))
				{
					throw new NotSupportedException("tail.layer_nested_merge");
				}
				if (!view.ArchivesOnPathExist(text2))
				{
					throw new NotSupportedException("tail.layer_new_nested");
				}
				bool flag2 = view.Exists(text2);
				if (!SafePath.TryResolveInside(patchDirectory, patchAction.SourcePath, out string fullPath, out string error))
				{
					SetError(Loc.T("error.manifestFileOutsidePatchWhy", ("path", patchAction.SourcePath), ("why", error)));
					throw new InvalidOperationException(Loc.T("error.manifestFileOutsidePatch", ("path", patchAction.SourcePath)));
				}
				if (!File.Exists(fullPath))
				{
					SetError(Loc.T("error.manifestFileMissingOnDiskPath", ("path", fullPath)));
					throw new FileNotFoundException(Loc.T("error.manifestFileMissingOnDisk"), fullPath);
				}
				byte[] array = PrepareModdedBytes(text3, patchAction, fullPath);
				bool flag3 = array.Length >= 4 && array[0] == 82 && array[1] == 83 && array[2] == 67;
				if (patchAction.Type == ActionType.Replace && !flag2)
				{
					if ((flag3 | flag) || patchAction.IsWholeReplaceNestedRpf)
					{
						continue;
					}
					if (text2.Split('/')[..^1].Any((string x) => x.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)))
					{
						throw new NotSupportedException("tail.layer_replace_missing_nested");
					}
				}
				bool compressed = !flag3 && !flag && (!flag2 || view.CompressedAt(text2) != false);
				view.PutDeep(text2, array, compressed);
			}
		}
		scope.Captured();
		return true;
	}

	private byte[] PrepareModdedBytes(string name, PatchAction action, string physicalSourcePath)
	{
		byte[] array = File.ReadAllBytes(physicalSourcePath);
		if (action.Type == ActionType.Import && !action.PreserveAsIs && name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			try
			{
				List<string> list = new List<string>();
				List<string> list2 = new List<string>();
				Stopwatch stopwatch = Stopwatch.StartNew();
				byte[] array2 = array;
				array = ModPackSanitizer.Sanitize(array, name, out List<string> removed, seal: true, null, list, list2, _knownItyp);
				Interlocked.Add(ref _sanitizeMs, stopwatch.ElapsedMilliseconds);
				Interlocked.Add(ref _sanitizeRemoved, removed.Count);
				Interlocked.Add(ref _sanitizeShrunk, list2.Count);
				if (array2 != array)
				{
					Interlocked.Increment(ref _sanitizePacks);
				}
				if (removed.Count > 0)
				{
					Console.WriteLine($"[Injector] санация мод-пака {name}: вычищено {removed.Count}: " + string.Join(", ", removed.Take(12)) + ((removed.Count > 12) ? $" и ещё {removed.Count - 12}" : ""));
				}
				if (list.Count > 0)
				{
					Console.WriteLine("[Injector] " + name + ": пропы мест со старшим уровнем на всю дальность - " + string.Join(", ", list));
				}
				if (list2.Count > 0)
				{
					Console.WriteLine("[Injector] " + name + ": ужато больше 100 МБ - " + string.Join(", ", list2));
				}
			}
			catch (Exception ex)
			{
				Console.WriteLine($"[Injector] санация {name} не отработала: {ex.Message} - кладу оригинал");
				array = File.ReadAllBytes(physicalSourcePath);
			}
		}
		byte[] array3 = MappingModelLevels.ReduxPlaceProp(name, array);
		if (array3 != null)
		{
			array = array3;
			Console.WriteLine("[Injector] " + name + ": старший уровень на всю дальность (проп места)");
		}
		if (name.Equals("miami_graphics_armor.rpf", StringComparison.OrdinalIgnoreCase) && array.Length >= 16)
		{
			RpfCheck rpfCheck = RpfEncryptionCheck.Inspect(physicalSourcePath);
			bool flag = RpfEncryptionCheck.WillSurviveRename(physicalSourcePath, "miami_graphics_armor.rpf");
			if (rpfCheck.IsRpf7 && (!rpfCheck.GameCanRead || !flag))
			{
				SetError(Loc.T("error.armorRpfNotOpen", ("marker", (rpfCheck.Detail.Length > 0) ? rpfCheck.Detail : rpfCheck.Declared.ToString())));
				throw new InvalidOperationException(LastError);
			}
		}
		return array;
	}

	private void AddModdedFile(IArchiveDirectory dir, string name, PatchAction action, string patchDirectory, IArchiveBinaryFile oldBinTemplate)
	{
		if (!SafePath.TryResolveInside(patchDirectory, action.SourcePath, out string fullPath, out string error))
		{
			SetError(Loc.T("error.manifestFileOutsidePatchWhy", ("path", action.SourcePath), ("why", error)));
			throw new InvalidOperationException(Loc.T("error.manifestFileOutsidePatch", ("path", action.SourcePath)));
		}
		if (!File.Exists(fullPath))
		{
			SetError(Loc.T("error.manifestFileMissingOnDiskPath", ("path", fullPath)));
			throw new FileNotFoundException(Loc.T("error.manifestFileMissingOnDisk"), fullPath);
		}
		byte[] array = PrepareModdedBytes(name, action, fullPath);
		if (array.Length >= 4 && array[0] == 82 && array[1] == 83 && array[2] == 67)
		{
			IArchiveResourceFile archiveResourceFile = dir.CreateResourceFile();
			archiveResourceFile.Name = name;
			archiveResourceFile.Import(new MemoryStream(array));
			Console.WriteLine("  -> " + ((action.Type == ActionType.Import) ? "Импортирован" : "Заменен") + " (Resource): " + name);
			return;
		}
		IArchiveBinaryFile archiveBinaryFile = dir.CreateBinaryFile();
		archiveBinaryFile.Name = name;
		bool flag = !name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase);
		if (oldBinTemplate != null && !oldBinTemplate.IsCompressed)
		{
			flag = false;
		}
		if (flag)
		{
			using MemoryStream memoryStream = new MemoryStream();
			using (DeflateStream deflateStream = new DeflateStream(memoryStream, CompressionMode.Compress, leaveOpen: true))
			{
				deflateStream.Write(array, 0, array.Length);
			}
			archiveBinaryFile.UncompressedSize = (uint)array.Length;
			array = memoryStream.ToArray();
			archiveBinaryFile.IsCompressed = true;
		}
		else
		{
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.UncompressedSize = (uint)array.Length;
		}
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.Import(new MemoryStream(array));
		Console.WriteLine("  -> " + ((action.Type == ActionType.Import) ? "Импортирован" : "Заменен") + " (Binary): " + name);
	}

	internal static Func<uint, bool> BuildKnownItyps(List<PatchAction> actions, string patchDirectory)
	{
		HashSet<uint> siblings = new HashSet<uint>();
		string text = "";
		PatchAction patchAction = actions.FirstOrDefault((PatchAction a) => a.Type != ActionType.Delete && string.Equals((a.TargetPath ?? "").Replace('\\', '/').TrimStart('/'), "content.xml", StringComparison.OrdinalIgnoreCase));
		if (patchAction != null && SafePath.TryResolveInside(patchDirectory, patchAction.SourcePath, out string fullPath, out string error) && File.Exists(fullPath))
		{
			text = File.ReadAllText(fullPath);
		}
		foreach (PatchAction action in actions)
		{
			if (action.Type != ActionType.Import || !action.IsWholeReplaceNestedRpf)
			{
				continue;
			}
			string text2 = (action.TargetPath ?? "").Replace('\\', '/').TrimStart('/');
			if (text2.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && text.IndexOf(":/" + text2, StringComparison.OrdinalIgnoreCase) >= 0 && SafePath.TryResolveInside(patchDirectory, action.SourcePath, out string fullPath2, out error) && File.Exists(fullPath2))
			{
				try
				{
					siblings.UnionWith(ModPackSanitizer.YtypHashesIn(fullPath2));
				}
				catch
				{
				}
			}
		}
		return (uint h) => siblings.Contains(h) || VanillaItyps.Contains(h);
	}

	private Dictionary<string, PatchAction> BuildActionMap(List<PatchAction> rootActions)
	{
		Dictionary<string, PatchAction> dictionary = new Dictionary<string, PatchAction>(StringComparer.OrdinalIgnoreCase);
		foreach (PatchAction rootAction in rootActions)
		{
			string text = rootAction.TargetPath.Replace('\\', '/');
			int num = text.IndexOf(':');
			if (num >= 0)
			{
				text = text.Substring(num + 1);
			}
			text = text.TrimStart('/');
			dictionary[text] = rootAction;
		}
		return dictionary;
	}

	private Dictionary<string, List<PatchAction>> GroupActionsByRootRpf(List<PatchAction> actions)
	{
		Dictionary<string, List<PatchAction>> dictionary = new Dictionary<string, List<PatchAction>>(StringComparer.OrdinalIgnoreCase);
		foreach (PatchAction action in actions)
		{
			string text = ResolveRootRpf(action.TargetPath);
			if (!(text == "SKIP"))
			{
				if (!dictionary.ContainsKey(text))
				{
					dictionary[text] = new List<PatchAction>();
				}
				dictionary[text].Add(action);
			}
		}
		return dictionary;
	}

	internal static string ResolveRootRpf(string virtualPath)
	{
		if (virtualPath.Equals("setup2.xml", StringComparison.OrdinalIgnoreCase) || virtualPath.Equals("assembly.xml", StringComparison.OrdinalIgnoreCase))
		{
			return "SKIP";
		}
		if (virtualPath.StartsWith("common:/", StringComparison.OrdinalIgnoreCase))
		{
			return "common.rpf";
		}
		if (virtualPath.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
		{
			return "update\\update.rpf";
		}
		int num = virtualPath.IndexOf(':');
		if (num > 0)
		{
			string text = virtualPath.Substring(0, num);
			if (text.Equals("update", StringComparison.OrdinalIgnoreCase))
			{
				return "update\\update.rpf";
			}
			return text + ".rpf";
		}
		return "update\\update.rpf";
	}

	private string GetParentPath(string fullPath)
	{
		int num = fullPath.LastIndexOf('/');
		if (num != -1)
		{
			return fullPath.Substring(0, num + 1);
		}
		return "";
	}

	private string GetFileName(string fullPath)
	{
		int num = fullPath.LastIndexOf('/');
		if (num != -1)
		{
			return fullPath.Substring(num + 1);
		}
		return fullPath;
	}

	private string GetNextFolder(string fullPath, string currentPath)
	{
		if (!fullPath.StartsWith(currentPath, StringComparison.OrdinalIgnoreCase))
		{
			return "";
		}
		string text = fullPath.Substring(currentPath.Length);
		int num = text.IndexOf('/');
		if (num != -1)
		{
			return text.Substring(0, num);
		}
		return "";
	}

	private void RemoveReadOnly(string path)
	{
		if (File.Exists(path))
		{
			FileAttributes attributes = File.GetAttributes(path);
			if (attributes.HasFlag(FileAttributes.ReadOnly))
			{
				File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
			}
		}
	}

	private bool FixArchive(string rpfPath)
	{
		return ArchiveFixer.Fix(rpfPath);
	}

	internal static string? DiskFaultHint(Exception ex, string archivePath)
	{
		for (Exception ex2 = ex; ex2 != null; ex2 = ex2.InnerException)
		{
			if (ex2 is IOException)
			{
				int hResult = ex2.HResult;
				if (((hResult >> 16) & 0x1FFF) == 7)
				{
					int num = hResult & 0xFFFF;
					if ((num == 23 || num == 483 || num == 1117) ? true : false)
					{
						string text;
						try
						{
							text = Path.GetPathRoot(Path.GetFullPath(archivePath))?.TrimEnd('\\', '/') ?? archivePath;
						}
						catch
						{
							text = archivePath;
						}
						if (string.IsNullOrEmpty(text))
						{
							text = archivePath;
						}
						return Loc.T("error.diskHardware", ("drive", text), ("archive", archivePath));
					}
				}
			}
		}
		return null;
	}

	private void SetError(string message)
	{
		LastError = message;
		try
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("[Injector] " + message);
			Console.ResetColor();
		}
		catch
		{
		}
	}
}
