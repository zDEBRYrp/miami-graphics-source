using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public class GunpackParserService
{
	public class ParseRequest
	{
		public string SourceDlcRpfPath { get; set; } = "";

		public string ResultBaseDir { get; set; } = WorkDirDefaults.ResultBaseDir;

		public string? NameOverride { get; set; }
	}

	public class ParseResult
	{
		public bool Success { get; set; }

		public string Message { get; set; } = "";

		public string? GunpackDir { get; set; }

		public GunpackInfo? Info { get; set; }
	}

	private static readonly string[] GunsRpfParentPath = new string[3] { "x64", "levels", "gta5" };

	private static readonly Dictionary<string, string> WeaponPrefixes = new Dictionary<string, string>
	{
		{ "w_ar_", "Assault Rifle" },
		{ "w_sg_", "Shotgun" },
		{ "w_sr_", "Sniper Rifle" },
		{ "w_mg_", "Machine Gun" },
		{ "w_pi_", "Pistol" },
		{ "w_me_", "Melee" },
		{ "w_lr_", "Launcher" }
	};

	private static readonly string[] AttachmentPrefixes = new string[2] { "w_at_", "w_cr_" };

	private static readonly string[] AttachmentInfixes = new string[13]
	{
		"_barrel_", "_scope_", "_scope.", "_supp_", "_supp.", "_afgrip_", "_afgrip.", "_sights_", "_sights.", "_grip_",
		"_grip.", "_flash_", "_muzzle_"
	};

	private static readonly string[] NonWeaponRpfNames = new string[6] { "vehicles.rpf", "props.rpf", "scenes.rpf", "clip_anim@.rpf", "clip_veh@.rpf", "clip_main@.rpf" };

	private static readonly string[] WeaponFileMarkers = new string[9] { "w_ar_", "w_sg_", "w_sr_", "w_mg_", "w_pi_", "w_me_", "w_lr_", "w_at_", "w_cr_" };

	private static readonly string[] SuffixesToStrip = new string[6] { "_hi", "_mag1", "_mag2", "_mag3", "_sight", "_sight_hi" };

	private static readonly Regex SafeBaseNameRx = new Regex("^[A-Za-z0-9_\\-]+$", RegexOptions.Compiled);

	public ParseResult Parse(ParseRequest req)
	{
		WeaponsCoreShadow.Ticket t = WeaponsCoreShadow.StartGunpackParse(req.SourceDlcRpfPath, req.NameOverride);
		Stopwatch stopwatch = Stopwatch.StartNew();
		ParseResult parseResult = null;
		try
		{
			parseResult = ParseMg(req);
			return parseResult;
		}
		finally
		{
			WeaponsCoreShadow.FinishGunpackParse(t, parseResult, stopwatch.ElapsedMilliseconds);
		}
	}

	private ParseResult ParseMg(ParseRequest req)
	{
		ParseResult parseResult = new ParseResult();
		if (!File.Exists(req.SourceDlcRpfPath))
		{
			parseResult.Message = Loc.T("error.gunpack.sourceDlcNotFound", ("sourceDlcRpfPath", req.SourceDlcRpfPath));
			return parseResult;
		}
		string name = req.NameOverride ?? BuildNameFromPath(req.SourceDlcRpfPath);
		string text = Path.Combine(req.ResultBaseDir, "Gunpacks", $"{SanitizeName(name)}_{DateTime.Now:yyyyMMdd_HHmmss}");
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, "guns");
		Directory.CreateDirectory(text2);
		string text3 = Path.Combine(text, "gltf");
		Directory.CreateDirectory(text3);
		Console.WriteLine("[GunpackParser] Парсим " + req.SourceDlcRpfPath);
		Console.WriteLine("[GunpackParser] Результат в: " + text);
		GunpackInfo gunpackInfo = new GunpackInfo
		{
			Name = name,
			ParsedAt = DateTime.Now,
			SourceDlcRpfPath = req.SourceDlcRpfPath
		};
		try
		{
			string text4 = Path.Combine(text, "dlc.rpf");
			File.Copy(req.SourceDlcRpfPath, text4, overwrite: true);
			Console.WriteLine($"[GunpackParser] Кеш-копия dlc.rpf: {new FileInfo(text4).Length / 1024 / 1024} МБ");
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text4);
			List<(string, IArchiveBinaryFile)> list = new List<(string, IArchiveBinaryFile)>();
			CollectRpfsRecursive(rageArchiveWrapper.Root, "", list);
			if (list.Count == 0)
			{
				parseResult.Message = Loc.T("error.gunpack.dlcNoNestedRpf");
				return parseResult;
			}
			Console.WriteLine($"[GunpackParser] Найдено .rpf внутри dlc.rpf (рекурсивно): {list.Count}");
			foreach (var item7 in list)
			{
				string item = item7.Item1;
				Console.WriteLine("              - " + item);
			}
			List<(string, IArchiveBinaryFile)> list2 = list.Where(((string FullPath, IArchiveBinaryFile File) t) => !NonWeaponRpfNames.Contains(t.File.Name, StringComparer.OrdinalIgnoreCase)).ToList();
			if (list2.Count == 0)
			{
				parseResult.Message = Loc.T("error.gunpack.allRpfDefault");
				return parseResult;
			}
			IArchiveBinaryFile archiveBinaryFile = null;
			string value = null;
			long num = 0L;
			foreach (var item8 in list2)
			{
				string item2 = item8.Item1;
				IArchiveBinaryFile item3 = item8.Item2;
				long num2 = ScoreWeaponsRpf(item3);
				if (num2 <= 0)
				{
					Console.WriteLine("[GunpackParser] Пропуск " + item2 + ": внутри нет файлов w_*");
					continue;
				}
				Console.WriteLine($"[GunpackParser]   кандидат {item2}: {num2 / 1024} КБ weapon-данных");
				if (num2 > num)
				{
					num = num2;
					archiveBinaryFile = item3;
					value = item2;
				}
			}
			if (archiveBinaryFile != null)
			{
				Console.WriteLine($"[GunpackParser] ✓ Выбран weapons-rpf: {value} ({num / 1024 / 1024} МБ weapon-данных)");
			}
			if (archiveBinaryFile == null)
			{
				parseResult.Message = Loc.T("error.gunpack.noWeaponRpf");
				return parseResult;
			}
			gunpackInfo.WeaponsRpfName = archiveBinaryFile.Name;
			Console.WriteLine("[GunpackParser] Найден внутренний RPF: " + archiveBinaryFile.Name);
			string text5 = SafePath.ResolveLeafInside(text, archiveBinaryFile.Name, Loc.T("misc.gunpackNestedRpfName"));
			using (FileStream stream = File.Create(text5))
			{
				archiveBinaryFile.Export(stream);
			}
			gunpackInfo.WeaponsRpfSize = new FileInfo(text5).Length;
			Console.WriteLine($"[GunpackParser] Извлечён {archiveBinaryFile.Name}: {gunpackInfo.WeaponsRpfSize / 1024 / 1024} МБ");
			List<(string, byte[])> list3 = new List<(string, byte[])>();
			using (StreamWriter streamWriter = new StreamWriter(Path.Combine(text, "_debug_parse.txt")))
			{
				streamWriter.WriteLine("=== parse snapshot ===");
				streamWriter.WriteLine("Source dlc.rpf: " + req.SourceDlcRpfPath);
				streamWriter.WriteLine("Inner weapons rpf: " + archiveBinaryFile.Name);
				streamWriter.WriteLine($"Inner size on disk: {gunpackInfo.WeaponsRpfSize}");
				streamWriter.WriteLine();
				streamWriter.WriteLine("Columns: fullName | type | size | flags | magic(first16)");
				streamWriter.WriteLine();
				using Stream stream2 = archiveBinaryFile.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Open(stream2, archiveBinaryFile.Name, leaveOpen: true);
				CollectAllFilesRecursive(rageArchiveWrapper2.Root, "", list3, streamWriter);
			}
			gunpackInfo.TotalFiles = list3.Count;
			Console.WriteLine($"[GunpackParser] Всего файлов в {archiveBinaryFile.Name}: {gunpackInfo.TotalFiles}");
			Dictionary<string, List<(string, byte[])>> dictionary = new Dictionary<string, List<(string, byte[])>>(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var item9 in list3)
			{
				string item4 = item9.Item1;
				byte[] item5 = item9.Item2;
				string fileName = Path.GetFileName(item4);
				string lower = fileName.ToLowerInvariant();
				bool flag = AttachmentPrefixes.Any((string p) => lower.StartsWith(p, StringComparison.OrdinalIgnoreCase));
				bool flag2 = AttachmentInfixes.Any((string inf) => lower.Contains(inf, StringComparison.OrdinalIgnoreCase));
				if (flag | flag2)
				{
					gunpackInfo.AttachmentFilesSkipped++;
					continue;
				}
				string text6 = WeaponPrefixes.Keys.FirstOrDefault((string p) => lower.StartsWith(p, StringComparison.OrdinalIgnoreCase));
				if (text6 == null)
				{
					gunpackInfo.UnrecognizedFiles.Add(fileName);
					continue;
				}
				string text7 = StripGroupingSuffixes(StripAllGameExtensions(fileName.Substring(text6.Length)));
				if (!SafeBaseNameRx.IsMatch(text7))
				{
					Console.WriteLine($"[GunpackParser] SKIP {fileName}: недопустимое имя категории '{text7}'");
					gunpackInfo.UnrecognizedFiles.Add(fileName);
				}
				else
				{
					string key = text6 + text7;
					if (!dictionary.ContainsKey(key))
					{
						dictionary[key] = new List<(string, byte[])>();
						dictionary2[key] = text6;
					}
					dictionary[key].Add((fileName, item5));
				}
			}
			foreach (KeyValuePair<string, List<(string, byte[])>> item10 in dictionary.OrderBy((KeyValuePair<string, List<(string FullName, byte[] Bytes)>> kv) => kv.Key))
			{
				string key2 = item10.Key;
				string text8 = dictionary2[key2];
				string text9 = key2.Substring(text8.Length);
				List<(string, byte[])> value2 = item10.Value;
				string baseFileName = text8 + text9 + ".ydr";
				string hiFileName = text8 + text9 + "_hi.ydr";
				if (!value2.Any(((string FullName, byte[] Bytes) f) => f.FullName.Equals(baseFileName, StringComparison.OrdinalIgnoreCase) || f.FullName.Equals(hiFileName, StringComparison.OrdinalIgnoreCase)))
				{
					Console.ForegroundColor = ConsoleColor.Yellow;
					Console.WriteLine($"[GunpackParser] SKIP категория '{text9}' - нет base/_hi модели, только {value2.Count} файлов ({string.Join(", ", value2.Select(((string FullName, byte[] Bytes) f) => f.FullName))})");
					Console.ResetColor();
					gunpackInfo.AttachmentFilesSkipped += value2.Count;
					continue;
				}
				string text10 = text9 + ".zip";
				using (FileStream stream3 = File.Create(Path.Combine(text2, text10)))
				{
					using ZipArchive zipArchive = new ZipArchive(stream3, ZipArchiveMode.Create);
					foreach (var (entryName, array) in value2)
					{
						using Stream stream4 = zipArchive.CreateEntry(entryName, CompressionLevel.Optimal).Open();
						stream4.Write(array, 0, array.Length);
					}
				}
				GunCategory item6 = new GunCategory
				{
					BaseName = text9,
					WeaponPrefix = text8,
					DisplayName = BuildDisplayName(text9, text8),
					Files = (from x in value2.Select(((string FullName, byte[] Bytes) f) => f.FullName)
						orderby x
						select x).ToList(),
					ZipFileName = text10
				};
				gunpackInfo.Categories.Add(item6);
			}
			Console.WriteLine();
			Console.WriteLine($"[GunpackParser] Конвертация в GLTF ({gunpackInfo.Categories.Count} категорий)...");
			int num3 = 0;
			int num4 = 0;
			int num5 = 0;
			foreach (GunCategory category in gunpackInfo.Categories)
			{
				num3++;
				string sourceYdrFileName = PickSourceYdrForGltf(category);
				if (sourceYdrFileName == null)
				{
					Console.ForegroundColor = ConsoleColor.Yellow;
					Console.WriteLine($"[{num3}/{gunpackInfo.Categories.Count}] {category.BaseName}: SKIP - нет base или _hi .ydr");
					Console.ResetColor();
					num5++;
					continue;
				}
				try
				{
					Console.WriteLine($"[{num3}/{gunpackInfo.Categories.Count}] {category.BaseName} → gltf (из {sourceYdrFileName})...");
					string text11 = SafePath.ResolveLeafInside(Path.Combine(Path.GetTempPath(), "MiamiGraphics.YdrToGltf"), category.BaseName, Loc.T("misc.gunCategoryName"));
					if (Directory.Exists(text11))
					{
						Directory.Delete(text11, recursive: true);
					}
					Directory.CreateDirectory(text11);
					(string, byte[]) tuple2 = list3.FirstOrDefault(((string FullName, byte[] Bytes) x) => Path.GetFileName(x.FullName).Equals(sourceYdrFileName, StringComparison.OrdinalIgnoreCase));
					if (tuple2.Item2 == null || tuple2.Item2.Length == 0)
					{
						Console.ForegroundColor = ConsoleColor.Yellow;
						Console.WriteLine("       WARN: источник " + sourceYdrFileName + " не найден в allFilesInGuns. SKIP.");
						Console.ResetColor();
						num5++;
						continue;
					}
					string text12 = Path.Combine(text11, sourceYdrFileName);
					File.WriteAllBytes(text12, tuple2.Item2);
					string text13 = Path.Combine(text11, category.BaseName + ".gltf");
					if (!YdrToGltfConverter.ConvertAsync(text12, text13).GetAwaiter().GetResult() || !File.Exists(text13))
					{
						Console.ForegroundColor = ConsoleColor.Yellow;
						Console.WriteLine("       WARN: конвертация вернула false / файл не создан. SKIP.");
						Console.ResetColor();
						num5++;
						try
						{
							Directory.Delete(text11, recursive: true);
						}
						catch
						{
						}
						continue;
					}
					string text14 = category.BaseName + ".zip";
					string path = Path.Combine(text3, text14);
					if (File.Exists(path))
					{
						File.Delete(path);
					}
					using (FileStream stream5 = File.Create(path))
					{
						using ZipArchive zip = new ZipArchive(stream5, ZipArchiveMode.Create);
						foreach (string item11 in Directory.EnumerateFiles(text11, "*", SearchOption.AllDirectories))
						{
							if (!Path.GetFileName(item11).Equals(sourceYdrFileName, StringComparison.OrdinalIgnoreCase))
							{
								string entryName2 = Path.GetRelativePath(text11, item11).Replace('\\', '/');
								AddFileToZip(zip, item11, entryName2);
							}
						}
					}
					category.GltfZipFileName = text14;
					num4++;
					try
					{
						Directory.Delete(text11, recursive: true);
					}
					catch
					{
					}
				}
				catch (Exception ex)
				{
					Console.ForegroundColor = ConsoleColor.Yellow;
					Console.WriteLine("       WARN: " + ex.Message);
					Console.ResetColor();
					num5++;
				}
			}
			Console.ForegroundColor = ConsoleColor.Green;
			Console.WriteLine($"[GunpackParser] GLTF: {num4} ok, {num5} skip");
			Console.ResetColor();
			string path2 = Path.Combine(text, "gunpack_info.json");
			string contents = JsonSerializer.Serialize(gunpackInfo, new JsonSerializerOptions
			{
				WriteIndented = true
			});
			File.WriteAllText(path2, contents);
			Console.ForegroundColor = ConsoleColor.Green;
			Console.WriteLine("[GunpackParser] ✓ Готово.");
			Console.WriteLine($"              Категорий ганов: {gunpackInfo.Categories.Count}");
			Console.WriteLine($"              Обвесов пропущено: {gunpackInfo.AttachmentFilesSkipped}");
			Console.WriteLine($"              Нераспознано: {gunpackInfo.UnrecognizedFiles.Count}");
			if (gunpackInfo.UnrecognizedFiles.Count > 0)
			{
				Console.ForegroundColor = ConsoleColor.Yellow;
				Console.WriteLine("              Нераспознанные файлы:");
				foreach (string item12 in gunpackInfo.UnrecognizedFiles.Take(10))
				{
					Console.WriteLine("                - " + item12);
				}
				if (gunpackInfo.UnrecognizedFiles.Count > 10)
				{
					Console.WriteLine($"                ... ещё {gunpackInfo.UnrecognizedFiles.Count - 10}");
				}
			}
			Console.ResetColor();
			parseResult.Success = true;
			parseResult.GunpackDir = text;
			parseResult.Info = gunpackInfo;
			parseResult.Message = Loc.T("progress.gunpack.parsed", ("count", gunpackInfo.Categories.Count));
		}
		catch (Exception ex2)
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("[GunpackParser] ОШИБКА: " + ex2.Message);
			Console.WriteLine(ex2.StackTrace);
			Console.ResetColor();
			parseResult.Message = ex2.Message;
		}
		return parseResult;
	}

	public static List<GunpackInfo> ListAvailableGunpacks(string? resultBaseDir = null)
	{
		if (resultBaseDir == null)
		{
			resultBaseDir = WorkDirDefaults.ResultBaseDir;
		}
		List<GunpackInfo> list = new List<GunpackInfo>();
		string path = Path.Combine(resultBaseDir, "Gunpacks");
		if (!Directory.Exists(path))
		{
			return list;
		}
		string[] directories = Directory.GetDirectories(path);
		for (int i = 0; i < directories.Length; i++)
		{
			string path2 = Path.Combine(directories[i], "gunpack_info.json");
			if (!File.Exists(path2))
			{
				continue;
			}
			try
			{
				GunpackInfo gunpackInfo = JsonSerializer.Deserialize<GunpackInfo>(File.ReadAllText(path2));
				if (gunpackInfo != null)
				{
					list.Add(gunpackInfo);
				}
			}
			catch
			{
			}
		}
		return list.OrderByDescending((GunpackInfo gunpackInfo2) => gunpackInfo2.ParsedAt).ToList();
	}

	private static string BuildNameFromPath(string path)
	{
		string fileName = Path.GetFileName(Path.GetDirectoryName(path) ?? "");
		if (!string.IsNullOrWhiteSpace(fileName) && !fileName.Equals("dlcpacks", StringComparison.OrdinalIgnoreCase))
		{
			return fileName;
		}
		return Path.GetFileNameWithoutExtension(path);
	}

	private static string SanitizeName(string name)
	{
		char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
		foreach (char oldChar in invalidFileNameChars)
		{
			name = name.Replace(oldChar, '_');
		}
		return name;
	}

	private static IArchiveDirectory? NavigateTo(IArchiveDirectory root, string[] parts)
	{
		IArchiveDirectory archiveDirectory = root;
		foreach (string p in parts)
		{
			archiveDirectory = archiveDirectory?.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(p, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		return archiveDirectory;
	}

	private static bool LooksLikeWeaponsRpf(IArchiveBinaryFile rpfFile)
	{
		try
		{
			using Stream stream = rpfFile.GetStream();
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, rpfFile.Name, leaveOpen: true);
			List<string> list = new List<string>();
			CollectFirstFileNames(rageArchiveWrapper.Root, list, 20);
			foreach (string item in list)
			{
				string[] weaponFileMarkers = WeaponFileMarkers;
				foreach (string value in weaponFileMarkers)
				{
					if (item.StartsWith(value, StringComparison.OrdinalIgnoreCase))
					{
						return true;
					}
				}
			}
			return false;
		}
		catch (Exception ex)
		{
			Console.WriteLine("[GunpackParser] Не смогли прочитать " + rpfFile.Name + " для детекции: " + ex.Message);
			return false;
		}
	}

	private static long ScoreWeaponsRpf(IArchiveBinaryFile rpfFile)
	{
		try
		{
			using Stream stream = rpfFile.GetStream();
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, rpfFile.Name, leaveOpen: true);
			long total = 0L;
			AccumulateWeaponSizes(rageArchiveWrapper.Root, ref total);
			return total;
		}
		catch (Exception ex)
		{
			Console.WriteLine("[GunpackParser] Не смогли оценить " + rpfFile.Name + " для скоринга: " + ex.Message);
			return 0L;
		}
	}

	private static void AccumulateWeaponSizes(IArchiveDirectory dir, ref long total)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			bool flag = false;
			string[] weaponFileMarkers = WeaponFileMarkers;
			foreach (string value in weaponFileMarkers)
			{
				if (archiveFile.Name.StartsWith(value, StringComparison.OrdinalIgnoreCase))
				{
					flag = true;
					break;
				}
			}
			if (flag)
			{
				long num;
				try
				{
					num = archiveFile.Size;
				}
				catch
				{
					num = 0L;
				}
				if (num > 0)
				{
					total += num;
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			AccumulateWeaponSizes(directories[i], ref total);
		}
	}

	private static void CollectFirstFileNames(IArchiveDirectory dir, List<string> acc, int limit)
	{
		if (acc.Count >= limit)
		{
			return;
		}
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			acc.Add(archiveFile.Name);
			if (acc.Count >= limit)
			{
				return;
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			CollectFirstFileNames(directories[i], acc, limit);
			if (acc.Count >= limit)
			{
				break;
			}
		}
	}

	private static void CollectRpfsRecursive(IArchiveDirectory dir, string currentPath, List<(string FullPath, IArchiveBinaryFile File)> acc)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && archiveFile is IArchiveBinaryFile item)
			{
				string item2 = (string.IsNullOrEmpty(currentPath) ? archiveFile.Name : (currentPath + "/" + archiveFile.Name));
				acc.Add((item2, item));
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			string currentPath2 = (string.IsNullOrEmpty(currentPath) ? archiveDirectory.Name : (currentPath + "/" + archiveDirectory.Name));
			CollectRpfsRecursive(archiveDirectory, currentPath2, acc);
		}
	}

	private static void CollectAllFilesRecursive(IArchiveDirectory dir, string currentPath, List<(string, byte[])> acc, StreamWriter? debugLog = null)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			string text = (string.IsNullOrEmpty(currentPath) ? archiveFile.Name : (currentPath + "/" + archiveFile.Name));
			try
			{
				using MemoryStream memoryStream = new MemoryStream();
				archiveFile.Export(memoryStream);
				byte[] bytes = memoryStream.ToArray();
				acc.Add((text, bytes));
				if (debugLog != null)
				{
					string name = archiveFile.GetType().Name;
					string value;
					if (archiveFile is IArchiveBinaryFile)
					{
						value = "Binary";
					}
					else
					{
						value = ((archiveFile is IArchiveResourceFile) ? "Resource" : "Unknown");
					}
					string value2 = "-";
					if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
					{
						value2 = $"compressed={archiveBinaryFile.IsCompressed} encrypted={archiveBinaryFile.IsEncrypted} uncompressedSize={archiveBinaryFile.UncompressedSize}";
					}
					int count = Math.Min(16, bytes.Length);
					string value3 = string.Join(" ", from num in Enumerable.Range(0, count)
						select bytes[num].ToString("x2"));
					debugLog.WriteLine($"{text,-50} | {value,-8} ({name,-26}) | {bytes.Length,10} | {value2,-70} | {value3}");
				}
			}
			catch (Exception ex)
			{
				Console.WriteLine("[GunpackParser] WARN: не смогли прочитать " + text + ": " + ex.Message);
				debugLog?.WriteLine(text + " | ERROR: " + ex.Message);
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			string currentPath2 = (string.IsNullOrEmpty(currentPath) ? archiveDirectory.Name : (currentPath + "/" + archiveDirectory.Name));
			CollectAllFilesRecursive(archiveDirectory, currentPath2, acc, debugLog);
		}
	}

	private static string? PickSourceYdrForGltf(GunCategory category)
	{
		string weaponPrefix = category.WeaponPrefix;
		string baseName = category.BaseName;
		string[] array = new string[2]
		{
			weaponPrefix + baseName + ".ydr",
			weaponPrefix + baseName + "_hi.ydr"
		};
		foreach (string candidate in array)
		{
			if (category.Files.Any((string f) => Path.GetFileName(f).Equals(candidate, StringComparison.OrdinalIgnoreCase)))
			{
				return candidate;
			}
		}
		return null;
	}

	private static void AddFileToZip(ZipArchive zip, string sourcePath, string entryName)
	{
		using Stream destination = zip.CreateEntry(entryName, CompressionLevel.Optimal).Open();
		using FileStream fileStream = File.OpenRead(sourcePath);
		fileStream.CopyTo(destination);
	}

	private static string StripAllGameExtensions(string name)
	{
		string[] array = new string[4] { ".ydr", ".ytd", ".yft", ".ydd" };
		bool flag;
		do
		{
			flag = false;
			string[] array2 = array;
			foreach (string text in array2)
			{
				if (name.EndsWith(text, StringComparison.OrdinalIgnoreCase))
				{
					name = name.Substring(0, name.Length - text.Length);
					flag = true;
				}
			}
		}
		while (flag);
		return name;
	}

	private static string StripGroupingSuffixes(string name)
	{
		bool flag;
		do
		{
			flag = false;
			string[] suffixesToStrip = SuffixesToStrip;
			foreach (string text in suffixesToStrip)
			{
				if (name.EndsWith(text, StringComparison.OrdinalIgnoreCase))
				{
					name = name.Substring(0, name.Length - text.Length);
					flag = true;
				}
			}
		}
		while (flag);
		return name;
	}

	internal static string? CategoryKey(string fileName)
	{
		string fileName2 = Path.GetFileName(fileName ?? "");
		string lower = fileName2.ToLowerInvariant();
		if (AttachmentPrefixes.Any((string p) => lower.StartsWith(p, StringComparison.OrdinalIgnoreCase)) || AttachmentInfixes.Any((string inf) => lower.Contains(inf, StringComparison.OrdinalIgnoreCase)))
		{
			return null;
		}
		string text = WeaponPrefixes.Keys.FirstOrDefault((string p) => lower.StartsWith(p, StringComparison.OrdinalIgnoreCase));
		if (text == null)
		{
			return null;
		}
		string text2 = StripGroupingSuffixes(StripAllGameExtensions(fileName2.Substring(text.Length)));
		if (!SafeBaseNameRx.IsMatch(text2))
		{
			return null;
		}
		return (text + text2).ToLowerInvariant();
	}

	private static string BuildDisplayName(string baseName, string prefix)
	{
		string input = baseName;
		input = Regex.Replace(input, "mk(\\d)", (Match m) => "MK" + m.Groups[1].Value, RegexOptions.IgnoreCase);
		if (input.Length > 0)
		{
			input = char.ToUpper(input[0]) + input.Substring(1);
		}
		string value;
		return (WeaponPrefixes.TryGetValue(prefix, out value) ? value : prefix) + ": " + input;
	}
}
