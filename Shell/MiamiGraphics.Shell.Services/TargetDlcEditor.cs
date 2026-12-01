using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.Services.Fx;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Shell.Services;

public static class TargetDlcEditor
{
	public sealed record DlcChild(string RpfName, byte[]? Bytes);

	public sealed record AnimLooseFile(string RelPath, byte[]? Bytes, string ContentXmlFileType, string? Contents = null);

	private static readonly string[] WeaponsRpfParentParts = new string[3] { "x64", "levels", "gta5" };

	private const string ContentXmlDevicePrefix = "dlc_PATCHDAY18NG";

	private const string ContentXmlChangeSet = "CCS_PATCHDAY18_NG_STREAMING";

	private const string ContentXmlFilesToEnableDevice = "dlc_PATCHDAY18ng";

	public const string MIAMI_WEAPON_RPF_NAME = "miami_weapon.rpf";

	public const string MIAMI_GUNS_SELECTED_RPF_NAME = "miami_guns_selected.rpf";

	public const string MIAMI_BILLBOARDS_RPF_NAME = "miami_billboards.rpf";

	public static bool RpfExistsInsideTarget(string targetDlcPath, string rpfName)
	{
		return TryRpfExistsInsideTarget(targetDlcPath, rpfName) == true;
	}

	public static bool? TryRpfExistsInsideTarget(string targetDlcPath, string rpfName)
	{
		if (!File.Exists(targetDlcPath))
		{
			return false;
		}
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(targetDlcPath);
			IArchiveDirectory archiveDirectory = NavigateTo(rageArchiveWrapper.Root, WeaponsRpfParentParts);
			if (archiveDirectory == null)
			{
				return false;
			}
			return archiveDirectory.GetFiles().Any((IArchiveFile f) => f.Name.Equals(rpfName, StringComparison.OrdinalIgnoreCase));
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static byte[]? ExtractRpfBytesFromTarget(string targetDlcPath, string rpfName)
	{
		if (!File.Exists(targetDlcPath))
		{
			return null;
		}
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(targetDlcPath);
			IArchiveDirectory archiveDirectory = NavigateTo(rageArchiveWrapper.Root, WeaponsRpfParentParts);
			if (archiveDirectory == null)
			{
				return null;
			}
			IArchiveBinaryFile archiveBinaryFile = archiveDirectory.GetFiles().OfType<IArchiveBinaryFile>().FirstOrDefault((IArchiveBinaryFile f) => f.Name.Equals(rpfName, StringComparison.OrdinalIgnoreCase));
			if (archiveBinaryFile == null)
			{
				return null;
			}
			using MemoryStream memoryStream = new MemoryStream();
			archiveBinaryFile.Export(memoryStream);
			return memoryStream.ToArray();
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static string? ComputeEmbeddedRpfSha256(string targetDlcPath, string rpfName)
	{
		byte[] array = ExtractRpfBytesFromTarget(targetDlcPath, rpfName);
		if (array == null)
		{
			return null;
		}
		using SHA256 sHA = SHA256.Create();
		return Convert.ToHexString(sHA.ComputeHash(array)).ToLowerInvariant();
	}

	public static void InjectRpfIntoTarget(string targetDlcPath, string rpfName, byte[] bytes, string? logicalDlcName = null)
	{
		if (!File.Exists(targetDlcPath))
		{
			throw new FileNotFoundException("Target DLC RPF not found.", targetDlcPath);
		}
		if (bytes == null || bytes.Length == 0)
		{
			throw new ArgumentException("bytes is null/empty", "bytes");
		}
		_ = new FileInfo(targetDlcPath).Length;
		using (RageArchiveWrapper7 rageArchiveWrapper = OpenWithLogicalName(targetDlcPath, logicalDlcName))
		{
			IArchiveDirectory archiveDirectory = NavigateTo(rageArchiveWrapper.Root, WeaponsRpfParentParts);
			if (archiveDirectory == null)
			{
				throw new InvalidOperationException("Target DLC missing path /" + string.Join("/", WeaponsRpfParentParts) + " - DLC structure unexpected.");
			}
			IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(rpfName, StringComparison.OrdinalIgnoreCase));
			if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
			{
				using MemoryStream stream = new MemoryStream(bytes);
				archiveBinaryFile.Import(stream);
			}
			else
			{
				if (archiveFile != null)
				{
					throw new InvalidOperationException("Target DLC has '" + rpfName + "' as a non-binary entry - RageLib can't replace it in place. Rebuild from template via RebuildFromTemplate() instead.");
				}
				IArchiveBinaryFile archiveBinaryFile2 = archiveDirectory.CreateBinaryFile();
				archiveBinaryFile2.Name = rpfName;
				archiveBinaryFile2.IsEncrypted = false;
				archiveBinaryFile2.IsCompressed = false;
				archiveBinaryFile2.UncompressedSize = bytes.LongLength;
				using MemoryStream stream2 = new MemoryStream(bytes);
				archiveBinaryFile2.Import(stream2);
			}
			rageArchiveWrapper.Flush();
		}
		_ = new FileInfo(targetDlcPath).Length;
	}

	private static void FixTargetDlcArchive(string dlcPath, string? logicalDlcName)
	{
		using (RageArchiveWrapper7 rageArchiveWrapper = OpenWithLogicalName(dlcPath, logicalDlcName))
		{
			rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
			rageArchiveWrapper.Flush();
		}
		ArchiveFixer.FixOrThrow(dlcPath);
	}

	public static void RebuildFromTemplate(string templatePath, string targetDlcPath, byte[]? hunterWeaponBytes, byte[]? hunterGunsSelectedBytes)
	{
		RebuildFromTemplate(templatePath, targetDlcPath, new DlcChild[2]
		{
			new DlcChild("miami_weapon.rpf", hunterWeaponBytes),
			new DlcChild("miami_guns_selected.rpf", hunterGunsSelectedBytes)
		});
	}

	public static void RebuildFromTemplate(string templatePath, string targetDlcPath, IReadOnlyList<DlcChild> children)
	{
		WeaponsCoreShadow.Ticket t = (File.Exists(templatePath) ? WeaponsCoreShadow.StartDlcRebuild(templatePath, targetDlcPath, (from c in children ?? Array.Empty<DlcChild>()
			where (object)c != null
			select (RpfName: c.RpfName, Bytes: c.Bytes)).ToList()) : null);
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			RebuildFromTemplateMg(templatePath, targetDlcPath, children);
			WeaponsCoreShadow.FinishDlcRebuild(t, targetDlcPath, null, stopwatch.ElapsedMilliseconds);
		}
		catch (Exception ex)
		{
			WeaponsCoreShadow.FinishDlcRebuild(t, targetDlcPath, ex.GetType().Name + ": " + ex.Message, stopwatch.ElapsedMilliseconds);
			throw;
		}
	}

