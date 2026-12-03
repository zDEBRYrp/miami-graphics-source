using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class BackpackDlcService
{
	public sealed record NestedPack(string RelativePath, string Device, string StreamingChangeSet)
	{
		public static readonly NestedPack PatchDay11 = new NestedPack("update\\x64\\dlcpacks\\patchday11ng\\dlc.rpf", "dlc_patchDay11NG", "CCS_PATCHDAY11_NG_STREAMING");

		public static readonly NestedPack Patch2024 = new NestedPack("update\\x64\\dlcpacks\\patch2024_01\\dlc.rpf", "dlc_patch2024_01", "CCS_PATCH2024_01_NG_STREAMING");

		public string Path(string gtaRoot)
		{
			return global::System.IO.Path.Combine(gtaRoot, RelativePath);
		}
	}

	public sealed class PackBrokenException : InvalidOperationException
	{
		public string PackPath { get; }

		public string Reason { get; }

		public PackBrokenException(string packPath, string reason, Exception? inner = null)
			: base(Loc.T("errors.backpack.packBroken", ("pack", PackName(packPath))), inner)
		{
			PackPath = packPath;
			Reason = reason;
		}
	}

	public const string RelativePath = "update\\x64\\dlcpacks\\patchday11ng\\dlc.rpf";

	public const string VanillaSha256 = "54aab351832d6fa3ffab96601b6b966802ea08d8fb44b4e1c1e7061db304547f";

	public const long VanillaSize = 9955328L;

	public const string RemovedSha256 = "ffa3ec4a2032f658c258f9be0a2b0a0828395c460fe91c63faf424280ea2eff1";

	public const long RemovedSize = 5092352L;

	public const string R2Vanilla = "rukzak/patchday11ng_vanilla.rpf";

	public const string R2Removed = "rukzak/patchday11ng_removed_v2.rpf";

	private const long StubMaxBytes = 4096L;

	private const int StubMinCount = 50;

	private const int MaxArchiveDepth = 3;

	public const string MergedRpfName = "miami_no_backpack.rpf";

	private static readonly string[] MergedDirParts = new string[3] { "x64", "levels", "gta5" };

	public const string MergedRef = "dlc_patchDay11NG:/%PLATFORM%/levels/gta5/miami_no_backpack.rpf";

	public const string StubsRpfPathInRemovedPack = "x64/levels/gta5/no_backpack_by_who.rpf";

	public const string MetaChangeSet = "CCS_PATCHDAY11_NG_MIAMI_META";

	public const string MetaGroup = "GROUP_STARTUP";

	public static string ResolvePath(string gtaRoot)
	{
		return Path.Combine(gtaRoot, "update\\x64\\dlcpacks\\patchday11ng\\dlc.rpf");
	}

	public static bool IsVanillaFile(string path, Func<string, string>? sha = null)
	{
		try
		{
			if (!File.Exists(path) || new FileInfo(path).Length != 9955328)
			{
				return false;
			}
			return (sha ?? new Func<string, string>(Sha256File))(path).Equals("54aab351832d6fa3ffab96601b6b966802ea08d8fb44b4e1c1e7061db304547f", StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	public static BackpackStatus Inspect(string gtaRoot, string? backupPath, Func<string, string>? sha = null, string? livePath = null)
	{
		if (sha == null)
		{
			sha = Sha256File;
		}
		string text = livePath ?? ResolvePath(gtaRoot);
		bool backupAvailable = !string.IsNullOrWhiteSpace(backupPath) && File.Exists(backupPath);
		if (!File.Exists(text))
		{
			return new BackpackStatus(BackpackFileState.Missing, text, 0L, "", backupAvailable);
		}
		long length = new FileInfo(text).Length;
		if (length != 9955328 && length != 5092352)
		{
			return new BackpackStatus(ClassifyForeign(text), text, length, "", backupAvailable);
		}
		string text2 = sha(text);
		if (text2.Equals("54aab351832d6fa3ffab96601b6b966802ea08d8fb44b4e1c1e7061db304547f", StringComparison.OrdinalIgnoreCase))
		{
			return new BackpackStatus(BackpackFileState.Vanilla, text, length, text2, backupAvailable);
		}
		if (text2.Equals("ffa3ec4a2032f658c258f9be0a2b0a0828395c460fe91c63faf424280ea2eff1", StringComparison.OrdinalIgnoreCase))
		{
			return new BackpackStatus(BackpackFileState.Removed, text, length, text2, backupAvailable);
		}
		return new BackpackStatus(ClassifyForeign(text), text, length, text2, backupAvailable);
	}

	private static bool IsBackpackModelName(string name)
	{
		return OverlayModDetector.IsBackpackModelName(name);
	}

	private static BackpackFileState ClassifyForeign(string dlcRpfPath)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(dlcRpfPath);
			IArchiveDirectory? archiveDirectory = FindMergedDir(rageArchiveWrapper.Root, createMissing: false);
			if (archiveDirectory != null && archiveDirectory.GetFiles().Any((IArchiveFile f) => f.Name.Equals("miami_no_backpack.rpf", StringComparison.OrdinalIgnoreCase)))
			{
				return BackpackFileState.RemovedMerged;
			}
			int stubs = 0;
			CountStubs(rageArchiveWrapper.Root, 0, ref stubs);
			return (stubs >= 50) ? BackpackFileState.RemovedForeign : BackpackFileState.Foreign;
		}
		catch
		{
			return BackpackFileState.Foreign;
		}
	}

	private static void CountStubs(IArchiveDirectory dir, int archiveDepth, ref int stubs)
	{
		if (stubs >= 50)
		{
			return;
		}
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (stubs >= 50)
			{
				return;
			}
			if (IsBackpackModelName(archiveFile.Name) && IsStub(archiveFile))
			{
				stubs++;
			}
			else
			{
				if (archiveDepth >= 3 || !archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(archiveFile is IArchiveBinaryFile archiveBinaryFile))
				{
					continue;
				}
				try
				{
					using MemoryStream memoryStream = new MemoryStream();
					archiveBinaryFile.Export(memoryStream);
					memoryStream.Position = 0L;
					using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(memoryStream, archiveFile.Name, leaveOpen: true);
					CountStubs(rageArchiveWrapper.Root, archiveDepth + 1, ref stubs);
				}
				catch
				{
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory dir2 in directories)
		{
			if (stubs >= 50)
			{
				break;
			}
			CountStubs(dir2, archiveDepth, ref stubs);
		}
	}

	private static bool IsStub(IArchiveFile f)
	{
		if (!(f is IArchiveBinaryFile archiveBinaryFile))
		{
			if (f is RageArchiveResourceFileWrapper7 rageArchiveResourceFileWrapper)
			{
				return rageArchiveResourceFileWrapper.Size <= 4096;
			}
			return false;
		}
		return archiveBinaryFile.UncompressedSize <= 4096;
	}

	public static void Swap(string gtaRoot, string sourcePath, string? backupPath, BackpackFileState current)
	{
		string text = ResolvePath(gtaRoot);
		Directory.CreateDirectory(Path.GetDirectoryName(text) ?? throw new InvalidOperationException(Loc.T("error.patchday11ngNotResolved")));
		if (!string.IsNullOrWhiteSpace(backupPath) && current != BackpackFileState.Removed && current != BackpackFileState.Missing && !File.Exists(backupPath) && File.Exists(text))
		{
			Directory.CreateDirectory(Path.GetDirectoryName(backupPath));
			File.Copy(text, backupPath, overwrite: false);
		}
		string text2 = text + ".mgnew";
		try
		{
			File.Copy(sourcePath, text2, overwrite: true);
			FlushToDisk(text2);
			if (File.Exists(text))
			{
				File.Delete(text);
			}
			File.Move(text2, text);
		}
		finally
		{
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
		}
	}

	public static byte[] ExtractStubsRpf(string removedPackPath)
	{
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(removedPackPath);
		IArchiveDirectory? archiveDirectory = NavigateDir(rageArchiveWrapper.Root, MergedDirParts, createMissing: false) ?? throw new InvalidOperationException(Loc.T("errors.backpack.packNoLevelsDir"));
		string name = Path.GetFileName("x64/levels/gta5/no_backpack_by_who.rpf");
		IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException(Loc.T("errors.backpack.packNoStubs", ("path", "x64/levels/gta5/no_backpack_by_who.rpf")));
		using MemoryStream memoryStream = new MemoryStream();
		archiveFile.Export(memoryStream);
		byte[] array = memoryStream.ToArray();
		if (array.Length < 1024 || array[0] != 55 || array[1] != 70 || array[2] != 80 || array[3] != 82)
		{
			throw new InvalidOperationException(Loc.T("errors.backpack.stubsNotRpf"));
		}
		return array;
	}

	public static void MergeStubsIntoForeign(string gtaRoot, byte[] stubsRpf, string? backupPath)
	{
		MergeNestedRpf(gtaRoot, "miami_no_backpack.rpf", stubsRpf, backupPath);
	}

	public static void UnmergeStubsFromForeign(string gtaRoot)
	{
		UnmergeNestedRpf(gtaRoot, "miami_no_backpack.rpf");
	}

	public static void MergeNestedRpf(string gtaRoot, string rpfName, byte[] rpfBytes, string? backupPath)
	{
		MergeNestedRpf(gtaRoot, NestedPack.PatchDay11, rpfName, rpfBytes, backupPath);
	}

	public static void MergeNestedRpf(string gtaRoot, NestedPack pack, string rpfName, byte[] rpfBytes, string? backupPath)
	{
		if (rpfBytes == null || rpfBytes.Length == 0)
		{
			throw new ArgumentException("rpf empty", "rpfBytes");
		}
		string target = pack.Path(gtaRoot);
		if (!File.Exists(target))
		{
			throw new FileNotFoundException(Loc.T("errors.backpack.dlcMissing"), target);
		}
		SnapshotBackup(target, backupPath);
		MutateCopyAndSwap(target, (RageArchiveWrapper7 arc) =>
		{
			IArchiveFile entry = arc.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException(Loc.T("errors.backpack.noContentXml"));
			XDocument doc = ParsePackXml(entry, target);
			string text = PackDeviceName(arc, target);
			NestedPack pack2 = pack;
			if (text != null && !text.Equals(pack.Device, StringComparison.OrdinalIgnoreCase))
			{
				Console.WriteLine($"[Пак] {PackName(target)}: устройство {text} вместо {pack.Device} - ссылки на {rpfName} пишу на него");
				pack2 = pack with
				{
					Device = text
				};
			}
			if (AddNestedEntries(doc, rpfName, pack2))
			{
				WriteXml(entry, RukzakService.SerializeXml(doc));
			}
			IArchiveDirectory archiveDirectory = NavigateDir(arc.Root, MergedDirParts, createMissing: true);
			if (archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(rpfName, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile)
			{
				archiveBinaryFile.Import(new MemoryStream(rpfBytes));
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.UncompressedSize = (uint)rpfBytes.Length;
			}
			else
			{
				IArchiveBinaryFile archiveBinaryFile2 = archiveDirectory.CreateBinaryFile();
				archiveBinaryFile2.Name = rpfName;
				archiveBinaryFile2.Import(new MemoryStream(rpfBytes));
				archiveBinaryFile2.IsCompressed = false;
				archiveBinaryFile2.IsEncrypted = false;
				archiveBinaryFile2.UncompressedSize = (uint)rpfBytes.Length;
			}
		});
	}

	public static void UnmergeNestedRpf(string gtaRoot, string rpfName)
	{
		UnmergeNestedRpf(gtaRoot, NestedPack.PatchDay11, rpfName);
	}

	public static void UnmergeNestedRpf(string gtaRoot, NestedPack pack, string rpfName)
	{
		string target = pack.Path(gtaRoot);
		if (!File.Exists(target))
		{
			throw new FileNotFoundException(Loc.T("errors.backpack.dlcMissing"), target);
		}
		MutateCopyAndSwap(target, (RageArchiveWrapper7 arc) =>
		{
			IArchiveFile archiveFile = arc.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile != null)
			{
				XDocument doc = ParsePackXml(archiveFile, target);
				if (RemoveNestedEntries(doc, rpfName))
				{
					WriteXml(archiveFile, RukzakService.SerializeXml(doc));
				}
			}
			IArchiveDirectory archiveDirectory = NavigateDir(arc.Root, MergedDirParts, createMissing: false);
			IArchiveFile archiveFile2 = archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(rpfName, StringComparison.OrdinalIgnoreCase));
			if (archiveFile2 != null)
			{
				archiveDirectory.DeleteFile(archiveFile2);
			}
		});
	}

	public static void MergeDataFile(string gtaRoot, string innerPath, byte[] bytes, string fileType, string? backupPath)
	{
		string target = ResolvePath(gtaRoot);
		if (!File.Exists(target))
		{
			throw new FileNotFoundException(Loc.T("errors.backpack.dlcMissing"), target);
		}
		SnapshotBackup(target, backupPath);
		string[] parts = innerPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
		string reference = "dlc_patchDay11NG:/" + string.Join('/', parts);
		MutateCopyAndSwap(target, (RageArchiveWrapper7 arc) =>
		{
			IArchiveFile entry = arc.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException(Loc.T("errors.backpack.noContentXml"));
			XDocument xDocument = ParsePackXml(entry, target);
			XElement xElement = xDocument.Root ?? throw new InvalidOperationException(Loc.T("errors.backpack.contentNoRoot"));
			bool flag = false;
			XElement xElement2 = xElement.Element("dataFiles");
			if (xElement2 == null)
			{
				xElement2 = new XElement("dataFiles");
				xElement.AddFirst(xElement2);
				flag = true;
			}
			if (!xElement2.Elements("Item").Any((XElement it) => string.Equals((it.Element("filename")?.Value ?? "").Trim(), reference, StringComparison.OrdinalIgnoreCase)))
			{
				xElement2.Add(new XElement("Item", new XElement("filename", reference), new XElement("fileType", fileType), new XElement("overlay", new XAttribute("value", "false")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true"))));
				flag = true;
			}
			foreach (XElement item in xElement.Descendants("filesToEnable").ToList())
			{
				foreach (XElement item2 in item.Elements("Item").ToList())
				{
					if (string.Equals(item2.Value.Trim(), reference, StringComparison.OrdinalIgnoreCase) && !string.Equals(item.Parent?.Element("changeSetName")?.Value.Trim(), "CCS_PATCHDAY11_NG_MIAMI_META", StringComparison.OrdinalIgnoreCase))
					{
						item2.Remove();
						flag = true;
					}
				}
			}
			XElement xElement3 = xElement.Element("contentChangeSets");
			if (xElement3 == null)
			{
				xElement3 = new XElement("contentChangeSets");
				xElement.Add(xElement3);
				flag = true;
			}
			XElement xElement4 = xElement3.Elements("Item").FirstOrDefault((XElement i) => string.Equals(i.Element("changeSetName")?.Value.Trim(), "CCS_PATCHDAY11_NG_MIAMI_META", StringComparison.OrdinalIgnoreCase));
			if (xElement4 == null)
			{
				xElement4 = new XElement("Item", new XElement("changeSetName", "CCS_PATCHDAY11_NG_MIAMI_META"), new XElement("filesToEnable"));
				xElement3.Add(xElement4);
				flag = true;
			}
			XElement xElement5 = xElement4.Element("filesToEnable");
			if (xElement5 == null)
			{
				xElement5 = new XElement("filesToEnable");
				xElement4.Add(xElement5);
			}
			if (!xElement5.Elements("Item").Any((XElement i) => string.Equals(i.Value.Trim(), reference, StringComparison.OrdinalIgnoreCase)))
			{
				xElement5.Add(new XElement("Item", reference));
				flag = true;
			}
			if (flag)
			{
				WriteXml(entry, RukzakService.SerializeXml(xDocument));
			}
			SetupGroup(arc, add: true, target);
			IArchiveDirectory archiveDirectory = NavigateDir(arc.Root, parts[..^1], createMissing: true);
			IArchiveBinaryFile archiveBinaryFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)) as IArchiveBinaryFile;
			if (archiveBinaryFile == null)
			{
				archiveBinaryFile = archiveDirectory.CreateBinaryFile();
				archiveBinaryFile.Name = parts[^1];
			}
			archiveBinaryFile.Import(new MemoryStream(bytes));
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.UncompressedSize = (uint)bytes.Length;
		});
	}

	public static void UnmergeDataFile(string gtaRoot, string innerPath)
	{
		string target = ResolvePath(gtaRoot);
		if (!File.Exists(target))
		{
			throw new FileNotFoundException(Loc.T("errors.backpack.dlcMissing"), target);
		}
		string[] parts = innerPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
		string reference = "dlc_patchDay11NG:/" + string.Join('/', parts);
		MutateCopyAndSwap(target, (RageArchiveWrapper7 arc) =>
		{
			IArchiveFile archiveFile = arc.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile != null)
			{
				XDocument xDocument = ParsePackXml(archiveFile, target);
				bool flag = false;
				foreach (XElement item in xDocument.Root?.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
				{
					if (string.Equals((item.Element("filename")?.Value ?? "").Trim(), reference, StringComparison.OrdinalIgnoreCase))
					{
						item.Remove();
						flag = true;
					}
				}
				foreach (XElement item2 in xDocument.Root?.Descendants("filesToEnable").ToList() ?? new List<XElement>())
				{
					foreach (XElement item3 in item2.Elements("Item").ToList())
					{
						if (string.Equals(item3.Value.Trim(), reference, StringComparison.OrdinalIgnoreCase))
						{
							item3.Remove();
							flag = true;
						}
					}
				}
				XElement xElement = xDocument.Root?.Element("contentChangeSets")?.Elements("Item").FirstOrDefault((XElement i) => string.Equals(i.Element("changeSetName")?.Value.Trim(), "CCS_PATCHDAY11_NG_MIAMI_META", StringComparison.OrdinalIgnoreCase));
				if (xElement != null)
				{
					XElement? xElement2 = xElement.Element("filesToEnable");
					if (xElement2 == null || !xElement2.Elements("Item").Any())
					{
						xElement.Remove();
						flag = true;
						SetupGroup(arc, add: false, target);
					}
				}
				if (flag)
				{
					WriteXml(archiveFile, RukzakService.SerializeXml(xDocument));
				}
			}
			IArchiveDirectory archiveDirectory = NavigateDir(arc.Root, parts[..^1], createMissing: false);
			IArchiveFile archiveFile2 = archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
			if (archiveFile2 != null)
			{
				archiveDirectory.DeleteFile(archiveFile2);
			}
		});
	}

	private static void SetupGroup(RageArchiveWrapper7 arc, bool add, string packPath)
	{
		IArchiveFile entry = arc.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("setup2.xml", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException(Loc.T("error.backpackDlc.noSetup2"));
		XDocument xDocument = ParsePackXml(entry, packPath);
		XElement xElement = xDocument.Root?.Element("contentChangeSetGroups") ?? throw new InvalidOperationException(Loc.T("error.backpackDlc.setup2NoGroups"));
		bool flag = false;
		XElement xElement2 = xElement.Elements("Item").FirstOrDefault((XElement g) => string.Equals(g.Element("NameHash")?.Value.Trim(), "GROUP_STARTUP", StringComparison.OrdinalIgnoreCase));
		if (add && xElement2 == null)
		{
			xElement2 = new XElement("Item", new XElement("NameHash", "GROUP_STARTUP"), new XElement("ContentChangeSets"));
			xElement.Add(xElement2);
			flag = true;
		}
		foreach (XElement item in xElement.Elements("Item").ToList())
		{
			bool flag2 = add && item == xElement2;
			XElement xElement3 = item.Element("ContentChangeSets");
			if (xElement3 == null)
			{
				if (!flag2)
				{
					continue;
				}
				xElement3 = new XElement("ContentChangeSets");
				item.Add(xElement3);
			}
			List<XElement> list = (from i in xElement3.Elements("Item")
				where string.Equals(i.Value.Trim(), "CCS_PATCHDAY11_NG_MIAMI_META", StringComparison.OrdinalIgnoreCase)
				select i).ToList();
			if (flag2)
			{
				if (list.Count == 0)
				{
					xElement3.Add(new XElement("Item", "CCS_PATCHDAY11_NG_MIAMI_META"));
					flag = true;
				}
			}
			else if (list.Count > 0)
			{
				list.ForEach((XElement m) =>
				{
					m.Remove();
				});
				flag = true;
			}
		}
		if (flag)
		{
			WriteXml(entry, RukzakService.SerializeXml(xDocument));
		}
	}

	public static bool HasNestedRpf(string dlcRpfPath, string rpfName)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(dlcRpfPath);
			return FindMergedDir(rageArchiveWrapper.Root, createMissing: false)?.GetFiles().Any((IArchiveFile f) => f.Name.Equals(rpfName, StringComparison.OrdinalIgnoreCase)) ?? false;
		}
		catch
		{
			return false;
		}
	}

	public static List<string> NestedRpfsOf(string dlcRpfPath, IEnumerable<string> rpfNames)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(dlcRpfPath);
			HashSet<string> hashSet = FindMergedDir(rageArchiveWrapper.Root, createMissing: false)?.GetFiles().Select((IArchiveFile f) => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
			return (hashSet == null) ? new List<string>() : rpfNames.Where(hashSet.Contains).ToList();
		}
		catch
		{
			return new List<string>();
		}
	}

	private static void MutateCopyAndSwap(string target, Action<RageArchiveWrapper7> mutate)
	{
		string text = Path.Combine(Path.GetDirectoryName(target), ".mgmerge");
		string text2 = Path.Combine(text, Path.GetFileName(target));
		try
		{
			if (Directory.Exists(text))
			{
				Directory.Delete(text, recursive: true);
			}
			Directory.CreateDirectory(text);
			File.Copy(target, text2, overwrite: true);
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text2))
			{
				mutate(rageArchiveWrapper);
				rageArchiveWrapper.Flush();
			}
			if (!PatchCustomizationSupport.FixLiveArchiveChecksums(text2, Array.Empty<string>()))
			{
				throw new InvalidOperationException(Loc.T("errors.backpack.archiveFixFailed"));
			}
			using (RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.OpenRead(text2))
			{
				if (rageArchiveWrapper2.Root.GetFiles().All((IArchiveFile f) => !f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)))
				{
					throw new InvalidOperationException(Loc.T("errors.backpack.contentLost"));
				}
			}
			string text3 = CheckPackHealth(text2);
			if (text3 != null)
			{
				string reason = "после правки " + text3;
				throw new PackBrokenException(target, reason);
			}
			FlushToDisk(text2);
			string text4 = target + ".mgold";
			try
			{
				if (File.Exists(text4))
				{
					File.Delete(text4);
				}
			}
			catch
			{
			}
			File.Move(target, text4);
			try
			{
				File.Move(text2, target);
			}
			catch
			{
				try
				{
					File.Move(text4, target);
				}
				catch
				{
				}
				throw;
			}
			try
			{
				File.Delete(text4);
			}
			catch
			{
			}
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

	internal static string PackName(string dlcRpfPath)
	{
		string path = Path.GetDirectoryName(dlcRpfPath) ?? "";
		string fileName = Path.GetFileName(path);
		if (fileName.Equals(".mgmerge", StringComparison.OrdinalIgnoreCase))
		{
			fileName = Path.GetFileName(Path.GetDirectoryName(path) ?? "");
		}
		if (!string.IsNullOrEmpty(fileName))
		{
			return fileName;
		}
		return Path.GetFileName(dlcRpfPath);
	}

	private static XDocument ParsePackXml(IArchiveFile entry, string packPath)
	{
		string text = PackName(packPath) + ": " + entry.Name;
		byte[] array;
		try
		{
			array = RukzakService.ReadEntryDecoded(entry);
		}
		catch (Exception ex) when (!(ex is OutOfMemoryException) && !(ex is IOException))
		{
			string reason = $"{text} не читается ({ex.GetType().Name}: {ex.Message})";
			throw new PackBrokenException(packPath, reason, ex);
		}
		if (array.Length == 0 || array.All((byte b) => b == 0))
		{
			string reason2 = $"{text} из нулей ({array.Length} б) - данные не дописаны на диск";
			throw new PackBrokenException(packPath, reason2);
		}
		try
		{
			return XDocument.Parse(RukzakService.DecodeText(array));
		}
		catch (XmlException ex2)
		{
			string reason3 = text + " не XML (" + ex2.Message + ")";
			throw new PackBrokenException(packPath, reason3, ex2);
		}
	}

	public static string? CheckPackHealth(string dlcRpfPath)
	{
		try
		{
			if (!File.Exists(dlcRpfPath))
			{
				return "файла нет";
			}
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(dlcRpfPath);
			IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return "нет content.xml";
			}
			ParsePackXml(archiveFile, dlcRpfPath);
			IArchiveFile archiveFile2 = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("setup2.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile2 != null)
			{
				ParsePackXml(archiveFile2, dlcRpfPath);
			}
			IEnumerable<IArchiveFile> enumerable = FindMergedDir(rageArchiveWrapper.Root, createMissing: false)?.GetFiles();
			foreach (IArchiveFile item in enumerable ?? Enumerable.Empty<IArchiveFile>())
			{
				if (!item.Name.StartsWith("miami_", StringComparison.OrdinalIgnoreCase) || !item.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(item is RageArchiveBinaryFileWrapper7 { IsCompressed: false, IsEncrypted: false } rageArchiveBinaryFileWrapper))
				{
					continue;
				}
				byte[] array = new byte[4];
				int num = 0;
				using (Stream stream = rageArchiveBinaryFileWrapper.GetStream())
				{
					int num2;
					for (; num < array.Length; num += num2)
					{
						num2 = stream.Read(array, num, array.Length - num);
						if (num2 <= 0)
						{
							break;
						}
					}
				}
				if (num < 4 || array[0] != 55 || array[1] != 70 || array[2] != 80 || array[3] != 82)
				{
					return item.Name + " не rpf (на месте записи " + (array.All((byte x) => x == 0) ? "нули" : "мусор") + ")";
				}
			}
			return null;
		}
		catch (PackBrokenException ex)
		{
			return ex.Reason;
		}
		catch (Exception ex2)
		{
			return $"архив не открывается ({ex2.GetType().Name}: {ex2.Message})";
		}
	}

	internal static void FlushToDisk(string path)
	{
		using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
		fileStream.Flush(flushToDisk: true);
	}

	public static List<(string Path, long OldLength)> AdoptLiveAsBackups(string livePack, IEnumerable<string?> backupPaths, IReadOnlyCollection<string> ours, out string? refused)
	{
		List<(string, long)> list = new List<(string, long)>();
		string text = CheckPackHealth(livePack);
		refused = ((text != null) ? ("файл игры не годится (" + text + ")") : null);
		if (refused == null)
		{
			List<string> list2 = NestedRpfsOf(livePack, ours);
			if (list2 != null && list2.Count > 0)
			{
				refused = "в файле игры наше (" + string.Join(", ", list2) + ") - это не оригинал";
			}
		}
		if (refused != null)
		{
			return list;
		}
		long length = new FileInfo(livePack).Length;
		byte[] array = null;
		foreach (string backupPath in backupPaths)
		{
			if (string.IsNullOrWhiteSpace(backupPath) || !File.Exists(backupPath))
			{
				continue;
			}
			long length2 = new FileInfo(backupPath).Length;
			if (length2 == length)
			{
				if (array == null)
				{
					array = FileSha256(livePack);
				}
				if (FileSha256(backupPath).AsSpan().SequenceEqual(array))
				{
					continue;
				}
			}
			string text2 = backupPath + ".mgnew";
			try
			{
				File.Copy(livePack, text2, overwrite: true);
				FlushToDisk(text2);
				File.Move(text2, backupPath, overwrite: true);
			}
			finally
			{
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
			}
			list.Add((backupPath, length2));
		}
		return list;
	}

	private static byte[] FileSha256(string path)
	{
		using FileStream source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576);
		return SHA256.HashData(source);
	}

	private static void SnapshotBackup(string target, string? backupPath)
	{
		if (string.IsNullOrWhiteSpace(backupPath))
		{
			return;
		}
		if (File.Exists(backupPath))
		{
			string text = CheckPackHealth(backupPath);
			if (text == null)
			{
				return;
			}
			try
			{
				File.Delete(backupPath);
			}
			catch
			{
				return;
			}
			Console.WriteLine($"[Пак] битый бэкап {backupPath} убран ({text})");
		}
		if (CheckPackHealth(target) != null)
		{
			return;
		}
		Directory.CreateDirectory(Path.GetDirectoryName(backupPath));
		string text2 = backupPath + ".mgnew";
		try
		{
			File.Copy(target, text2, overwrite: true);
			FlushToDisk(text2);
			File.Move(text2, backupPath, overwrite: false);
		}
		finally
		{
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
		}
	}

	public static string? RestoreBrokenPack(string gtaRoot, NestedPack pack, IEnumerable<string?> candidates, IReadOnlyCollection<string> ours, Action<string>? log = null)
	{
		string text = pack.Path(gtaRoot);
		foreach (string c in candidates)
		{
			if (string.IsNullOrWhiteSpace(c) || !File.Exists(c))
			{
				continue;
			}
			string text2 = CheckPackHealth(c);
			if (text2 != null)
			{
				log?.Invoke("копия " + c + " не годится: " + text2);
				continue;
			}
			string text3 = ours.FirstOrDefault((string n) => HasNestedRpf(c, n));
			if (text3 != null)
			{
				log?.Invoke("копия " + c + " не годится: в ней наш " + text3);
				continue;
			}
			string text4 = text + ".mgnew";
			string text5 = text + ".mgold";
			try
			{
				File.Copy(c, text4, overwrite: true);
				FlushToDisk(text4);
				try
				{
					if (File.Exists(text5))
					{
						File.Delete(text5);
					}
				}
				catch
				{
				}
				if (File.Exists(text))
				{
					File.Move(text, text5);
				}
				try
				{
					File.Move(text4, text);
				}
				catch
				{
					try
					{
						if (!File.Exists(text) && File.Exists(text5))
						{
							File.Move(text5, text);
						}
					}
					catch
					{
					}
					throw;
				}
				try
				{
					File.Delete(text5);
				}
				catch
				{
				}
			}
			finally
			{
				try
				{
					if (File.Exists(text4))
					{
						File.Delete(text4);
					}
				}
				catch
				{
				}
			}
			return c;
		}
		return null;
	}

	private static void WriteXml(IArchiveFile entry, byte[] xml)
	{
		IArchiveBinaryFile obj = (entry as IArchiveBinaryFile) ?? throw new InvalidOperationException(Loc.T("errors.backpack.contentNotBinary"));
		obj.Import(new MemoryStream(xml));
		obj.IsCompressed = false;
		obj.IsEncrypted = false;
		obj.UncompressedSize = (uint)xml.Length;
	}

	private static string? PackDeviceName(RageArchiveWrapper7 arc, string packPath)
	{
		IArchiveFile archiveFile = arc.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("setup2.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile == null)
		{
			return null;
		}
		try
		{
			string text = ParsePackXml(archiveFile, packPath).Root?.Element("deviceName")?.Value.Trim();
			return string.IsNullOrEmpty(text) ? null : text;
		}
		catch (PackBrokenException)
		{
			return null;
		}
	}

	internal static bool AddNestedEntries(XDocument doc, string rpfName, NestedPack pack)
	{
		string suffix = "/levels/gta5/" + rpfName;
		string mergedRef = pack.Device + ":/%PLATFORM%/levels/gta5/" + rpfName;
		XElement xElement = doc.Root ?? throw new InvalidOperationException(Loc.T("errors.backpack.contentNoRoot"));
		bool result = false;
		foreach (XElement item in from e in xElement.Descendants("filename")
			where e.Value.Trim().EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && !SameRef(e.Value, mergedRef)
			select e)
		{
			item.Value = mergedRef;
			result = true;
		}
		foreach (XElement item2 in from e in xElement.Descendants("filesToEnable").Elements("Item")
			where e.Value.Trim().EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && !SameRef(e.Value, mergedRef)
			select e)
		{
			item2.Value = mergedRef;
			result = true;
		}
		XElement xElement2 = xElement.Element("dataFiles");
		if (xElement2 == null)
		{
			xElement2 = new XElement("dataFiles");
			xElement.AddFirst(xElement2);
			result = true;
		}
		if (!xElement2.Elements("Item").Any((XElement it) => (it.Element("filename")?.Value ?? "").Trim().EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
		{
			xElement2.Add(new XElement("Item", new XElement("filename", mergedRef), new XElement("fileType", "RPF_FILE"), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true"))));
			result = true;
		}
		XElement fte = FindStreamingFilesToEnable(xElement, pack.StreamingChangeSet) ?? throw new InvalidOperationException(Loc.T("errors.backpack.noStreamingChangeSet"));
		if (!fte.Elements("Item").Any((XElement i) => i.Value.Trim().EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
		{
			fte.Add(new XElement("Item", mergedRef));
			result = true;
		}
		foreach (XElement item3 in (from x in xElement.Descendants("filesToEnable")
			where x != fte
			select x).ToList())
		{
			foreach (XElement item4 in item3.Elements("Item").ToList())
			{
				if (item4.Value.Trim().EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
				{
					item4.Remove();
					result = true;
				}
			}
		}
		return result;
		static bool SameRef(string a, string b)
		{
			return a.Trim().Equals(b, StringComparison.OrdinalIgnoreCase);
		}
	}

	private static bool RemoveNestedEntries(XDocument doc, string rpfName)
	{
		string value = "/levels/gta5/" + rpfName;
		XElement root = doc.Root;
		if (root == null)
		{
			return false;
		}
		bool result = false;
		foreach (XElement item in root.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
		{
			if ((item.Element("filename")?.Value ?? "").Trim().EndsWith(value, StringComparison.OrdinalIgnoreCase))
			{
				item.Remove();
				result = true;
			}
		}
		foreach (XElement item2 in root.Descendants("filesToEnable").ToList())
		{
			foreach (XElement item3 in item2.Elements("Item").ToList())
			{
				if (item3.Value.Trim().EndsWith(value, StringComparison.OrdinalIgnoreCase))
				{
					item3.Remove();
					result = true;
				}
			}
		}
		return result;
	}

	private static XElement? FindStreamingFilesToEnable(XElement root, string streamingChangeSet)
	{
		List<XElement> source = root.Element("contentChangeSets")?.Elements("Item").ToList() ?? new List<XElement>();
		XElement xElement = source.FirstOrDefault((XElement i) => string.Equals(i.Element("changeSetName")?.Value?.Trim(), streamingChangeSet, StringComparison.OrdinalIgnoreCase));
		if (xElement == null)
		{
			xElement = source.FirstOrDefault((XElement i) => i.Element("filesToEnable")?.Elements("Item").Any((XElement x) => x.Value.Contains("/models/cdimages/", StringComparison.OrdinalIgnoreCase)) ?? false);
		}
		if (xElement == null)
		{
			xElement = (from i in source
				where i.Element("executionConditions") == null
				orderby i.Element("filesToEnable")?.Elements("Item").Count() ?? 0 descending
				select i).FirstOrDefault();
		}
		if (xElement == null)
		{
			return null;
		}
		XElement xElement2 = xElement.Element("filesToEnable");
		if (xElement2 == null)
		{
			xElement2 = new XElement("filesToEnable");
			xElement.Add(xElement2);
		}
		return xElement2;
	}

	private static IArchiveDirectory? FindMergedDir(IArchiveDirectory root, bool createMissing)
	{
		return NavigateDir(root, MergedDirParts, createMissing);
	}

	private static IArchiveDirectory? NavigateDir(IArchiveDirectory root, string[] parts, bool createMissing)
	{
		IArchiveDirectory archiveDirectory = root;
		foreach (string p in parts)
		{
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(p, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 == null)
			{
				if (!createMissing)
				{
					return null;
				}
				archiveDirectory2 = archiveDirectory.CreateDirectory();
				archiveDirectory2.Name = p;
			}
			archiveDirectory = archiveDirectory2;
		}
		return archiveDirectory;
	}

	public static string Sha256File(string path)
	{
		using SHA256 sHA = SHA256.Create();
		using FileStream inputStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576);
		return Convert.ToHexString(sHA.ComputeHash(inputStream)).ToLowerInvariant();
	}
}
