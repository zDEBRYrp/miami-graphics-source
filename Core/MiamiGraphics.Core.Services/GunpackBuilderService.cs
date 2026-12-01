using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Services;

public class GunpackBuilderService
{
	public class InstallFullPackRequest
	{
		public string GunpackDir { get; set; } = "";

		public string GtaPath { get; set; } = "";
	}

	public class InstallFullPackResult
	{
		public bool Success { get; set; }

		public string Message { get; set; } = "";

		public string? TargetDlcRpfPath { get; set; }

		public long WeaponsRpfSize { get; set; }
	}

	private const string TargetDlcRelativePath = "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf";

	private static readonly string CleanDlcTemplatePath = Path.Combine(WorkDirDefaults.ResultBaseDir, "backup", "dlc.rpf");

	private static readonly string[] WeaponsRpfParentParts = new string[3] { "x64", "levels", "gta5" };

	private const string TargetStreamingChangeSetName = "CCS_PATCHDAY18_NG_STREAMING";

	private const string ContentXmlDevicePrefix = "dlc_PATCHDAY18NG";

	private const string HntgraphRpfName = "hntgraph.rpf";

	public InstallFullPackResult InstallFullPack(InstallFullPackRequest req)
	{
		InstallFullPackResult installFullPackResult = new InstallFullPackResult();
		if (!Directory.Exists(req.GunpackDir))
		{
			installFullPackResult.Message = Loc.T("error.gunpack.dirNotFound", ("gunpackDir", req.GunpackDir));
			return installFullPackResult;
		}
		string path = Path.Combine(req.GunpackDir, "gunpack_info.json");
		if (!File.Exists(path))
		{
			installFullPackResult.Message = Loc.T("error.gunpack.infoJsonNotFound", ("gunpackDir", req.GunpackDir));
			return installFullPackResult;
		}
		GunpackInfo gunpackInfo;
		try
		{
			gunpackInfo = JsonSerializer.Deserialize<GunpackInfo>(File.ReadAllText(path));
		}
		catch (Exception ex)
		{
			installFullPackResult.Message = Loc.T("error.gunpack.infoJsonReadFailed", ("message", ex.Message));
			return installFullPackResult;
		}
		if (gunpackInfo == null)
		{
			installFullPackResult.Message = Loc.T("error.gunpack.infoJsonCorrupt");
			return installFullPackResult;
		}
		if (string.IsNullOrWhiteSpace(req.GtaPath) || !Directory.Exists(req.GtaPath))
		{
			installFullPackResult.Message = Loc.T("error.gunpack.gtaPathInvalid", ("gtaPath", req.GtaPath));
			return installFullPackResult;
		}
		string path2 = Path.Combine(req.GunpackDir, gunpackInfo.WeaponsRpfName);
		if (!File.Exists(path2))
		{
			installFullPackResult.Message = Loc.T("error.gunpack.weaponsRpfMissingReparse", ("weaponsRpfName", gunpackInfo.WeaponsRpfName), ("gunpackDir", req.GunpackDir));
			return installFullPackResult;
		}
		byte[] array;
		try
		{
			array = File.ReadAllBytes(path2);
		}
		catch (Exception ex2)
		{
			installFullPackResult.Message = Loc.T("error.gunpack.weaponsRpfReadFailed", ("weaponsRpfName", gunpackInfo.WeaponsRpfName), ("message", ex2.Message));
			return installFullPackResult;
		}
		if (array.Length == 0)
		{
			installFullPackResult.Message = Loc.T("error.gunpack.weaponsRpfEmpty", ("weaponsRpfName", gunpackInfo.WeaponsRpfName));
			return installFullPackResult;
		}
		Console.WriteLine($"[Gunpack] Загружен {gunpackInfo.WeaponsRpfName}: {array.LongLength / 1024 / 1024} МБ");
		string text = Path.Combine(req.GtaPath, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf");
		if (!RestoreCleanTargetDlc(text, out string errorMessage))
		{
			installFullPackResult.Message = errorMessage;
			return installFullPackResult;
		}
		installFullPackResult.TargetDlcRpfPath = text;
		installFullPackResult.WeaponsRpfSize = array.LongLength;
		if (!TryInjectRpfIntoTarget(text, gunpackInfo.WeaponsRpfName, array))
		{
			installFullPackResult.Message = Loc.T("error.gunpack.injectWeaponsFailed");
			return installFullPackResult;
		}
		if (!TryRegisterRpfInContentXml(text, gunpackInfo.WeaponsRpfName))
		{
			installFullPackResult.Message = Loc.T("error.gunpack.contentXmlUpdateFailed");
			return installFullPackResult;
		}
		FixTargetDlcChecksums(text);
		installFullPackResult.Success = true;
		installFullPackResult.Message = Loc.T("progress.gunpack.installed", ("name", gunpackInfo.Name));
		Console.ForegroundColor = ConsoleColor.Green;
		Console.WriteLine("[Gunpack] ✓ " + installFullPackResult.Message);
		Console.ResetColor();
		return installFullPackResult;
	}

	public static bool RestoreCleanTargetDlc(string targetDlcRpf, out string errorMessage)
	{
		errorMessage = "";
		if (!File.Exists(CleanDlcTemplatePath))
		{
			errorMessage = Loc.T("error.gunpack.cleanDlcTemplateMissing", ("cleanDlcTemplatePath", CleanDlcTemplatePath)) + Loc.T("error.gunpack.putDlcThere");
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("[Gunpack] " + errorMessage);
			Console.ResetColor();
			return false;
		}
		string directoryName = Path.GetDirectoryName(targetDlcRpf);
		if (string.IsNullOrEmpty(directoryName))
		{
			errorMessage = Loc.T("error.gunpack.targetPathInvalid", ("targetDlcRpf", targetDlcRpf));
			return false;
		}
		if (!Directory.Exists(directoryName))
		{
			errorMessage = Loc.T("error.gunpack.targetDirMissing", ("targetDir", directoryName)) + Loc.T("error.gunpack.patchday18Expected");
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("[Gunpack] " + errorMessage);
			Console.ResetColor();
			return false;
		}
		try
		{
			File.Copy(CleanDlcTemplatePath, targetDlcRpf, overwrite: true);
			long length = new FileInfo(targetDlcRpf).Length;
			Console.WriteLine($"[Gunpack] Чистый dlc.rpf восстановлен в target ({length / 1024} КБ).");
			return true;
		}
		catch (Exception ex)
		{
			errorMessage = Loc.T("error.gunpack.cleanDlcCopyFailed", ("message", ex.Message));
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("[Gunpack] " + errorMessage);
			Console.ResetColor();
			return false;
		}
	}

	public bool RollbackToClean(string gtaPath, out string errorMessage)
	{
		errorMessage = "";
		if (string.IsNullOrWhiteSpace(gtaPath) || !Directory.Exists(gtaPath))
		{
			errorMessage = Loc.T("error.gunpack.gtaPathInvalid", ("gtaPath", gtaPath));
			return false;
		}
		return RestoreCleanTargetDlc(Path.Combine(gtaPath, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf"), out errorMessage);
	}

	public bool RebuildTargetDlc(string gtaPath, InstalledModsJournal journal, InstalledModsService journalService)
	{
		if (string.IsNullOrWhiteSpace(gtaPath) || !Directory.Exists(gtaPath))
		{
			Console.WriteLine("[GunpackRebuild] gtaPath некорректен: " + gtaPath);
			return false;
		}
		string text = Path.Combine(gtaPath, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf");
		if (!RestoreCleanTargetDlc(text, out string errorMessage))
		{
			Console.WriteLine("[GunpackRebuild] " + errorMessage);
			return false;
		}
		bool flag = false;
		if (journal.ActiveGunpack != null)
		{
			string gunpackDir = journal.ActiveGunpack.GunpackDir;
			string path = Path.Combine(gunpackDir, "gunpack_info.json");
			if (!File.Exists(path))
			{
				Console.ForegroundColor = ConsoleColor.Yellow;
				Console.WriteLine("[GunpackRebuild] WARN: активный ганпак потерян (" + gunpackDir + "), пропускаем.");
				Console.ResetColor();
			}
			else
			{
				try
				{
					GunpackInfo gunpackInfo = JsonSerializer.Deserialize<GunpackInfo>(File.ReadAllText(path));
					if (gunpackInfo != null)
					{
						string path2 = Path.Combine(gunpackDir, gunpackInfo.WeaponsRpfName);
						if (File.Exists(path2))
						{
							byte[] newBytes = File.ReadAllBytes(path2);
							if (TryInjectRpfIntoTarget(text, gunpackInfo.WeaponsRpfName, newBytes))
							{
								TryRegisterRpfInContentXml(text, gunpackInfo.WeaponsRpfName);
								flag = true;
								Console.WriteLine($"[GunpackRebuild] + ганпак {journal.ActiveGunpack.Name} ({gunpackInfo.WeaponsRpfName})");
							}
						}
					}
				}
				catch (Exception ex)
				{
					Console.ForegroundColor = ConsoleColor.Yellow;
					Console.WriteLine("[GunpackRebuild] WARN на ганпаке: " + ex.Message);
					Console.ResetColor();
				}
			}
		}
		if (journal.Hntgraph.SelectedGuns.Count > 0)
		{
			string text2 = Path.Combine(Path.GetTempPath(), "MiamiGraphics.Hntgraph");
			Directory.CreateDirectory(text2);
			string text3 = Path.Combine(text2, "hntgraph.rpf");
			HntgraphBuilderService.BuildResult buildResult = new HntgraphBuilderService().Build(new HntgraphBuilderService.BuildRequest
			{
				SelectedGuns = journal.Hntgraph.SelectedGuns,
				OutputHntgraphPath = text3
			});
			if (buildResult.Success)
			{
				byte[] newBytes2 = File.ReadAllBytes(text3);
				if (TryInjectRpfIntoTarget(text, "hntgraph.rpf", newBytes2))
				{
					TryRegisterRpfInContentXml(text, "hntgraph.rpf");
					flag = true;
					Console.WriteLine($"[GunpackRebuild] + hntgraph ({buildResult.GunsApplied} ганов)");
					journal.Hntgraph.LastBuiltAt = DateTime.Now;
					journal.Hntgraph.LastBuiltSize = buildResult.FinalSize;
					journal.Hntgraph.LastBuiltSha256 = buildResult.Sha256;
					journalService.Save(journal);
				}
			}
			else
			{
				Console.ForegroundColor = ConsoleColor.Yellow;
				Console.WriteLine("[GunpackRebuild] WARN hntgraph: " + buildResult.Message);
				Console.ResetColor();
			}
		}
		else if (journal.Hntgraph.LastBuiltSha256 != null)
		{
			journal.Hntgraph.LastBuiltAt = null;
			journal.Hntgraph.LastBuiltSize = 0L;
			journal.Hntgraph.LastBuiltSha256 = null;
			journalService.Save(journal);
		}
		if (flag)
		{
			FixTargetDlcChecksums(text);
		}
		return true;
	}

	private static void FixTargetDlcChecksums(string targetDlcRpf)
	{
		try
		{
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(targetDlcRpf))
			{
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
			}
			bool flag = ArchiveFixer.Fix(targetDlcRpf);
			Console.WriteLine("[Gunpack] ArchiveFix dlc.rpf: " + (flag ? "OK" : "FAILED (архив остаётся OPEN)"));
		}
		catch (Exception ex)
		{
			Console.WriteLine("[Gunpack] ArchiveFix dlc.rpf пропущен: " + ex.GetType().Name + ": " + ex.Message);
		}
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

	private static bool TryRegisterRpfInContentXml(string targetDlcRpfPath, string rpfName)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(targetDlcRpfPath);
			if (!(rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile { IsCompressed: var isCompressed, IsEncrypted: var isEncrypted } archiveBinaryFile))
			{
				Console.WriteLine("[Gunpack] content.xml не найден в корне target dlc.rpf");
				return false;
			}
			byte[] array = ReadRealBytes(archiveBinaryFile);
			if (array == null || array.Length == 0)
			{
				Console.WriteLine("[Gunpack] content.xml пустой после извлечения");
				return false;
			}
			string text = DecodeXmlText(array);
			if (string.IsNullOrWhiteSpace(text))
			{
				Console.WriteLine("[Gunpack] content.xml не удалось декодировать в текст");
				return false;
			}
			XDocument xDocument;
			try
			{
				xDocument = XDocument.Parse(text);
			}
			catch (Exception ex)
			{
				Console.WriteLine("[Gunpack] content.xml битый: " + ex.Message);
				return false;
			}
			string filenameValue = "dlc_PATCHDAY18NG:/%PLATFORM%/levels/gta5/" + rpfName;
			bool flag = false;
			XElement xElement = xDocument.Descendants("dataFiles").FirstOrDefault();
			if (xElement == null)
			{
				Console.WriteLine("[Gunpack] В content.xml не найден <dataFiles>");
				return false;
			}
			if (!xElement.Elements("Item").Any((XElement item) => (item.Element("filename")?.Value)?.Equals(filenameValue, StringComparison.OrdinalIgnoreCase) ?? false))
			{
				XElement content = new XElement("Item", new XElement("filename", filenameValue), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true")));
				xElement.Add(content);
				flag = true;
				Console.WriteLine("[Gunpack] content.xml: добавлена запись в <dataFiles>");
			}
			else
			{
				Console.WriteLine("[Gunpack] content.xml: запись в <dataFiles> уже есть (дубль не создаём)");
			}
			XElement xElement2 = xDocument.Descendants("Item").FirstOrDefault((XElement item) => (item.Element("changeSetName")?.Value)?.Equals("CCS_PATCHDAY18_NG_STREAMING", StringComparison.OrdinalIgnoreCase) ?? false);
			if (xElement2 == null)
			{
				Console.WriteLine("[Gunpack] В content.xml не найден changeSet CCS_PATCHDAY18_NG_STREAMING");
				return false;
			}
			XElement xElement3 = xElement2.Element("filesToEnable");
			if (xElement3 == null)
			{
				xElement3 = new XElement("filesToEnable");
				xElement2.Add(xElement3);
			}
			string filesToEnableValue = "dlc_PATCHDAY18ng:/%PLATFORM%/levels/gta5/" + rpfName;
			if (!xElement3.Elements("Item").Any((XElement it) => string.Equals(it.Value, filesToEnableValue, StringComparison.OrdinalIgnoreCase)))
			{
				xElement3.Add(new XElement("Item", filesToEnableValue));
				flag = true;
				Console.WriteLine("[Gunpack] content.xml: добавлена запись в <filesToEnable> (CCS_PATCHDAY18_NG_STREAMING)");
			}
			else
			{
				Console.WriteLine("[Gunpack] content.xml: запись в <filesToEnable> уже есть (дубль не создаём)");
			}
			if (!flag)
			{
				Console.WriteLine("[Gunpack] content.xml: обе записи уже были, ничего не меняем.");
				return true;
			}
			string s;
			using (StringWriter stringWriter = new StringWriter())
			{
				xDocument.Save(stringWriter, SaveOptions.None);
				s = stringWriter.ToString();
			}
			byte[] bytes = Encoding.UTF8.GetBytes(s);
			archiveBinaryFile.IsEncrypted = false;
			byte[] array2;
			if (isCompressed)
			{
				using MemoryStream memoryStream = new MemoryStream();
				using (DeflateStream deflateStream = new DeflateStream(memoryStream, CompressionMode.Compress, leaveOpen: true))
				{
					deflateStream.Write(bytes, 0, bytes.Length);
				}
				array2 = memoryStream.ToArray();
				archiveBinaryFile.IsCompressed = true;
				archiveBinaryFile.UncompressedSize = bytes.LongLength;
			}
			else
			{
				array2 = bytes;
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.UncompressedSize = bytes.LongLength;
			}
			using (MemoryStream stream = new MemoryStream(array2))
			{
				archiveBinaryFile.Import(stream);
			}
			rageArchiveWrapper.Flush();
			Console.WriteLine($"[Gunpack] content.xml обновлён (raw={bytes.Length}, stored={array2.Length}, compressed={isCompressed}, wasEncrypted={isEncrypted}→false).");
			return true;
		}
		catch (Exception ex2)
		{
			Console.WriteLine("[Gunpack] Ошибка обновления content.xml: " + ex2.Message);
			Console.WriteLine(ex2.StackTrace);
			return false;
		}
	}

	private static byte[] ReadRealBytes(IArchiveBinaryFile binFile)
	{
		using MemoryStream memoryStream = new MemoryStream();
		binFile.Export(memoryStream);
		byte[] array = memoryStream.ToArray();
		if (binFile.IsEncrypted)
		{
			uint num = (uint)((int)GTA5Hash.CalculateHash(binFile.Name) + (int)binFile.UncompressedSize + 61) % 101u;
			byte[] array2 = GTA5Constants.PC_NG_KEYS[num];
			if (array2 != null && array2.Length != 0)
			{
				array = GTA5Crypto.Decrypt(array, array2);
			}
			else
			{
				Console.WriteLine($"[Gunpack] WARN: Нет NG ключа для {binFile.Name} (idx={num})");
			}
		}
		if (binFile.IsCompressed)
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

	private static string DecodeXmlText(byte[] bytes)
	{
		if (bytes == null || bytes.Length == 0)
		{
			return "";
		}
		using (MemoryStream stream = new MemoryStream(bytes))
		{
			using StreamReader streamReader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
			string text = streamReader.ReadToEnd();
			if (LooksLikeXml(text))
			{
				return text;
			}
		}
		string text2 = Encoding.UTF8.GetString(bytes);
		if (LooksLikeXml(text2))
		{
			return text2;
		}
		string text3 = Encoding.Unicode.GetString(bytes);
		if (LooksLikeXml(text3))
		{
			return text3;
		}
		string text4 = Encoding.BigEndianUnicode.GetString(bytes);
		if (LooksLikeXml(text4))
		{
			return text4;
		}
		return "";
	}

	private static bool LooksLikeXml(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return false;
		}
		string text2 = text.TrimStart('\ufeff', '\0', ' ', '\t', '\r', '\n');
		if (text2.StartsWith("<"))
		{
			if (!text2.Contains("<content") && !text2.Contains("<filesToEnable"))
			{
				return text2.Contains("<?xml");
			}
			return true;
		}
		return false;
	}

	private static bool TryInjectRpfIntoTarget(string targetDlcRpfPath, string rpfName, byte[] newBytes)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(targetDlcRpfPath);
			IArchiveDirectory archiveDirectory = NavigateTo(rageArchiveWrapper.Root, WeaponsRpfParentParts);
			if (archiveDirectory == null)
			{
				Console.WriteLine("[Gunpack] Не найдена цепочка " + string.Join("/", WeaponsRpfParentParts) + " в target dlc.rpf");
				return false;
			}
			if (archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(rpfName, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile)
			{
				using MemoryStream stream = new MemoryStream(newBytes);
				archiveBinaryFile.Import(stream);
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.UncompressedSize = (uint)newBytes.Length;
				Console.WriteLine("[Gunpack] " + rpfName + " заменён (Import).");
			}
			else
			{
				IArchiveBinaryFile archiveBinaryFile2 = archiveDirectory.CreateBinaryFile();
				archiveBinaryFile2.Name = rpfName;
				archiveBinaryFile2.IsEncrypted = false;
				archiveBinaryFile2.IsCompressed = false;
				archiveBinaryFile2.UncompressedSize = newBytes.LongLength;
				using MemoryStream stream2 = new MemoryStream(newBytes);
				archiveBinaryFile2.Import(stream2);
				Console.WriteLine("[Gunpack] " + rpfName + " создан (Create+Import).");
			}
			rageArchiveWrapper.Flush();
			return true;
		}
		catch (Exception ex)
		{
			Console.WriteLine("[Gunpack] Ошибка при инжекте в target: " + ex.Message);
			Console.WriteLine(ex.StackTrace);
			return false;
		}
	}
}