	private static void RebuildFromTemplateMg(string templatePath, string targetDlcPath, IReadOnlyList<DlcChild> children)
	{
		if (!File.Exists(templatePath))
		{
			throw new FileNotFoundException(Loc.T("error.cleanDlcTemplateNotFound"), templatePath);
		}
		string directoryName = Path.GetDirectoryName(targetDlcPath);
		if (!string.IsNullOrEmpty(directoryName))
		{
			Directory.CreateDirectory(directoryName);
		}
		string text = targetDlcPath + ".building";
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
		List<DlcChild> list = (children ?? Array.Empty<DlcChild>()).Where((DlcChild c) =>
		{
			if ((object)c != null)
			{
				byte[] bytes = c.Bytes;
				if (bytes != null && bytes.Length > 0)
				{
					return !string.IsNullOrWhiteSpace(c.RpfName);
				}
			}
			return false;
		}).ToList();
		try
		{
			File.Copy(templatePath, text, overwrite: true);
			_ = new FileInfo(text).Length;
			string fileName = Path.GetFileName(targetDlcPath);
			foreach (DlcChild item in list)
			{
				InjectRpfIntoTarget(text, item.RpfName, item.Bytes, fileName);
				if (!EnsureContentXmlEntry(text, item.RpfName, fileName))
				{
					throw new InvalidOperationException(Loc.T("error.targetDlc.contentXmlRegisterFailed", ("rpfName", item.RpfName), ("v", Path.GetFileName(targetDlcPath))) + Loc.T("error.targetDlc.noDataFilesEntry"));
				}
			}
			_ = new FileInfo(text).Length;
			string text2 = null;
			if (File.Exists(targetDlcPath))
			{
				text2 = targetDlcPath + ".rollback";
				try
				{
					if (File.Exists(text2))
					{
						File.Delete(text2);
					}
					File.Move(targetDlcPath, text2);
				}
				catch (Exception)
				{
					text2 = null;
				}
			}
			File.Move(text, targetDlcPath, overwrite: true);
			try
			{
				FixTargetDlcArchive(targetDlcPath, fileName);
			}
			catch
			{
				if (text2 != null && File.Exists(text2))
				{
					try
					{
						File.Move(text2, targetDlcPath, overwrite: true);
					}
					catch (Exception)
					{
					}
				}
				throw;
			}
			finally
			{
				try
				{
					if (text2 != null && File.Exists(text2))
					{
						File.Delete(text2);
					}
				}
				catch
				{
				}
			}
			_ = new FileInfo(targetDlcPath).Length;
		}
		catch
		{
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
			throw;
		}
	}

