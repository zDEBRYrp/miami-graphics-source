using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Services.Mapping;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Vegetation.Dlc;

public static class DlcListEditor
{
	public const string EntryPath = "common/data/dlclist.xml";

	public static string ItemA => VegetationDlcLayout.A.DlcListItem;

	public static string ItemB => VegetationDlcLayout.B.DlcListItem;

	private static Regex ItemRegex(string item)
	{
		return new Regex("<Item>\\s*" + Regex.Escape(item) + "\\s*</Item>", RegexOptions.IgnoreCase);
	}

	public static bool Has(string xml, string item)
	{
		return ItemRegex(item).IsMatch(xml ?? "");
	}

	public static string Add(string xml, string item)
	{
		if (xml == null)
		{
			throw new ArgumentNullException("xml");
		}
		if (Has(xml, item))
		{
			return xml;
		}
		Match match = Regex.Match(xml, "</Paths\\s*>", RegexOptions.IgnoreCase | RegexOptions.RightToLeft);
		if (!match.Success)
		{
			throw new InvalidDataException("dlclist.xml: нет </Paths>.");
		}
		string text = (xml.Contains("\r\n") ? "\r\n" : "\n");
		MatchCollection matchCollection = Regex.Matches(xml.Substring(0, match.Index), "(?m)^([ \\t]*)<Item>");
		string text2;
		if (matchCollection.Count > 0)
		{
			text2 = matchCollection[matchCollection.Count - 1].Groups[1].Value;
		}
		else
		{
			Match match2 = Regex.Match(xml, "(?m)^([ \\t]*)<Paths\\s*>", RegexOptions.IgnoreCase);
			text2 = (match2.Success ? match2.Groups[1].Value : "") + "\t";
		}
		int num = xml.LastIndexOf('\n', Math.Max(0, match.Index - 1)) + 1;
		if (xml.Substring(num, match.Index - num).Trim().Length == 0)
		{
			return xml.Substring(0, num) + text2 + "<Item>" + item + "</Item>" + text + xml.Substring(num);
		}
		return xml.Substring(0, match.Index) + text + text2 + "<Item>" + item + "</Item>" + text + xml.Substring(match.Index);
	}

	public static string Remove(string xml, string item)
	{
		if (xml == null)
		{
			throw new ArgumentNullException("xml");
		}
		string input = new Regex("(?m)^[ \\t]*<Item>\\s*" + Regex.Escape(item) + "\\s*</Item>[ \\t]*(\\r?\\n)?", RegexOptions.IgnoreCase).Replace(xml, "");
		return ItemRegex(item).Replace(input, "");
	}

	public static string Apply(string xml, bool a, bool b)
	{
		string xml2 = xml;
		if ((a & b) && !Has(xml2, ItemA) && Has(xml2, ItemB))
		{
			xml2 = Remove(xml2, ItemB);
		}
		xml2 = (a ? Add(xml2, ItemA) : Remove(xml2, ItemA));
		return b ? Add(xml2, ItemB) : Remove(xml2, ItemB);
	}

	public static bool ApplyToUpdateRpf(string updateRpfPath, bool a, bool b)
	{
		VanillaGameIndex.EnsureKeys();
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		IArchiveFile archiveFile = FindFile(rageArchiveWrapper.Root, "common/data/dlclist.xml") ?? throw new InvalidDataException("В update.rpf нет common/data/dlclist.xml.");
		(string Text, Encoding Enc, bool Bom) tuple = Decode(RukzakService.ReadEntryDecoded(archiveFile));
		string item = tuple.Text;
		Encoding item2 = tuple.Enc;
		bool item3 = tuple.Bom;
		string text = Apply(item, a, b);
		if (text == item)
		{
			return false;
		}
		byte[] array = Encode(text, item2, item3);
		IArchiveBinaryFile obj = (archiveFile as IArchiveBinaryFile) ?? throw new InvalidDataException("dlclist.xml в update.rpf не бинарная запись.");
		obj.Import(new MemoryStream(array));
		obj.IsCompressed = false;
		obj.IsEncrypted = false;
		obj.UncompressedSize = (uint)array.Length;
		rageArchiveWrapper.Flush();
		return true;
	}

