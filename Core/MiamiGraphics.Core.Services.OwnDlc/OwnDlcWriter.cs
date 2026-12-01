using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Services.Billboards;
using MiamiGraphics.Core.Services.Mapping;
using MiamiGraphics.Core.Services.Vegetation.Dlc;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.OwnDlc;

public static class OwnDlcWriter
{
	public static readonly OwnDlcPack Mapping = new OwnDlcPack("miami_mapping", "dlc_MIAMI_MAP", 100);

	public static readonly OwnDlcPack Billboards = new OwnDlcPack("miami_billboards", "dlc_MIAMI_BB", 101);

	public static readonly OwnDlcPack Majestic = new OwnDlcPack("miami_majestic", "dlc_MIAMI_MJ", 20);

	public static readonly OwnDlcPack MajesticLate = new OwnDlcPack("miami_majestic_late", "dlc_MIAMI_MJL", 99);

	public const string MarkerName = "miami_dlc_host.json";

	private const string LateSuffix = "_late.rpf";

	public static OwnDlcSwap Write(string gtaRoot, OwnDlcPack pack, IReadOnlyList<OwnDlcPart> parts, string workDir)
	{
		if (string.IsNullOrWhiteSpace(gtaRoot))
		{
			throw new ArgumentException("no game folder", "gtaRoot");
		}
		if (parts == null)
		{
			parts = Array.Empty<OwnDlcPart>();
		}
		Validate(parts);
		RecoverInterrupted(gtaRoot, pack);
		string text = pack.DlcRpfPath(gtaRoot);
		string text2 = null;
		string text3 = null;
		if (parts.Count > 0)
		{
			VanillaGameIndex.EnsureKeys();
			if (!ArchiveFixer.CanFix())
			{
				throw new InvalidOperationException("ArchiveFix and game keys are missing: the DLC cannot be sealed.");
			}
			text3 = BuildDir(gtaRoot, pack, workDir);
			try
			{
				text2 = Build(text3, pack, parts);
			}
			catch
			{
				VegetationDlcWriter.TryDeleteDir(text3);
				throw;
			}
		}
		bool flag = File.Exists(text);
		if (text2 == null && !flag)
		{
			return new OwnDlcSwap(text, placed: false, hadOld: false, 0L);
		}
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(text));
			string text4 = null;
			if (text2 != null)
			{
				text4 = text + ".mgnew";
				if (File.Exists(text4))
				{
					File.Delete(text4);
				}
				File.Move(text2, text4);
			}
			if (flag)
			{
				if (File.Exists(text + ".mgold"))
				{
					File.Delete(text + ".mgold");
				}
				File.Move(text, text + ".mgold");
			}
			if (text4 != null)
			{
				File.Move(text4, text);
			}
			return new OwnDlcSwap(text, text4 != null, flag, (text4 != null) ? new FileInfo(text).Length : 0);
		}
		catch
		{
			try
			{
				if (!File.Exists(text) && File.Exists(text + ".mgold"))
				{
					File.Move(text + ".mgold", text);
				}
				if (File.Exists(text + ".mgnew"))
				{
					File.Delete(text + ".mgnew");
				}
			}
			catch
			{
			}
			throw;
		}
		finally
		{
			if (text3 != null)
			{
				VegetationDlcWriter.TryDeleteDir(text3);
			}
		}
	}

	public static void RecoverInterrupted(string gtaRoot, OwnDlcPack pack)
	{
		string text = pack.DlcRpfPath(gtaRoot);
		try
		{
			if (!File.Exists(text) && File.Exists(text + ".mgold"))
			{
				File.Move(text + ".mgold", text);
			}
			if (File.Exists(text + ".mgnew"))
			{
				File.Delete(text + ".mgnew");
			}
			string directoryName = Path.GetDirectoryName(pack.PackDir(gtaRoot));
			if (!Directory.Exists(directoryName))
			{
				return;
			}
			foreach (string item in Directory.EnumerateDirectories(directoryName, BuildDirPrefix(pack) + "*"))
			{
				VegetationDlcWriter.TryDeleteDir(item);
			}
		}
		catch
		{
		}
	}

	private static string BuildDirPrefix(OwnDlcPack pack)
	{
		return ".mgbuild-" + pack.Name + "-";
	}

	private static string BuildDir(string gtaRoot, OwnDlcPack pack, string workDir)
	{
		string path = BuildDirPrefix(pack) + Guid.NewGuid().ToString("N");
		try
		{
			string text = Path.Combine(Path.GetDirectoryName(pack.PackDir(gtaRoot)), path);
			Directory.CreateDirectory(text);
			return text;
		}
		catch
		{
			string text2 = Path.Combine(Path.GetFullPath(workDir), path);
			Directory.CreateDirectory(text2);
			return text2;
		}
	}

	public static void Wipe(string gtaRoot, OwnDlcPack pack)
	{
		string path = pack.PackDir(gtaRoot);
		if (Directory.Exists(path))
		{
			Directory.Delete(path, recursive: true);
		}
	}

	public static HashSet<string>? Files(string gtaRoot, OwnDlcPack pack)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string text = pack.DlcRpfPath(gtaRoot);
		if (!File.Exists(text))
		{
			return hashSet;
		}
		try
		{
			VanillaGameIndex.EnsureKeys();
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(text);
			IArchiveFile[] array = rageArchiveWrapper.Root.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals("x64", StringComparison.OrdinalIgnoreCase))?.GetFiles() ?? Array.Empty<IArchiveFile>();
			foreach (IArchiveFile archiveFile in array)
			{
				hashSet.Add(archiveFile.Name.ToLowerInvariant());
			}
			return hashSet;
		}
		catch
		{
			return null;
		}
	}

	public static Dictionary<string, OwnDlcPart>? Extract(string gtaRoot, OwnDlcPack pack, IEnumerable<string> files, string outDir, OwnDlcPack? late = null)
	{
		Dictionary<string, OwnDlcPart> dictionary = new Dictionary<string, OwnDlcPart>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
		string text = pack.DlcRpfPath(gtaRoot);
		if (!File.Exists(text) || hashSet.Count == 0)
		{
			return dictionary;
		}
		try
		{
			VanillaGameIndex.EnsureKeys();
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(text);
			Dictionary<string, List<string>> dictionary2 = PartRequests(gtaRoot, rageArchiveWrapper, pack, late);
			IArchiveDirectory? archiveDirectory = rageArchiveWrapper.Root.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals("x64", StringComparison.OrdinalIgnoreCase));
			Directory.CreateDirectory(outDir);
			IArchiveFile[] array = archiveDirectory?.GetFiles() ?? Array.Empty<IArchiveFile>();
			foreach (IArchiveFile archiveFile in array)
			{
				if (hashSet.Contains(archiveFile.Name) && archiveFile is IArchiveBinaryFile archiveBinaryFile)
				{
					string text2 = Path.Combine(outDir, archiveFile.Name.ToLowerInvariant());
					using (FileStream stream = File.Create(text2))
					{
						archiveBinaryFile.Export(stream);
					}
					dictionary[archiveFile.Name] = OwnDlcPart.FromFile(archiveFile.Name.ToLowerInvariant(), text2, dictionary2.TryGetValue(archiveFile.Name, out var value) ? value : new List<string>());
				}
			}
			return dictionary;
		}
		catch
		{
			return null;
		}
	}

	public static Dictionary<string, OwnDlcPart>? Locate(string gtaRoot, OwnDlcPack pack, IEnumerable<string> files, OwnDlcPack? late = null)
	{
		Dictionary<string, OwnDlcPart> dictionary = new Dictionary<string, OwnDlcPart>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
		string text = pack.DlcRpfPath(gtaRoot);
		if (!File.Exists(text) || hashSet.Count == 0)
		{
			return dictionary;
		}
		try
		{
			VanillaGameIndex.EnsureKeys();
			Dictionary<string, List<string>> dictionary2;
			using (RageArchiveWrapper7 arc = RageArchiveWrapper7.OpenRead(text))
			{
				dictionary2 = PartRequests(gtaRoot, arc, pack, late);
			}
			RpfFile rpfFile = new RpfFile(text, "dlc.rpf");
			string error = null;
			rpfFile.ScanStructure((string _) =>
			{
			}, (string e) =>
			{
				if (error == null)
				{
					error = e;
				}
			});
			if (error != null)
			{
				return null;
			}
			long length = new FileInfo(text).Length;
			foreach (RpfBinaryFileEntry item in (rpfFile.AllEntries ?? new List<RpfEntry>()).OfType<RpfBinaryFileEntry>())
			{
				if (item.File == rpfFile && hashSet.Contains(item.Name) && string.Equals(item.Parent?.Name, "x64", StringComparison.OrdinalIgnoreCase) && item.Parent?.Parent?.Parent == null)
				{
					if (item.FileSize != 0 || item.IsEncrypted)
					{
						return null;
					}
					long num = rpfFile.StartPos + 512L * (long)item.FileOffset;
					long num2 = item.FileUncompressedSize;
					if (num2 < 16 || num + num2 > length)
					{
						return null;
					}
					string file = item.Name.ToLowerInvariant();
					dictionary[item.Name] = OwnDlcPart.InFile(file, text, num, num2, dictionary2.TryGetValue(item.Name, out var value) ? value : new List<string>());
				}
			}
			return dictionary;
		}
		catch
		{
			return null;
		}
	}

	private static Dictionary<string, List<string>> PartRequests(string gtaRoot, RageArchiveWrapper7 arc, OwnDlcPack pack, OwnDlcPack? late)
	{
		Dictionary<string, List<string>> dictionary = ItypRequests(arc, pack);
		if (late != null && File.Exists(late.DlcRpfPath(gtaRoot)))
		{
			using RageArchiveWrapper7 arc2 = RageArchiveWrapper7.OpenRead(late.DlcRpfPath(gtaRoot));
			foreach (KeyValuePair<string, List<string>> item in ItypRequests(arc2, late))
			{
				item.Deconstruct(out var key, out var value);
				string late2 = key;
				List<string> source = value;
				string text = MainOfLate(late2);
				if (text == null)
				{
					continue;
				}
				if (!dictionary.TryGetValue(text, out List<string> have))
				{
					value = (dictionary[text] = (have = new List<string>()));
				}
				foreach (string item2 in source.Where((string y) => !have.Contains(y, StringComparer.OrdinalIgnoreCase)))
				{
					have.Add(item2);
				}
			}
		}
		return dictionary;
	}

	private static Dictionary<string, List<string>> ItypRequests(RageArchiveWrapper7 arc, OwnDlcPack pack)
	{
		Dictionary<string, List<string>> dictionary = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
		IArchiveFile archiveFile = arc.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile == null)
		{
			return dictionary;
		}
		XDocument xDocument = XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile)));
		string text = pack.Device + ":/x64/";
		foreach (XElement item in xDocument.Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			if (!string.Equals(item.Element("fileType")?.Value, "DLC_ITYP_REQUEST", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text2 = item.Element("filename")?.Value?.Trim() ?? "";
			if (!text2.StartsWith(text, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text3 = text2;
			int length = text.Length;
			string text4 = text3.Substring(length, text3.Length - length);
			int num = text4.IndexOf('/');
			if (num > 0 && num != text4.Length - 1)
			{
				string key = text4.Substring(0, num);
				if (!dictionary.TryGetValue(key, out var value))
				{
					value = (dictionary[key] = new List<string>());
				}
				List<string> list2 = value;
				text3 = text4;
				length = num + 1;
				list2.Add(text3.Substring(length, text3.Length - length));
			}
		}
		return dictionary;
	}

	public static string LateName(string file)
	{
		return Path.GetFileNameWithoutExtension(file) + "_late.rpf";
	}

	private static string? MainOfLate(string late)
	{
		if (!late.EndsWith("_late.rpf", StringComparison.OrdinalIgnoreCase) || late.Length <= "_late.rpf".Length)
		{
			return null;
		}
		int length = "_late.rpf".Length;
		return late.Substring(0, late.Length - length) + ".rpf";
	}

	public static bool IsLateFile(string name)
	{
		if (name.StartsWith("miami_", StringComparison.OrdinalIgnoreCase))
		{
			return name.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static List<OwnDlcPart> LateParts(IReadOnlyList<OwnDlcPart> parts, string dir)
	{
		List<OwnDlcPart> list = new List<OwnDlcPart>();
		if (parts.Count == 0)
		{
			return list;
		}
		VanillaGameIndex.EnsureKeys();
		Directory.CreateDirectory(dir);
		foreach (OwnDlcPart part in parts)
		{
			List<Rpf7Entry> entries = new List<Rpf7Entry>();
			using (Stream stream = ((part.SealedPath == null) ? new MemoryStream(part.Sealed) : (part.IsRange ? part.Entry(part.File).OpenRead() : null)))
			{
				using RageArchiveWrapper7 rageArchiveWrapper = ((stream != null) ? RageArchiveWrapper7.Open(stream, part.File, leaveOpen: true) : RageArchiveWrapper7.OpenRead(part.SealedPath));
				Walk(rageArchiveWrapper.Root, "");
			}
			if (entries.Count == 0)
			{
				continue;
			}
			string text = LateName(part.File);
			string text2 = Path.Combine(dir, text);
			Rpf7Writer.Write(text2, entries);
			if (!VegetationDlcWriter.SealArchive(text2, text))
			{
				throw new InvalidOperationException("ArchiveFix did not seal " + text + ".");
			}
			list.Add(OwnDlcPart.FromFile(text, text2, part.Ytyps.Where((string y) => entries.Any((Rpf7Entry e) => e.ArchivePath.Equals(y.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))).ToList()));
			void Walk(IArchiveDirectory d, string prefix)
			{
				IArchiveFile[] files = d.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					if (IsLateFile(archiveFile.Name))
					{
						byte[] array = BillboardArchiveNav.Export(archiveFile);
						if (array != null)
						{
							entries.Add(Rpf7Entry.FromBytes(prefix + archiveFile.Name, array));
						}
					}
				}
				IArchiveDirectory[] directories = d.GetDirectories();
				foreach (IArchiveDirectory archiveDirectory in directories)
				{
					Walk(archiveDirectory, prefix + archiveDirectory.Name + "/");
				}
			}
		}
		return list;
	}

	private static string Build(string dir, OwnDlcPack pack, IReadOnlyList<OwnDlcPart> parts)
	{
		List<Rpf7Entry> list = new List<Rpf7Entry>
		{
			Rpf7Entry.FromBytes("content.xml", ContentXml(pack, parts)),
			Rpf7Entry.FromBytes("setup2.xml", Setup2Xml(pack)),
			Rpf7Entry.FromBytes("miami_dlc_host.json", Encoding.UTF8.GetBytes("{\"product\":\"Miami Graphics\",\"pack\":\"" + pack.Name + "\",\"schema\":1}"))
		};
		string text = Path.Combine(dir, "x64");
		Directory.CreateDirectory(text);
		foreach (OwnDlcPart part in parts)
		{
			if (part.SealedPath != null)
			{
				list.Add(part.Entry("x64/" + part.File));
				continue;
			}
			string text2 = Path.Combine(text, part.File);
			File.WriteAllBytes(text2, part.Sealed);
			list.Add(Rpf7Entry.FromFile("x64/" + part.File, text2));
		}
		string text3 = Path.Combine(dir, "dlc.rpf");
		Rpf7Writer.Write(text3, list);
		if (!VegetationDlcWriter.SealArchive(text3, "dlc.rpf"))
		{
			throw new InvalidOperationException("ArchiveFix did not seal " + pack.Name + "/dlc.rpf.");
		}
		Verify(text3, parts);
		return text3;
	}

	private static void Verify(string root, IReadOnlyList<OwnDlcPart> parts)
	{
		RpfFile rpf = new RpfFile(root, "dlc.rpf");
		string error = null;
		rpf.ScanStructure((string _) =>
		{
		}, (string e) =>
		{
			if (error == null)
			{
				error = e;
			}
		});
		if (error != null)
		{
			throw new InvalidDataException("DLC check: " + error);
		}
		HashSet<string> hashSet = (from e in (rpf.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>()
			where e.File == rpf
			select e.Name.ToLowerInvariant()).ToHashSet();
		string[] array = new string[2] { "content.xml", "setup2.xml" };
		foreach (string text in array)
		{
			if (!hashSet.Contains(text))
			{
				throw new InvalidDataException("DLC check: no " + text + ".");
			}
		}
		HashSet<string> hashSet2 = (rpf.Children ?? new List<RpfFile>()).Select((RpfFile c) => c.Name.ToLowerInvariant()).ToHashSet();
		foreach (OwnDlcPart part in parts)
		{
			if (!hashSet2.Contains(part.File.ToLowerInvariant()))
			{
				throw new InvalidDataException("DLC check: " + part.File + " is not readable as an archive.");
			}
		}
	}

	private static void Validate(IReadOnlyList<OwnDlcPart> parts)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (OwnDlcPart part in parts)
		{
			if (string.IsNullOrWhiteSpace(part.File) || part.File.IndexOfAny(new char[2] { '/', '\\' }) >= 0 || !part.File.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				throw new ArgumentException("bad DLC archive name: " + part.File);
			}
			if (!hashSet.Add(part.File))
			{
				throw new ArgumentException(part.File + " is twice in the DLC");
			}
			bool num;
			if (part.SealedPath == null)
			{
				byte[] array = part.Sealed;
				num = array == null || array.Length < 16;
			}
			else
			{
				if (!File.Exists(part.SealedPath))
				{
					goto IL_00d7;
				}
				num = part.Length < 16;
			}
			if (!num)
			{
				continue;
			}
			goto IL_00d7;
			IL_00d7:
			throw new ArgumentException(part.File + ": empty archive");
		}
	}

	public static byte[] ContentXml(OwnDlcPack pack, IReadOnlyList<OwnDlcPart> parts)
	{
		List<string> list = parts.Select((OwnDlcPart p) => pack.DataFile(p.File)).ToList();
		List<string> list2 = parts.SelectMany((OwnDlcPart p) => from y in p.Ytyps.Where((string y) => !string.IsNullOrWhiteSpace(y)).Distinct(StringComparer.OrdinalIgnoreCase)
			select pack.DataFile(p.File) + "/" + y).ToList();
		return VegetationDlcWriter.SerializeXml(new XDocument(new XDeclaration("1.0", "utf-8", null), new XElement("CDataFileMgr__ContentsOfDataFileXml", new XElement("disabledFiles"), new XElement("includedXmlFiles"), new XElement("includedDataFiles"), new XElement("dataFiles", list.Select((string f) => new XElement("Item", new XElement("filename", f), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true")))), list2.Select((string f) => new XElement("Item", new XElement("filename", f), new XElement("fileType", "DLC_ITYP_REQUEST"), new XElement("overlay", new XAttribute("value", "false")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "false")), new XElement("contents", "CONTENTS_PROPS")))), new XElement("contentChangeSets", new XElement("Item", new XElement("changeSetName", pack.ChangeSet), new XElement("mapChangeSetData"), new XElement("filesToInvalidate"), new XElement("filesToDisable"), new XElement("filesToEnable", from f in list.Concat(list2)
			select new XElement("Item", f)))), new XElement("patchFiles"))));
	}

	public static byte[] Setup2Xml(OwnDlcPack pack)
	{
		return VegetationDlcWriter.SerializeXml(new XDocument(new XDeclaration("1.0", "utf-8", null), new XElement("SSetupData", new XElement("deviceName", pack.Device), new XElement("datFile", "content.xml"), new XElement("timeStamp", "20/10/2026 00:00:00"), new XElement("nameHash", pack.NameHash), new XElement("contentChangeSets"), new XElement("contentChangeSetGroups", new XElement("Item", new XElement("NameHash", "GROUP_STARTUP"), new XElement("ContentChangeSets", new XElement("Item", pack.ChangeSet)))), new XElement("startupScript"), new XElement("scriptCallstackSize", new XAttribute("value", "0")), new XElement("type", "EXTRACONTENT_COMPAT_PACK"), new XElement("order", new XAttribute("value", pack.Order.ToString())), new XElement("minorOrder", new XAttribute("value", "0")), new XElement("isLevelPack", new XAttribute("value", "false")), new XElement("dependencyPackHash"), new XElement("requiredVersion"), new XElement("subPackCount", new XAttribute("value", "0")))));
	}

	internal static void TryDeleteEmptyDir(string dir)
	{
		try
		{
			if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
			{
				Directory.Delete(dir);
			}
		}
		catch
		{
		}
	}
}
