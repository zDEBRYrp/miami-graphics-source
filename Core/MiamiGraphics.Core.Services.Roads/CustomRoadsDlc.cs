using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MiamiGraphics.Core.Services.Mapping;
using MiamiGraphics.Core.Services.Vegetation.Dlc;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services.Roads;

public static class CustomRoadsDlc
{
	public sealed record Layout(IReadOnlyList<IReadOnlyList<string>> Streams, IReadOnlyList<IReadOnlyList<int>> Packs);

	public const string BaseName = "miami_roads";

	public const int MaxPacks = 2;

	public const int BaseOrder = 120;

	public const string DlcListPath = "common/data/dlclist.xml";

	public const long StreamArchiveMaxBytes = 1610612736L;

	public const long StreamArchiveTargetBytes = 1153433600L;

	public const long PackMaxBytes = 3565158400L;

	public const string StreamDir = "x64/levels/gta5";

	public static string PackName(int pack)
	{
		if (pack != 0)
		{
			return "miami_roads" + (pack + 1);
		}
		return "miami_roads";
	}

	public static string DeviceName(int pack)
	{
		return "dlc_" + PackName(pack).ToUpperInvariant();
	}

	public static string NameHash(int pack)
	{
		return PackName(pack).ToUpperInvariant();
	}

	public static string ChangeSet(int pack)
	{
		return "CCS_" + PackName(pack).ToUpperInvariant() + "_STREAMING";
	}

	public static int Order(int pack)
	{
		return 120 + pack;
	}

	public static string DlcListItem(int pack)
	{
		return "dlcpacks:/" + PackName(pack) + "/";
	}

	public static string StreamArchiveName(int index)
	{
		return $"{"miami_roads"}_{index}.rpf";
	}

	public static string PackDir(string gtaRoot, int pack)
	{
		return Path.Combine(gtaRoot, "update", "x64", "dlcpacks", PackName(pack));
	}

	public static string PackRpf(string gtaRoot, int pack)
	{
		return Path.Combine(PackDir(gtaRoot, pack), "dlc.rpf");
	}

	public static string UpdateRpf(string gtaRoot)
	{
		return Path.Combine(gtaRoot, "update", "update.rpf");
	}

	public static uint Fnv1a(string name)
	{
		uint num = 2166136261u;
		string text = name.ToLowerInvariant();
		foreach (char c in text)
		{
			num ^= c;
			num *= 16777619;
		}
		return num;
	}

	public static Layout Plan(IReadOnlyList<(string Name, long Bytes)> dicts)
	{
		if (dicts.Count == 0)
		{
			throw new ArgumentException("нет словарей", "dicts");
		}
		(string, long) tuple = dicts.FirstOrDefault(((string Name, long Bytes) d) => d.Bytes >= 1610612736);
		if (tuple.Item1 != null)
		{
			throw new InvalidOperationException("словарь " + tuple.Item1 + " больше потолка архива");
		}
		long num = dicts.Sum(((string Name, long Bytes) d) => d.Bytes);
		int num2 = (int)Math.Max(1L, (num + 1153433600 - 1) / 1153433600);
		List<List<string>> list;
		long[] array;
		while (true)
		{
			list = (from _ in Enumerable.Range(0, num2)
				select new List<string>()).ToList();
			array = new long[num2];
			foreach (var item in dicts.OrderBy(((string Name, long Bytes) d) => d.Name, StringComparer.OrdinalIgnoreCase))
			{
				int num3 = (int)(Fnv1a(item.Name) % (uint)num2);
				list[num3].Add(item.Name);
				array[num3] += item.Bytes;
			}
			if (!array.Any((long s) => s >= 1610612736))
			{
				break;
			}
			num2++;
		}
		List<List<int>> list2 = new List<List<int>>
		{
			new List<int>()
		};
		long num4 = 0L;
		for (int num5 = 0; num5 < num2; num5++)
		{
			if (array[num5] != 0L)
			{
				if (list2[list2.Count - 1].Count > 0 && num4 + array[num5] > 3565158400u)
				{
					list2.Add(new List<int>());
					num4 = 0L;
				}
				list2[list2.Count - 1].Add(num5);
				num4 += array[num5];
			}
		}
		if (list2.Count > 2)
		{
			throw new InvalidOperationException($"дороги {num / 1048576} МБ не влезают в {2} пака по {3400L} МБ");
		}
		return new Layout(list, list2);
	}

