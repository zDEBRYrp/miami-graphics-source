using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class BackpackOverlayGuard
{
	public sealed record DisabledOverlay(string Path, string ChangeSet);

	private const string UpdatePrefix = "update:/";

	private static readonly Regex HandModel = new Regex("^hand_\\d{3}_[a-z]\\.ydd$", RegexOptions.IgnoreCase);

	private static readonly string[] ModelExts = new string[4] { ".ydd", ".ydr", ".yft", ".ytd" };

	public static bool IsBackpackOnly(IEnumerable<string> fileNames)
	{
		List<string> source = (from n in fileNames.Select(Path.GetFileName)
			where n != null && ModelExts.Any((string e) => n.EndsWith(e, StringComparison.OrdinalIgnoreCase))
			select (n)).ToList();
		if (source.Any((string n) => HandModel.IsMatch(n)))
		{
			return source.All((string n) => n.StartsWith("hand_", StringComparison.OrdinalIgnoreCase));
		}
		return false;
	}

	public static List<string> EnabledCandidates(XDocument doc)
	{
		List<string> list = new List<string>();
		foreach (XElement item in FilesToEnableItems(doc))
		{
			string text = item.Value.Trim();
			if (text.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
			{
				string text2 = text.Substring("update:/".Length);
				if (text2.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && !text2.Contains('%') && !text2.StartsWith("common/", StringComparison.OrdinalIgnoreCase) && !text2.StartsWith("dlc_patch/", StringComparison.OrdinalIgnoreCase) && !text2.StartsWith("rukzak/", StringComparison.OrdinalIgnoreCase) && !list.Contains(text2, StringComparer.OrdinalIgnoreCase))
				{
					list.Add(text2);
				}
			}
		}
		return list;
	}

	public static List<DisabledOverlay> DisableInXml(XDocument doc, IEnumerable<string> relPaths)
	{
		HashSet<string> hashSet = new HashSet<string>(relPaths.Select((string p) => "update:/" + p), StringComparer.OrdinalIgnoreCase);
		List<DisabledOverlay> list = new List<DisabledOverlay>();
		foreach (XElement item in FilesToEnableItems(doc).ToList())
		{
			string text = item.Value.Trim();
			if (hashSet.Contains(text))
			{
				string changeSet = item.Parent?.Parent?.Element("changeSetName")?.Value?.Trim() ?? string.Empty;
				list.Add(new DisabledOverlay(text.Substring("update:/".Length), changeSet));
				item.Remove();
			}
		}
		return list;
	}

	public static int EnableInXml(XDocument doc, IEnumerable<DisabledOverlay> overlays)
	{
		int num = 0;
		List<XElement> source = doc.Root?.Element("contentChangeSets")?.Elements("Item").ToList() ?? new List<XElement>();
		foreach (DisabledOverlay o in overlays)
		{
			string value = "update:/" + o.Path;
			if (!FilesToEnableItems(doc).Any((XElement i) => string.Equals(i.Value.Trim(), value, StringComparison.OrdinalIgnoreCase)))
			{
				XElement xElement = (source.FirstOrDefault((XElement s) => string.Equals(s.Element("changeSetName")?.Value?.Trim(), o.ChangeSet, StringComparison.OrdinalIgnoreCase)) ?? source.FirstOrDefault((XElement s) => string.Equals(s.Element("changeSetName")?.Value?.Trim(), "CCS_TITLE_UPDATE_STREAMING", StringComparison.OrdinalIgnoreCase)))?.Element("filesToEnable");
				if (xElement != null)
				{
					xElement.Add(new XElement("Item", value));
					num++;
				}
			}
		}
		return num;
	}

	public static List<DisabledOverlay> Disable(string updateRpfPath)
	{
		RageArchiveWrapper7 arc = RageArchiveWrapper7.Open(updateRpfPath);
		try
		{
			IArchiveFile archiveFile = ContentXml(arc.Root);
			XDocument doc = XDocument.Parse(RukzakService.DecodeText(RukzakService.ReadEntryDecoded(archiveFile)));
			List<string> list = (from rel in EnabledCandidates(doc)
				where IsBagArchive(arc.Root, rel)
				select rel).ToList();
			if (list.Count == 0)
			{
				return new List<DisabledOverlay>();
			}
			List<DisabledOverlay> result = DisableInXml(doc, list);
			WriteContentXml(archiveFile, doc);
			arc.Flush();
			return result;
		}
		finally
		{
			if (arc != null)
			{
				((IDisposable)arc).Dispose();
			}
		}
	}

	public static int Restore(string updateRpfPath, IEnumerable<DisabledOverlay> overlays)
	{
		RageArchiveWrapper7 arc = RageArchiveWrapper7.Open(updateRpfPath);
		try
		{
			List<DisabledOverlay> list = overlays.Where((DisabledOverlay o) => FindFile(arc.Root, o.Path) != null).ToList();
			if (list.Count == 0)
			{
				return 0;
			}
			IArchiveFile archiveFile = ContentXml(arc.Root);
			XDocument doc = XDocument.Parse(RukzakService.DecodeText(RukzakService.ReadEntryDecoded(archiveFile)));
			int num = EnableInXml(doc, list);
			if (num == 0)
			{
				return 0;
			}
			WriteContentXml(archiveFile, doc);
			arc.Flush();
			return num;
		}
		finally
		{
			if (arc != null)
			{
				((IDisposable)arc).Dispose();
			}
		}
	}

	public static List<string> Find(string updateRpfPath)
	{
		RageArchiveWrapper7 arc = RageArchiveWrapper7.OpenRead(updateRpfPath);
		try
		{
			return (from rel in EnabledCandidates(XDocument.Parse(RukzakService.DecodeText(RukzakService.ReadEntryDecoded(ContentXml(arc.Root)))))
				where IsBagArchive(arc.Root, rel)
				select rel).ToList();
		}
		finally
		{
			if (arc != null)
			{
				((IDisposable)arc).Dispose();
			}
		}
	}

	private static IEnumerable<XElement> FilesToEnableItems(XDocument doc)
	{
		return doc.Root?.Element("contentChangeSets")?.Elements("Item").SelectMany((XElement cs) => cs.Element("filesToEnable")?.Elements("Item") ?? Enumerable.Empty<XElement>()) ?? Enumerable.Empty<XElement>();
	}

	private static IArchiveFile ContentXml(IArchiveDirectory root)
	{
		return root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) ?? throw UpdateRpfContentXml.Missing(root);
	}

	private static void WriteContentXml(IArchiveFile entry, XDocument doc)
	{
		IArchiveBinaryFile obj = (entry as IArchiveBinaryFile) ?? throw new InvalidOperationException("content.xml is not a binary entry.");
		byte[] array = RukzakService.SerializeXml(doc);
		obj.Import(new MemoryStream(array));
		obj.IsCompressed = false;
		obj.IsEncrypted = false;
		obj.UncompressedSize = (uint)array.Length;
	}

	private static IArchiveFile? FindFile(IArchiveDirectory root, string rel)
	{
		string[] segs = rel.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < segs.Length - 1; i++)
		{
			if (archiveDirectory == null)
			{
				break;
			}
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(segs[i], StringComparison.OrdinalIgnoreCase));
		}
		return archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(segs[^1], StringComparison.OrdinalIgnoreCase));
	}

	private static bool IsBagArchive(IArchiveDirectory root, string rel)
	{
		try
		{
			if (!(FindFile(root, rel) is IArchiveBinaryFile archiveBinaryFile))
			{
				return false;
			}
			using Stream stream = archiveBinaryFile.GetStream();
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, Path.GetFileName(rel), leaveOpen: true);
			List<string> list = new List<string>();
			Collect(rageArchiveWrapper.Root, list);
			return IsBackpackOnly(list);
		}
		catch
		{
			return false;
		}
	}

	private static void Collect(IArchiveDirectory dir, List<string> names)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			names.Add(archiveFile.Name);
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			Collect(directories[i], names);
		}
	}
}
