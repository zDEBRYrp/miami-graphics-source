using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MiamiGraphics.Core.Parser;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class LiveArenaInstaller
{
	public sealed class Removed
	{
		public List<string> DataItems { get; set; } = new List<string>();

		public List<EnableItem> Enable { get; set; } = new List<EnableItem>();
	}

	public sealed class EnableItem
	{
		public string ChangeSet { get; set; } = "";

		public string File { get; set; } = "";
	}

	public sealed class Plan
	{
		public byte[] ContentXml { get; set; } = Array.Empty<byte>();

		public List<KeyValuePair<string, byte[]>> Files { get; } = new List<KeyValuePair<string, byte[]>>();

		public Removed Removed { get; } = new Removed();
	}

	public const string ArenaDir = "miami_redux_arena";

	private const string StreamingSet = "CCS_TITLE_UPDATE_STREAMING";

	public static List<string> DetectLiveArena(string updateRpf)
	{
		using IArchive archive = RageArchiveWrapper7.OpenRead(updateRpf);
		ContentXmlInfo contentInfo = new ContentXmlAnalyzer().AnalyzeFromArchive(archive.Root);
		ComponentInfo componentInfo = ArenaComponentDetector.Detect(archive.Root, contentInfo);
		return componentInfo.IsFound ? componentInfo.InternalPaths.Select(Norm).Distinct().ToList() : new List<string>();
	}

	public static Plan Build(byte[] contentXml, IEnumerable<string> unregister, IReadOnlyList<KeyValuePair<string, byte[]>> donorFiles)
	{
		XDocument xDocument = XDocument.Parse(ZalazyService.DecodeText(contentXml));
		HashSet<string> remove = new HashSet<string>(unregister.Select(Norm), StringComparer.Ordinal);
		Plan plan = new Plan();
		XElement xElement = xDocument.Root.Element("dataFiles") ?? new XElement("dataFiles");
		if (xElement.Parent == null)
		{
			xDocument.Root.Add(xElement);
		}
		XElement xElement2 = null;
		foreach (XElement item in xElement.Elements("Item").ToList())
		{
			string fn = item.Element("filename")?.Value?.Trim() ?? "";
			if (Drop(fn))
			{
				if (xElement2 == null)
				{
					xElement2 = new XElement(item);
				}
				if (!Ours(fn))
				{
					plan.Removed.DataItems.Add(item.ToString(SaveOptions.DisableFormatting));
				}
				item.Remove();
			}
		}
		foreach (XElement item2 in xDocument.Descendants("contentChangeSets").Elements("Item"))
		{
			string changeSet = item2.Element("changeSetName")?.Value?.Trim() ?? "";
			foreach (XElement item3 in item2.Elements("filesToEnable"))
			{
				foreach (XElement item4 in item3.Elements("Item").ToList())
				{
					string text = item4.Value?.Trim() ?? "";
					if (Drop(text))
					{
						if (!Ours(text))
						{
							plan.Removed.Enable.Add(new EnableItem
							{
								ChangeSet = changeSet,
								File = text
							});
						}
						item4.Remove();
					}
				}
			}
		}
		if (xElement2 == null)
		{
			xElement2 = new XElement("Item", new XElement("filename", "PLACEHOLDER"), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true")));
		}
		XElement xElement3 = StreamingFilesToEnable(xDocument);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (var (text3, value) in donorFiles)
		{
			string text4 = Path.GetFileName(text3.Replace('\\', '/')).ToLowerInvariant();
			string text5 = "miami_redux_arena/" + text4;
			int num = 2;
			while (!hashSet.Add(text5))
			{
				text5 = $"{"miami_redux_arena"}/{num}_{text4}";
				num++;
			}
			plan.Files.Add(new KeyValuePair<string, byte[]>(text5, value));
			XElement xElement4 = new XElement(xElement2);
			XElement xElement5 = xElement4.Element("filename");
			if (xElement5 != null)
			{
				xElement5.Value = "update:/" + text5;
			}
			else
			{
				xElement4.AddFirst(new XElement("filename", "update:/" + text5));
			}
			xElement.Add(xElement4);
			xElement3?.Add(new XElement("Item", "update:/" + text5));
		}
		plan.ContentXml = ZalazyService.SerializeXml(xDocument);
		return plan;
		bool Drop(string text6)
		{
			if (!remove.Contains(Norm(text6)))
			{
				return Ours(text6);
			}
			return true;
		}
		static bool Ours(string p)
		{
			return Norm(p).StartsWith("miami_redux_arena/", StringComparison.Ordinal);
		}
	}

	public static byte[] Restore(byte[] contentXml, Removed removed)
	{
		XDocument xDocument = XDocument.Parse(ZalazyService.DecodeText(contentXml));
		XElement xElement = xDocument.Root.Element("dataFiles") ?? new XElement("dataFiles");
		if (xElement.Parent == null)
		{
			xDocument.Root.Add(xElement);
		}
		foreach (XElement item in xElement.Elements("Item").ToList())
		{
			if (Ours(item.Element("filename")?.Value?.Trim() ?? ""))
			{
				item.Remove();
			}
		}
		foreach (XElement item2 in xDocument.Descendants("filesToEnable").Elements("Item").ToList())
		{
			if (Ours(item2.Value?.Trim() ?? ""))
			{
				item2.Remove();
			}
		}
		HashSet<string> hashSet = new HashSet<string>(from i in xElement.Elements("Item")
			select Norm(i.Element("filename")?.Value ?? ""), StringComparer.Ordinal);
		foreach (string dataItem in removed.DataItems)
		{
			XElement xElement2 = XElement.Parse(dataItem);
			if (hashSet.Add(Norm(xElement2.Element("filename")?.Value ?? "")))
			{
				xElement.Add(xElement2);
			}
		}
		foreach (EnableItem e in removed.Enable)
		{
			XElement xElement3 = xDocument.Descendants("contentChangeSets").Elements("Item").FirstOrDefault((XElement x) => string.Equals(x.Element("changeSetName")?.Value?.Trim(), e.ChangeSet, StringComparison.OrdinalIgnoreCase))?.Element("filesToEnable");
			if (xElement3 != null && !xElement3.Elements("Item").Any((XElement i) => Norm(i.Value) == Norm(e.File)))
			{
				xElement3.Add(new XElement("Item", e.File));
			}
		}
		return ZalazyService.SerializeXml(xDocument);
		static bool Ours(string fn)
		{
			return Norm(fn).StartsWith("miami_redux_arena/", StringComparison.Ordinal);
		}
	}

	public static HashSet<string> PlainEntries(string updateRpf)
	{
		HashSet<string> set = new HashSet<string>(StringComparer.Ordinal);
		using (IArchive archive = RageArchiveWrapper7.OpenRead(updateRpf))
		{
			Walk(archive.Root, "");
			return set;
		}
		void Walk(IArchiveDirectory dir, string prefix)
		{
			IArchiveFile[] files = dir.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				set.Add((prefix + archiveFile.Name).ToLowerInvariant());
			}
			IArchiveDirectory[] directories = dir.GetDirectories();
			foreach (IArchiveDirectory archiveDirectory in directories)
			{
				Walk(archiveDirectory, prefix + archiveDirectory.Name + "/");
			}
		}
	}

	private static XElement? StreamingFilesToEnable(XDocument doc)
	{
		XElement xElement = doc.Descendants("contentChangeSets").Elements("Item").FirstOrDefault((XElement x) => string.Equals(x.Element("changeSetName")?.Value?.Trim(), "CCS_TITLE_UPDATE_STREAMING", StringComparison.OrdinalIgnoreCase));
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

	private static string Norm(string p)
	{
		return Regex.Replace(p.Trim().Replace('\\', '/'), "^[a-z0-9_]+:/", "", RegexOptions.IgnoreCase).Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase).Trim('/')
			.ToLowerInvariant();
	}
}