	public static void BuildStreamArchive(string outRpf, IEnumerable<string> resourceFiles)
	{
		if (File.Exists(outRpf))
		{
			File.Delete(outRpf);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Create(outRpf);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in resourceFiles.OrderBy((string f) => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
		{
			string text = Path.GetFileName(item).ToLowerInvariant();
			if (!hashSet.Add(text))
			{
				throw new InvalidOperationException("словарь " + text + " дважды в одном архиве");
			}
			IArchiveResourceFile archiveResourceFile = rageArchiveWrapper.Root.CreateResourceFile();
			archiveResourceFile.Name = text;
			using FileStream stream = File.OpenRead(item);
			archiveResourceFile.Import(stream);
		}
		rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
		rageArchiveWrapper.Flush();
	}

	public static string BuildPack(string outDir, int pack, IReadOnlyList<(int Index, string Path)> streamArchives)
	{
		if (streamArchives.Count == 0)
		{
			throw new ArgumentException("пак без стрим-архивов", "streamArchives");
		}
		long num = 0L;
		foreach (var streamArchive in streamArchives)
		{
			string item = streamArchive.Path;
			long length = new FileInfo(item).Length;
			num += length;
			if (length >= 1610612736)
			{
				throw new InvalidOperationException($"стрим-архив {Path.GetFileName(item)} {length / 1048576} МБ: больше потолка {1536L} МБ");
			}
		}
		if (num > 3565158400u)
		{
			throw new InvalidOperationException($"пак {PackName(pack)} {num / 1048576} МБ: больше потолка {3400L} МБ");
		}
		string text = Path.Combine(outDir, PackName(pack));
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, "dlc.rpf");
		if (File.Exists(text2))
		{
			File.Delete(text2);
		}
		List<string> list = streamArchives.Select(((int Index, string Path) s) => StreamArchiveName(s.Index)).ToList();
		using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Create(text2))
		{
			AddText(rageArchiveWrapper.Root, "setup2.xml", Setup2Xml(pack));
			AddText(rageArchiveWrapper.Root, "content.xml", ContentXml(pack, list));
			IArchiveDirectory archiveDirectory = EnsureDir(rageArchiveWrapper.Root, "x64/levels/gta5");
			for (int num2 = 0; num2 < streamArchives.Count; num2++)
			{
				IArchiveBinaryFile archiveBinaryFile = archiveDirectory.CreateBinaryFile();
				archiveBinaryFile.Name = list[num2];
				using FileStream fileStream = File.OpenRead(streamArchives[num2].Path);
				archiveBinaryFile.Import(fileStream);
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.UncompressedSize = (uint)fileStream.Length;
			}
			rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
			rageArchiveWrapper.Flush();
		}
		if (!PatchCustomizationSupport.NormalizeArchiveEncryptionToNG(text2))
		{
			throw new InvalidOperationException("пак не перешифровался в NG (нет ArchiveFix или ключей)");
		}
		return text2;
	}

	public static string Setup2Xml(int pack)
	{
		return $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<SSetupData>\r\n  <deviceName>{DeviceName(pack)}</deviceName>\r\n  <datFile>content.xml</datFile>\r\n  <timeStamp>15/10/2026 00:00:00</timeStamp>\r\n  <nameHash>{NameHash(pack)}</nameHash>\r\n  <contentChangeSets />\r\n  <contentChangeSetGroups>\r\n    <Item>\r\n      <NameHash>GROUP_STARTUP</NameHash>\r\n      <ContentChangeSets>\r\n        <Item>{ChangeSet(pack)}</Item>\r\n      </ContentChangeSets>\r\n    </Item>\r\n  </contentChangeSetGroups>\r\n  <startupScript />\r\n  <scriptCallstackSize value=\"0\" />\r\n  <type>EXTRACONTENT_COMPAT_PACK</type>\r\n  <order value=\"{Order(pack)}\" />\r\n  <minorOrder value=\"0\" />\r\n  <isLevelPack value=\"false\" />\r\n  <dependencyPackHash />\r\n  <requiredVersion />\r\n  <subPackCount value=\"0\" />\r\n</SSetupData>\r\n";
	}

