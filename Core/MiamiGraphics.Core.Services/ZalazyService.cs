using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Services;

public static class ZalazyService
{
	public enum Part
	{
		Climbs,
		Bans
	}

	public sealed class Variant
	{
		public string Server { get; }

		public string FileName { get; }

		public string EnableItem { get; }

		public string RelPath { get; }

		public Part Part { get; }

		public Variant(string server, string fileName, Part part = Part.Climbs)
		{
			Server = server;
			FileName = fileName;
			EnableItem = "update:/" + fileName;
			RelPath = fileName.ToLowerInvariant();
			Part = part;
		}
	}

	public sealed record Op(Part Part, Variant? Keep, byte[]? Bytes);

	public sealed record PackState(string? Climbs, string? Bans, bool Legacy);

	public static readonly Variant Gta5Rp = new Variant("gta5rp", "zalazu.rpf");

	public static readonly Variant Majestic = new Variant("majestic", "mirz.rpf");

	public static readonly Variant[] All = new Variant[2] { Gta5Rp, Majestic };

	public static readonly Variant BansGta5Rp = new Variant("gta5rp", "zalazu_bans.rpf", Part.Bans);

	public static readonly Variant BansMajestic = new Variant("majestic", "mirz_bans.rpf", Part.Bans);

	public static readonly Variant[] AllBans = new Variant[2] { BansGta5Rp, BansMajestic };