	public static bool DeleteTargetDlc(string targetDlcPath)
	{
		if (!File.Exists(targetDlcPath))
		{
			return false;
		}
		try
		{
			File.Delete(targetDlcPath);
			return true;
		}
		catch (Exception)
		{
			throw;
		}
	}

	public static bool EnsureContentXmlEntry(string targetDlcPath, string rpfName, string? logicalDlcName = null)
	{
		if (!File.Exists(targetDlcPath))
		{
			return false;
		}
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = OpenWithLogicalName(targetDlcPath, logicalDlcName);
			if (!(rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile { IsCompressed: var isCompressed } archiveBinaryFile))
			{
				return false;
			}
			byte[] array = ReadRealBytes(archiveBinaryFile);
			if (array == null || array.Length == 0)
			{
				return false;
			}
			string text = DecodeXmlText(array);
			if (string.IsNullOrWhiteSpace(text))
			{
				return false;
			}
			XDocument xDocument;
			try
			{
				xDocument = XDocument.Parse(text);
			}
			catch (Exception)
			{
				return false;
			}
			string filenameValue = "dlc_PATCHDAY18NG:/%PLATFORM%/levels/gta5/" + rpfName;
			string filesToEnableValue = "dlc_PATCHDAY18ng:/%PLATFORM%/levels/gta5/" + rpfName;
			bool flag = false;
			XElement xElement = xDocument.Descendants("dataFiles").FirstOrDefault();
			if (xElement == null)
			{
				return false;
			}
			if (!xElement.Elements("Item").Any((XElement item) => (item.Element("filename")?.Value)?.Equals(filenameValue, StringComparison.OrdinalIgnoreCase) ?? false))
			{
				xElement.Add(new XElement("Item", new XElement("filename", filenameValue), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true"))));
				flag = true;
			}
			XElement xElement2 = xDocument.Descendants("Item").FirstOrDefault((XElement item) => (item.Element("changeSetName")?.Value)?.Equals("CCS_PATCHDAY18_NG_STREAMING", StringComparison.OrdinalIgnoreCase) ?? false);
			if (xElement2 == null)
			{
				return false;
			}
			XElement xElement3 = xElement2.Element("filesToEnable") ?? new XElement("filesToEnable");
			if (xElement3.Parent == null)
			{
				xElement2.Add(xElement3);
			}
			if (!xElement3.Elements("Item").Any((XElement it) => string.Equals(it.Value, filesToEnableValue, StringComparison.OrdinalIgnoreCase)))
			{
				xElement3.Add(new XElement("Item", filesToEnableValue));
				flag = true;
			}
			if (!flag)
			{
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
			byte[] buffer;
			if (isCompressed)
			{
				using MemoryStream memoryStream = new MemoryStream();
				using (DeflateStream deflateStream = new DeflateStream(memoryStream, CompressionMode.Compress, leaveOpen: true))
				{
					deflateStream.Write(bytes, 0, bytes.Length);
				}
				buffer = memoryStream.ToArray();
				archiveBinaryFile.IsCompressed = true;
				archiveBinaryFile.UncompressedSize = bytes.LongLength;
			}
			else
			{
				buffer = bytes;
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.UncompressedSize = bytes.LongLength;
			}
			using (MemoryStream stream = new MemoryStream(buffer))
			{
				archiveBinaryFile.Import(stream);
			}
			rageArchiveWrapper.Flush();
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public static void InstallAnimLooseFiles(string targetDlcPath, IReadOnlyList<AnimLooseFile> files, string? logicalDlcName = null)
	{
		if (!File.Exists(targetDlcPath))
		{
			throw new FileNotFoundException("Target DLC RPF not found.", targetDlcPath);
		}
		if (files == null || files.Count == 0)
		{
			return;
		}
		using (RageArchiveWrapper7 rageArchiveWrapper = OpenWithLogicalName(targetDlcPath, logicalDlcName))
		{
			foreach (AnimLooseFile file in files)
			{
				byte[] array = file?.Bytes;
				if (array != null && array.Length > 0 && !string.IsNullOrWhiteSpace(file.RelPath))
				{
					PlaceLooseFile(rageArchiveWrapper.Root, file.RelPath, file.Bytes);
				}
			}
			IArchiveBinaryFile archiveBinaryFile = (rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) as IArchiveBinaryFile) ?? throw new InvalidOperationException(Loc.T("error.contentXmlNotFoundInDlc"));
			bool isCompressed = archiveBinaryFile.IsCompressed;
			XDocument xDocument = XDocument.Parse(DecodeXmlText(ReadRealBytes(archiveBinaryFile)));
			XElement xElement = xDocument.Descendants("dataFiles").FirstOrDefault() ?? throw new InvalidOperationException(Loc.T("error.contentXmlNoDataFiles"));
			XElement xElement2 = xDocument.Descendants("Item").FirstOrDefault((XElement it) => string.Equals(it.Element("changeSetName")?.Value, "CCS_PATCHDAY18_NG_STREAMING", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException(Loc.T("error.contentXmlNoChangeSet", ("changeSet", "CCS_PATCHDAY18_NG_STREAMING")));
			XElement xElement3 = xElement2.Element("filesToEnable");
			if (xElement3 == null)
			{
				xElement3 = new XElement("filesToEnable");
				xElement2.Add(xElement3);
			}
			foreach (AnimLooseFile file2 in files)
			{
				if ((object)file2 == null || string.IsNullOrWhiteSpace(file2.RelPath))
				{
					continue;
				}
				string text = file2.RelPath.Replace('\\', '/').TrimStart('/');
				string dfName = "dlc_PATCHDAY18NG:/" + text;
				string feName = "dlc_PATCHDAY18ng:/" + text;
				if (!xElement.Elements("Item").Any((XElement it) => string.Equals(it.Element("filename")?.Value, dfName, StringComparison.OrdinalIgnoreCase)))
				{
					XElement xElement4 = new XElement("Item", new XElement("filename", dfName), new XElement("fileType", file2.ContentXmlFileType), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true")));
					if (!string.IsNullOrEmpty(file2.Contents))
					{
						xElement4.Add(new XElement("contents", file2.Contents));
					}
					xElement.Add(xElement4);
				}
				if (!xElement3.Elements("Item").Any((XElement it) => string.Equals(it.Value, feName, StringComparison.OrdinalIgnoreCase)))
				{
					xElement3.Add(new XElement("Item", feName));
				}
			}
			string s;
			using (StringWriter stringWriter = new StringWriter())
			{
				xDocument.Save(stringWriter, SaveOptions.None);
				s = stringWriter.ToString();
			}
			byte[] bytes = Encoding.UTF8.GetBytes(s);
			archiveBinaryFile.IsEncrypted = false;
			byte[] buffer;
			if (isCompressed)
			{
				using MemoryStream memoryStream = new MemoryStream();
				using (DeflateStream deflateStream = new DeflateStream(memoryStream, CompressionMode.Compress, leaveOpen: true))
				{
					deflateStream.Write(bytes, 0, bytes.Length);
				}
				buffer = memoryStream.ToArray();
				archiveBinaryFile.IsCompressed = true;
				archiveBinaryFile.UncompressedSize = bytes.LongLength;
			}
			else
			{
				buffer = bytes;
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.UncompressedSize = bytes.LongLength;
			}
			using (MemoryStream stream = new MemoryStream(buffer))
			{
				archiveBinaryFile.Import(stream);
			}
			rageArchiveWrapper.Flush();
		}
		FixTargetDlcArchive(targetDlcPath, logicalDlcName);
	}

	public static void PatchUpdateRpfDlcPatch(string updateRpfPath, string dlcName, string relPath, byte[] bytes)
	{
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException(Loc.T("error.updateRpfNotFound"), updateRpfPath);
		}
		if (bytes == null || bytes.Length <= 0)
		{
			throw new ArgumentException(Loc.T("error.targetDlc.bytesEmpty"), "bytes");
		}
		string text = updateRpfPath + ".mg_backup";
		if (!File.Exists(text))
		{
			File.Copy(updateRpfPath, text, overwrite: false);
		}
		using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath))
		{
			string relPath2 = "dlc_patch/" + dlcName + "/" + relPath;
			bytes = CarryLiveTracers(rageArchiveWrapper.Root, relPath2, bytes);
			PlaceLooseFile(rageArchiveWrapper.Root, relPath2, bytes);
			rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
			rageArchiveWrapper.Flush();
		}
		ArchiveFixer.FixOrThrow(updateRpfPath);
	}

	private static byte[] CarryLiveTracers(IArchiveDirectory root, string relPath, byte[] bytes)
	{
		if (!relPath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
		{
			return bytes;
		}
		try
		{
			string[] parts = relPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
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
			IArchiveFile archiveFile = archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return bytes;
			}
			byte[] array = FxMuzzleMetas.CarryOurs(RpfRealBytes.Get(archiveFile), bytes, out var _);
			if (array == null)
			{
				return bytes;
			}
			return array;
		}
		catch (Exception)
		{
			return bytes;
		}
	}

	private static void PlaceLooseFile(IArchiveDirectory root, string relPath, byte[] bytes)
	{
		string[] array = relPath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			return;
		}
		IArchiveDirectory archiveDirectory = root;
		for (int i = 0; i < array.Length - 1; i++)
		{
			string name = array[i];
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 == null)
			{
				archiveDirectory2 = archiveDirectory.CreateDirectory();
				archiveDirectory2.Name = name;
			}
			archiveDirectory = archiveDirectory2;
		}
		string fileName = array[^1];
		if (RpfEntrySanity.RejectReason(fileName, bytes) != null)
		{
			return;
		}
		bool flag = RpfEntrySanity.IsRsc7(bytes);
		if (archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile && !flag)
		{
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.UncompressedSize = bytes.LongLength;
			using MemoryStream stream = new MemoryStream(bytes);
			archiveBinaryFile.Import(stream);
			return;
		}
		if (flag)
		{
			IArchiveResourceFile archiveResourceFile = archiveDirectory.CreateResourceFile();
			archiveResourceFile.Name = fileName;
			using MemoryStream stream2 = new MemoryStream(bytes);
			archiveResourceFile.Import(stream2);
			return;
		}
		IArchiveBinaryFile archiveBinaryFile2 = archiveDirectory.CreateBinaryFile();
		archiveBinaryFile2.Name = fileName;
		archiveBinaryFile2.IsEncrypted = false;
		archiveBinaryFile2.IsCompressed = false;
		archiveBinaryFile2.UncompressedSize = bytes.LongLength;
		using MemoryStream stream3 = new MemoryStream(bytes);
		archiveBinaryFile2.Import(stream3);
	}

	private static RageArchiveWrapper7 OpenWithLogicalName(string path, string? logicalName)
	{
		if (string.IsNullOrEmpty(logicalName))
		{
			return RageArchiveWrapper7.Open(path);
		}
		FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite);
		try
		{
			return RageArchiveWrapper7.Open(fileStream, logicalName);
		}
		catch
		{
			fileStream.Dispose();
			throw;
		}
	}