	public static bool SetItem(IArchiveDirectory root, string item, bool on)
	{
		IArchiveFile archiveFile = FindFile(root, "common/data/dlclist.xml") ?? throw new InvalidDataException("В update.rpf нет common/data/dlclist.xml.");
		(string Text, Encoding Enc, bool Bom) tuple = Decode(RukzakService.ReadEntryDecoded(archiveFile));
		string item2 = tuple.Text;
		Encoding item3 = tuple.Enc;
		bool item4 = tuple.Bom;
		string text = (on ? Add(item2, item) : Remove(item2, item));
		if (text == item2)
		{
			return false;
		}
		IArchiveBinaryFile obj = (archiveFile as IArchiveBinaryFile) ?? throw new InvalidDataException("dlclist.xml в update.rpf не бинарная запись.");
		byte[] array = Encode(text, item3, item4);
		obj.Import(new MemoryStream(array));
		obj.IsCompressed = false;
		obj.IsEncrypted = false;
		obj.UncompressedSize = (uint)array.Length;
		return true;
	}

	public static bool? HasItem(string updateRpfPath, string item)
	{
		try
		{
			string text = ReadText(updateRpfPath);
			return (text != null) ? new bool?(Has(text, item)) : ((bool?)null);
		}
		catch
		{
			return null;
		}
	}

	public static (bool A, bool B) Read(string updateRpfPath)
	{
		string text = ReadText(updateRpfPath);
		if (text != null)
		{
			return (A: Has(text, ItemA), B: Has(text, ItemB));
		}
		return (A: false, B: false);
	}

	public static string? ReadText(string updateRpfPath)
	{
		VanillaGameIndex.EnsureKeys();
		using FileStream stream = new FileStream(updateRpfPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, Path.GetFileName(updateRpfPath), leaveOpen: true);
		IArchiveFile archiveFile = FindFile(rageArchiveWrapper.Root, "common/data/dlclist.xml");
		return (archiveFile == null) ? null : Decode(RukzakService.ReadEntryDecoded(archiveFile)).Text;
	}

	private static IArchiveFile? FindFile(IArchiveDirectory root, string path)
	{
		string[] parts = path.Split('/');
		IArchiveDirectory archiveDirectory = root;
		string[] subArray = parts[..^1];
		foreach (string p in subArray)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(p, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		return archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
	}

	internal static (string Text, Encoding Enc, bool Bom) Decode(byte[] raw)
	{
		if (raw.Length >= 3 && raw[0] == 239 && raw[1] == 187 && raw[2] == 191)
		{
			return (Text: new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(raw, 3, raw.Length - 3), Enc: new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), Bom: true);
		}
		if (raw.Length >= 2 && raw[0] == byte.MaxValue && raw[1] == 254)
		{
			return (Text: Encoding.Unicode.GetString(raw, 2, raw.Length - 2), Enc: Encoding.Unicode, Bom: true);
		}
		if (raw.Length >= 2 && raw[0] == 254 && raw[1] == byte.MaxValue)
		{
			return (Text: Encoding.BigEndianUnicode.GetString(raw, 2, raw.Length - 2), Enc: Encoding.BigEndianUnicode, Bom: true);
		}
		return (Text: new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(raw), Enc: new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), Bom: false);
	}

	internal static byte[] Encode(string text, Encoding enc, bool bom)
	{
		byte[] bytes = enc.GetBytes(text);
		if (!bom)
		{
			return bytes;
		}
		return ((!(enc is UTF8Encoding)) ? enc.GetPreamble() : new byte[3] { 239, 187, 191 }).Concat(bytes).ToArray();
	}
}