	internal static readonly HashSet<string> LegacyBansMarkers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "bansmcl.ymap", "bans_mcl.ytyp", "guccimcl.ymap", "gucci_mcl.ytyp", "mirzxglow.ymap", "mirzys.ymap", "fw.ytyp" };

	private const string LegacyRelPath = "x64/patch/anim/zalaz.rpf";

	private const string LegacyFileName = "zalaz.rpf";

	private static readonly string[] LegacyRootFiles = new string[1] { "slivkimods.rpf" };

	public const string TargetChangeSet = "CCS_TITLE_UPDATE_STREAMING";

	private const string RootName = "CDataFileMgr__ContentsOfDataFileXml";

	public static Variant ByServer(string? server)
	{
		if (!string.Equals(server, "majestic", StringComparison.OrdinalIgnoreCase))
		{
			return Gta5Rp;
		}
		return Majestic;
	}

	public static Variant BansByServer(string? server)
	{
		if (!string.Equals(server, "majestic", StringComparison.OrdinalIgnoreCase))
		{
			return BansGta5Rp;
		}
		return BansMajestic;
	}

	public static bool Apply(string updateRpfPath, Variant variant, byte[] rpfBytes)
	{
		if (variant == null)
		{
			throw new ArgumentNullException("variant");
		}
		return Set(updateRpfPath, new Op(variant.Part, variant, rpfBytes));
	}

	public static bool Set(string updateRpfPath, params Op[] ops)
	{
		return Mutate(updateRpfPath, Prepare(ops));
	}

	public static void SetOn(IArchiveDirectory root, params Op[] ops)
	{
		MutateOn(root, Prepare(ops));
	}

	private static List<Op> Prepare(Op[] ops)
	{
		List<Op> list = new List<Op>();
		foreach (Op op in ops)
		{
			if (op.Keep == null)
			{
				list.Add(op with
				{
					Bytes = null
				});
				continue;
			}
			if (op.Keep.Part != op.Part)
			{
				throw new ArgumentException("zalazy: variant of another part", "ops");
			}
			if (op.Bytes == null || op.Bytes.Length == 0)
			{
				throw new ArgumentException("zalazy rpf bytes empty", "ops");
			}
			list.Add(op with
			{
				Bytes = ReadableAs(op.Bytes, op.Keep.FileName)
			});
		}
		return list;
	}

	public static bool RemoveBans(string updateRpfPath)
	{
		return Set(updateRpfPath, new Op(Part.Bans, null, null));
	}

	public static PackState? Inspect(string updateRpfPath)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			return InspectOn(rageArchiveWrapper.Root);
		}
		catch
		{
			return null;
		}
	}

	public static PackState? InspectOn(IArchiveDirectory root)
	{
		try
		{
			IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return new PackState(null, null, Legacy: false);
			}
			XDocument doc = XDocument.Parse(DecodeText(ReadEntryDecoded(archiveFile)));
			string text = null;
			string bans = null;
			bool flag = false;
			Variant[] all = All;
			foreach (Variant variant in all)
			{
				if (Present(variant) is IArchiveBinaryFile bin)
				{
					if (text == null)
					{
						text = variant.Server;
					}
					flag |= HasLegacyBans(bin);
				}
			}
			all = AllBans;
			foreach (Variant variant2 in all)
			{
				if (Present(variant2) != null)
				{
					bans = variant2.Server;
					break;
				}
			}
			return new PackState(text, bans, flag);
			IArchiveFile? Present(Variant v)
			{
				if (!DataFilesHas(doc, v.RelPath))
				{
					return null;
				}
				return root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(v.FileName, StringComparison.OrdinalIgnoreCase));
			}
		}
		catch
		{
			return null;
		}
	}

	private static bool HasLegacyBans(IArchiveBinaryFile bin)
	{
		try
		{
			using MemoryStream memoryStream = new MemoryStream();
			bin.Export(memoryStream);
			memoryStream.Position = 0L;
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(memoryStream, bin.Name, leaveOpen: true);
			return rageArchiveWrapper.Root.GetFiles().Any((IArchiveFile f) => LegacyBansMarkers.Contains(f.Name ?? ""));
		}
		catch
		{
			return false;
		}
	}

	internal static byte[] ReadableAs(byte[] rpfBytes, string fileName)
	{
		RpfCheck rpfCheck = RpfEncryptionCheck.Inspect(rpfBytes, fileName);
		if (!rpfCheck.IsRpf7 || rpfCheck.GameCanRead || rpfCheck.Declared != RpfTocMode.Ng)
		{
			return rpfBytes;
		}
		string directoryName = Path.GetDirectoryName(ArchiveFixer.ResolveExePath());
		if (directoryName == null || !NgHeaderSealer.KeysAvailable(directoryName))
		{
			return rpfBytes;
		}
		return NgHeaderSealer.ResealForName(rpfBytes, fileName, directoryName) ?? throw new InvalidOperationException(Loc.T("error.climbs.packUnreadable", ("file", fileName)));
	}

	public static bool Remove(string updateRpfPath)
	{
		return Set(updateRpfPath, new Op(Part.Climbs, null, null));
	}

	public static string? AppliedServer(string updateRpfPath)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return null;
			}
			XDocument doc = XDocument.Parse(DecodeText(ReadEntryDecoded(archiveFile)));
			Variant[] all = All;
			foreach (Variant v in all)
			{
				bool flag = DataFilesHas(doc, v.RelPath);
				bool flag2 = rageArchiveWrapper.Root.GetFiles().Any((IArchiveFile f) => f.Name.Equals(v.FileName, StringComparison.OrdinalIgnoreCase));
				if (flag & flag2)
				{
					return v.Server;
				}
			}
			return null;
		}
		catch
		{
			return null;
		}
	}

	public static bool IsApplied(string updateRpfPath)
	{
		return AppliedServer(updateRpfPath) != null;
	}

	private static Variant[] VariantsOf(Part part)
	{
		if (part != Part.Bans)
		{
			return All;
		}
		return AllBans;
	}

	private static bool Mutate(string updateRpfPath, IReadOnlyList<Op> ops)
	{
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		MutateOn(rageArchiveWrapper.Root, ops);
		rageArchiveWrapper.Flush();
		return true;
	}

	private static void MutateOn(IArchiveDirectory root, IReadOnlyList<Op> ops)
	{
		IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile == null)
		{
			throw UpdateRpfContentXml.Missing(root);
		}
		XDocument doc = XDocument.Parse(DecodeText(ReadEntryDecoded(archiveFile)));
		foreach (Op op in ops)
		{
			IEnumerable<string> enumerable = from v in VariantsOf(op.Part)
				select v.RelPath;
			if (op.Part == Part.Climbs)
			{
				enumerable = enumerable.Concat(LegacyRootFiles.Select((string f) => f.ToLowerInvariant())).Append("x64/patch/anim/zalaz.rpf");
			}
			RemoveEntries(doc, enumerable.ToHashSet(StringComparer.OrdinalIgnoreCase));
			if (op.Keep != null)
			{
				AddEntry(doc, op.Keep);
			}
		}
		if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
		{
			byte[] array = SerializeXml(doc);
			archiveBinaryFile.Import(new MemoryStream(array));
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.UncompressedSize = (uint)array.Length;
		}
		foreach (Op op2 in ops)
		{
			Variant keep = op2.Keep;
			Variant[] array2 = VariantsOf(op2.Part);
			foreach (Variant variant in array2)
			{
				if (keep == null || !(variant.Server == keep.Server))
				{
					DeleteRootFile(root, variant.FileName);
				}
			}
			if (op2.Part == Part.Climbs)
			{
				DeleteLegacyFile(root);
				string[] legacyRootFiles = LegacyRootFiles;
				foreach (string fileName in legacyRootFiles)
				{
					DeleteRootFile(root, fileName);
				}
			}
			if (keep != null)
			{
				byte[] bytes = op2.Bytes;
				IArchiveBinaryFile obj = (root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(keep.FileName, StringComparison.OrdinalIgnoreCase)) as IArchiveBinaryFile) ?? root.CreateBinaryFile();
				obj.Name = keep.FileName;
				obj.Import(new MemoryStream(bytes));
				obj.IsCompressed = false;
				obj.IsEncrypted = false;
				obj.UncompressedSize = (uint)bytes.Length;
			}
		}
	}

	private static void DeleteRootFile(IArchiveDirectory root, string fileName)
	{
		IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase));
		if (archiveFile == null)
		{
			return;
		}
		try
		{
			root.DeleteFile(archiveFile);
		}
		catch
		{
		}
	}

	private static void DeleteLegacyFile(IArchiveDirectory root)
	{
		IArchiveDirectory archiveDirectory = Descend(Descend(Descend(root, "x64"), "patch"), "anim");
		if (archiveDirectory == null)
		{
			return;
		}
		IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("zalaz.rpf", StringComparison.OrdinalIgnoreCase));
		if (archiveFile == null)
		{
			return;
		}
		try
		{
			archiveDirectory.DeleteFile(archiveFile);
		}
		catch
		{
		}
	}

	internal static string? UpdateRelPath(string? value)
	{
		string text = (value ?? string.Empty).Trim().Replace('\\', '/');
		if (!text.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		text = text.Substring("update:/".Length).TrimStart('/');
		text = text.Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase);
		return text.ToLowerInvariant();
	}

	private static bool IsPath(string? value, string relPath)
	{
		return string.Equals(UpdateRelPath(value), relPath, StringComparison.OrdinalIgnoreCase);
	}

	private static bool DataFilesHas(XDocument doc, string relPath)
	{
		return (doc.Root?.Element("dataFiles"))?.Elements("Item").Any((XElement it) => IsPath(it.Element("filename")?.Value, relPath)) ?? false;
	}

	private static void AddEntry(XDocument doc, Variant variant)
	{
		XElement xElement = doc.Root ?? throw new InvalidOperationException("content.xml has no root.");
		XElement xElement2 = xElement.Element("dataFiles");
		if (xElement2 == null)
		{
			xElement2 = new XElement("dataFiles");
			xElement.AddFirst(xElement2);
		}
		if (!DataFilesHas(doc, variant.RelPath))
		{
			xElement2.Add(new XElement("Item", new XElement("filename", variant.EnableItem), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true"))));
		}
		XElement xElement3 = FindTargetFilesToEnable(xElement, createMissing: true);
		if (xElement3 != null && !xElement3.Elements("Item").Any((XElement i) => IsPath(i.Value, variant.RelPath)))
		{
			xElement3.Add(new XElement("Item", variant.EnableItem));
		}
	}

	private static void RemoveEntries(XDocument doc, IReadOnlySet<string> relPaths)
	{
		XElement root = doc.Root;
		if (root == null)
		{
			return;
		}
		foreach (XElement item in root.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
		{
			if (Matches((item.Element("filename")?.Value ?? "").Trim()))
			{
				item.Remove();
			}
		}
		foreach (XElement item2 in root.Descendants("filesToEnable").ToList())
		{
			foreach (XElement item3 in item2.Elements("Item").ToList())
			{
				if (Matches(item3.Value.Trim()))
				{
					item3.Remove();
				}
			}
		}
		bool Matches(string value)
		{
			string text = UpdateRelPath(value);
			if (text != null)
			{
				return relPaths.Contains(text);
			}
			return false;
		}
	}

	internal static XElement? FindTargetFilesToEnable(XElement root, bool createMissing)
	{
		XElement xElement = root.Element("contentChangeSets");
		if (xElement == null)
		{
			if (!createMissing)
			{
				return null;
			}
			xElement = new XElement("contentChangeSets");
			root.Add(xElement);
		}
		List<XElement> list = xElement.Elements("Item").ToList();
		XElement xElement2 = list.FirstOrDefault((XElement i) => string.Equals(i.Element("changeSetName")?.Value?.Trim(), "CCS_TITLE_UPDATE_STREAMING", StringComparison.OrdinalIgnoreCase));
		if (xElement2 != null)
		{
			return EnsureFilesToEnable(xElement2);
		}
		XElement xElement3 = null;
		int num = -1;
		foreach (XElement item in list)
		{
			if (item.Element("executionConditions") == null)
			{
				int num2 = item.Element("filesToEnable")?.Elements("Item").Count() ?? 0;
				if (num2 > num)
				{
					num = num2;
					xElement3 = item;
				}
			}
		}
		if (xElement3 != null)
		{
			return EnsureFilesToEnable(xElement3);
		}
		if (!createMissing)
		{
			return null;
		}
		XElement xElement4 = new XElement("Item", new XElement("changeSetName", "CCS_TITLE_UPDATE_STREAMING"), new XElement("filesToEnable"));
		xElement.Add(xElement4);
		return xElement4.Element("filesToEnable");
	}

	internal static XElement EnsureFilesToEnable(XElement changeSetItem)
	{
		XElement xElement = changeSetItem.Element("filesToEnable");
		if (xElement == null)
		{
			xElement = new XElement("filesToEnable");
			changeSetItem.Add(xElement);
		}
		return xElement;
	}

	private static IArchiveDirectory? Descend(IArchiveDirectory? dir, string name)
	{
		return dir?.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
	}

	internal static byte[] ReadEntryDecoded(IArchiveFile file, string? where = null)
	{
		try
		{
			return ReadEntryDecodedCore(file);
		}
		catch (InvalidDataException ex)
		{
			long value = -1L;
			long value2 = -1L;
			bool? flag = null;
			bool? flag2 = null;
			if (file is IArchiveBinaryFile archiveBinaryFile)
			{
				try
				{
					value = archiveBinaryFile.CompressedSize;
					value2 = archiveBinaryFile.UncompressedSize;
					flag = archiveBinaryFile.IsCompressed;
					flag2 = archiveBinaryFile.IsEncrypted;
				}
				catch
				{
				}
			}
			string value3 = $"запись «{where ?? file.Name}» (размер {file.Size}" + ((!flag.HasValue) ? "" : $", сжата {(flag.Value ? "да" : "нет")}, зашифрована {((flag2 == true) ? "да" : "нет")}, в архиве {value}, распакованная {value2}") + ")";
			throw new InvalidDataException($"{value3}: {ex.GetType().Name}: {ex.Message}", ex);
		}
	}

	private static byte[] ReadEntryDecodedCore(IArchiveFile file)
	{
		if (file is IArchiveBinaryFile archiveBinaryFile)
		{
			using MemoryStream memoryStream = new MemoryStream();
			archiveBinaryFile.Export(memoryStream);
			byte[] array = memoryStream.ToArray();
			if (archiveBinaryFile.IsEncrypted)
			{
				uint num = (uint)((int)GTA5Hash.CalculateHash(archiveBinaryFile.Name) + (int)archiveBinaryFile.UncompressedSize + 61) % 101u;
				byte[][] pC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
				byte[] array2 = ((pC_NG_KEYS != null) ? pC_NG_KEYS[num] : null);
				if (array2 != null && array2.Length != 0)
				{
					array = GTA5Crypto.Decrypt(array, array2);
				}
			}
			if (archiveBinaryFile.IsCompressed)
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
		using MemoryStream memoryStream3 = new MemoryStream();
		file.Export(memoryStream3);
		return memoryStream3.ToArray();
	}

	internal static string DecodeText(byte[] bytes)
	{
		string text = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true).ReadToEnd();
		if (!text.TrimStart('\ufeff', ' ', '\t', '\r', '\n').StartsWith("<"))
		{
			text = Encoding.Unicode.GetString(bytes);
		}
		int num = text.IndexOf('<');
		if (num > 0)
		{
			text = text.Substring(num);
		}
		int num2 = text.IndexOf("</CDataFileMgr__ContentsOfDataFileXml>", StringComparison.OrdinalIgnoreCase);
		if (num2 >= 0)
		{
			text = text.Substring(0, num2 + "</CDataFileMgr__ContentsOfDataFileXml>".Length);
		}
		else
		{
			int num3 = text.LastIndexOf('>');
			if (num3 >= 0)
			{
				text = text.Substring(0, num3 + 1);
			}
		}
		return text;
	}

	internal static byte[] SerializeXml(XDocument doc)
	{
		StringBuilder stringBuilder = new StringBuilder();
		using (XmlWriter writer = XmlWriter.Create(stringBuilder, new XmlWriterSettings
		{
			Indent = true,
			IndentChars = "    ",
			NewLineChars = "\n",
			Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
			OmitXmlDeclaration = false
		}))
		{
			doc.Save(writer);
		}
		return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(stringBuilder.ToString());
	}
}