	public static string TryDiagnosticOpen(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return "missing (" + path + ")";
			}
			long length = new FileInfo(path).Length;
			using RageArchiveWrapper7 rageArchiveWrapper = OpenWithLogicalName(path, "dlc.rpf");
			int value = rageArchiveWrapper.Root?.GetFiles()?.Length ?? (-1);
			return $"OK size={length:N0} rootFiles={value}";
		}
		catch (Exception ex)
		{
			return "FAIL " + ex.GetType().Name + ": " + ex.Message;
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

	private static byte[] ReadRealBytes(IArchiveBinaryFile binFile)
	{
		using MemoryStream memoryStream = new MemoryStream();
		binFile.Export(memoryStream);
		byte[] array = memoryStream.ToArray();
		if (binFile.IsEncrypted)
		{
			uint num = (uint)((int)GTA5Hash.CalculateHash(binFile.Name) + (int)binFile.UncompressedSize + 61) % 101u;
			byte[] array2 = GTA5Constants.PC_NG_KEYS[num];
			if (array2 != null && array2.Length > 0)
			{
				array = GTA5Crypto.Decrypt(array, array2);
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
			return string.Empty;
		}
		using MemoryStream stream = new MemoryStream(bytes);
		using StreamReader streamReader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
		string text = streamReader.ReadToEnd();
		if (LooksLikeXml(text))
		{
			return text;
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
		return string.Empty;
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
}