	public static string ContentXml(int pack, IReadOnlyList<string> streamArchiveNames)
	{
		string value = DeviceName(pack);
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<CDataFileMgr__ContentsOfDataFileXml>\r\n  <disabledFiles />\r\n  <includedXmlFiles />\r\n  <includedDataFiles />\r\n  <dataFiles>\r\n");
		StringBuilder stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler;
		foreach (string streamArchiveName in streamArchiveNames)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder3 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(247, 2, stringBuilder2);
			handler.AppendLiteral("    <Item>\r\n      <filename>");
			handler.AppendFormatted(value);
			handler.AppendLiteral(":/%PLATFORM%/levels/gta5/");
			handler.AppendFormatted(streamArchiveName);
			handler.AppendLiteral("</filename>\r\n      <fileType>RPF_FILE</fileType>\r\n      <locked value=\"true\" />\r\n      <disabled value=\"true\" />\r\n      <persistent value=\"true\" />\r\n      <overlay value=\"true\" />\r\n    </Item>\r\n");
			stringBuilder3.Append(ref handler);
		}
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(196, 1, stringBuilder2);
		handler.AppendLiteral("  </dataFiles>\r\n  <contentChangeSets>\r\n    <Item>\r\n      <changeSetName>");
		handler.AppendFormatted(ChangeSet(pack));
		handler.AppendLiteral("</changeSetName>\r\n      <mapChangeSetData />\r\n      <filesToInvalidate />\r\n      <filesToDisable />\r\n      <filesToEnable>\r\n");
		stringBuilder4.Append(ref handler);
		foreach (string streamArchiveName2 in streamArchiveNames)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(47, 2, stringBuilder2);
			handler.AppendLiteral("        <Item>");
			handler.AppendFormatted(value);
			handler.AppendLiteral(":/%PLATFORM%/levels/gta5/");
			handler.AppendFormatted(streamArchiveName2);
			handler.AppendLiteral("</Item>\n");
			stringBuilder5.Append(ref handler);
		}
		stringBuilder.Append("      </filesToEnable>\r\n      <txdToLoad />\r\n      <txdToUnload />\r\n      <residentResources />\r\n      <unregisterResources />\r\n      <requiresLoadingScreen value=\"false\" />\r\n    </Item>\r\n  </contentChangeSets>\r\n  <patchFiles />\r\n</CDataFileMgr__ContentsOfDataFileXml>\r\n");
		return stringBuilder.ToString();
	}

	private static void AddText(IArchiveDirectory dir, string name, string text)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(text);
		IArchiveBinaryFile archiveBinaryFile = dir.CreateBinaryFile();
		archiveBinaryFile.Name = name;
		archiveBinaryFile.Import(new MemoryStream(bytes));
		archiveBinaryFile.IsCompressed = false;
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.UncompressedSize = (uint)bytes.Length;
	}

	private static IArchiveDirectory EnsureDir(IArchiveDirectory root, string path)
	{
		IArchiveDirectory archiveDirectory = root;
		string[] array = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		foreach (string part in array)
		{
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 == null)
			{
				archiveDirectory2 = archiveDirectory.CreateDirectory();
				archiveDirectory2.Name = part;
			}
			archiveDirectory = archiveDirectory2;
		}
		return archiveDirectory;
	}

	public static bool[]? Registered(string updateRpf)
	{
		string text = ReadDlcList(updateRpf, out Encoding _, out bool _);
		if (text != null)
		{
			return (from p in Enumerable.Range(0, 2)
				select DlcListEditor.Has(text, DlcListItem(p))).ToArray();
		}
		return null;
	}

	public static bool SetRegistered(string updateRpf, int count)
	{
		string text = ReadDlcList(updateRpf, out Encoding enc, out bool bom) ?? throw new InvalidOperationException("в update.rpf нет common/data/dlclist.xml");
		string text2 = ApplyRegistration(text, count);
		if (text2 == text)
		{
			return false;
		}
		byte[] value = DlcListEditor.Encode(text2, enc, bom);
		if (!PatchCustomizationSupport.ReplaceFilesInLiveArchive(updateRpf, new KeyValuePair<string, byte[]>[1]
		{
			new KeyValuePair<string, byte[]>("common/data/dlclist.xml", value)
		}, out int appliedCount, out List<string> _) || appliedCount == 0)
		{
			throw new InvalidOperationException("dlclist.xml в update.rpf не записался");
		}
		return true;
	}

	public static bool SetRegisteredNoFix(string updateRpf, int count)
	{
		VanillaGameIndex.EnsureKeys();
		using RageArchiveWrapper7 rageArchiveWrapper = PatchCustomizationSupport.OpenLiveArchiveWithRetry(updateRpf);
		IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root;
		string[] parts = "common/data/dlclist.xml".Split('/');
		string[] subArray = parts[..^1];
		foreach (string p in subArray)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(p, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("в update.rpf нет common/data");
		}
		IArchiveBinaryFile archiveBinaryFile = (archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)) as IArchiveBinaryFile) ?? throw new InvalidOperationException("в update.rpf нет common/data/dlclist.xml");
		(string Text, Encoding Enc, bool Bom) tuple = DlcListEditor.Decode(RukzakService.ReadEntryDecoded(archiveBinaryFile));
		string item = tuple.Text;
		Encoding item2 = tuple.Enc;
		bool item3 = tuple.Bom;
		string text = ApplyRegistration(item, count);
		if (text == item)
		{
			return false;
		}
		byte[] array = DlcListEditor.Encode(text, item2, item3);
		archiveBinaryFile.Import(new MemoryStream(array));
		archiveBinaryFile.IsCompressed = false;
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.UncompressedSize = (uint)array.Length;
		rageArchiveWrapper.Flush();
		return true;
	}

	public static string ApplyRegistration(string text, int count)
	{
		string text2 = text;
		if (count >= 2 && !DlcListEditor.Has(text2, DlcListItem(0)) && DlcListEditor.Has(text2, DlcListItem(1)))
		{
			text2 = DlcListEditor.Remove(text2, DlcListItem(1));
		}
		for (int i = 0; i < 2; i++)
		{
			text2 = ((i < count) ? DlcListEditor.Add(text2, DlcListItem(i)) : DlcListEditor.Remove(text2, DlcListItem(i)));
		}
		return text2;
	}

	private static string? ReadDlcList(string updateRpf, out Encoding enc, out bool bom)
	{
		enc = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
		bom = false;
		byte[] array = PatchCustomizationSupport.TryExtractLiveFileBytes(updateRpf, "common/data/dlclist.xml");
		if (array == null)
		{
			return null;
		}
		string result;
		(result, enc, bom) = DlcListEditor.Decode(array);
		return result;
	}

	public static void Install(string gtaRoot, IReadOnlyList<string> builtDlcRpfs, Action<string>? log = null, string? updateRpf = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		int count = builtDlcRpfs.Count;
		if ((count > 2 || count == 0) ? true : false)
		{
			throw new ArgumentException("паков 1 или 2", "builtDlcRpfs");
		}
		string text = updateRpf ?? UpdateRpf(gtaRoot);
		if (!File.Exists(text))
		{
			throw new FileNotFoundException("update.rpf не найден", text);
		}
		for (int num = 0; num < builtDlcRpfs.Count; num++)
		{
			Directory.CreateDirectory(PackDir(gtaRoot, num));
			string text2 = PackRpf(gtaRoot, num);
			string text3 = text2 + ".mgtmp";
			try
			{
				File.Copy(builtDlcRpfs[num], text3, overwrite: true);
				File.Move(text3, text2, overwrite: true);
			}
			finally
			{
				try
				{
					if (File.Exists(text3))
					{
						File.Delete(text3);
					}
				}
				catch
				{
				}
			}
			log($"пак на месте: {text2} ({new FileInfo(text2).Length / 1048576} МБ)");
		}
		bool flag = SetRegistered(text, builtDlcRpfs.Count);
		log(flag ? "строки паков в dlclist.xml обновлены" : "строки паков уже были в dlclist.xml");
		for (int num2 = builtDlcRpfs.Count; num2 < 2; num2++)
		{
			DeletePackDir(gtaRoot, num2, log);
		}
	}

	public static void Uninstall(string gtaRoot, Action<string>? log = null, string? updateRpf = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		string text = updateRpf ?? UpdateRpf(gtaRoot);
		if (File.Exists(text))
		{
			bool[] array = Registered(text);
			if (array != null && array.Any((bool r) => r))
			{
				SetRegistered(text, 0);
				log("строки паков убраны из dlclist.xml");
			}
		}
		for (int num = 0; num < 2; num++)
		{
			DeletePackDir(gtaRoot, num, log);
		}
	}

	private static void DeletePackDir(string gtaRoot, int pack, Action<string> log)
	{
		string text = PackDir(gtaRoot, pack);
		if (Directory.Exists(text))
		{
			Directory.Delete(text, recursive: true);
			log("папка пака удалена: " + text);
		}
	}
}
