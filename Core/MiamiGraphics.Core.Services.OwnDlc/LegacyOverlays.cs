using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MiamiGraphics.Core.Services.Mapping;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.OwnDlc;

public static class LegacyOverlays
{
	public static Dictionary<string, OwnDlcPart>? Extract(string updateRpf, IEnumerable<(string Folder, string File)> wanted, string outDir)
	{
		Dictionary<string, OwnDlcPart> dictionary = new Dictionary<string, OwnDlcPart>(StringComparer.OrdinalIgnoreCase);
		List<(string, string)> list = wanted.ToList();
		if (list.Count == 0 || !File.Exists(updateRpf))
		{
			return dictionary;
		}
		try
		{
			VanillaGameIndex.EnsureKeys();
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpf);
			IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return dictionary;
			}
			List<(string, string)> source = (from it in XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile))).Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>()
				select (Rel: ZalazyService.UpdateRelPath(it.Element("filename")?.Value) ?? "", Type: it.Element("fileType")?.Value?.Trim() ?? "") into x
				where x.Rel.Length > 0
				select x).ToList();
			foreach (var item3 in list)
			{
				string item = item3.Item1;
				string file = item3.Item2;
				string text = item.Replace('\\', '/').Trim('/');
				string rel = (text + "/" + file).ToLowerInvariant();
				if (!source.Any(((string Rel, string Type) x) => x.Rel == rel))
				{
					continue;
				}
				IArchiveFile archiveFile2 = Walk(rageArchiveWrapper.Root, text)?.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(file, StringComparison.OrdinalIgnoreCase));
				if (archiveFile2 != null)
				{
					List<string> ytyps = source.Where(((string Rel, string Type) x) => x.Type.Equals("DLC_ITYP_REQUEST", StringComparison.OrdinalIgnoreCase) && x.Rel.StartsWith(rel + "/", StringComparison.Ordinal)).Select(((string Rel, string Type) x) =>
					{
						string item2 = x.Rel;
						int num = rel.Length + 1;
						return item2.Substring(num, item2.Length - num);
					}).Distinct(StringComparer.OrdinalIgnoreCase)
						.ToList();
					Directory.CreateDirectory(outDir);
					string text2 = Path.Combine(outDir, file.ToLowerInvariant());
					using (FileStream stream = File.Create(text2))
					{
						archiveFile2.Export(stream);
					}
					dictionary[file] = OwnDlcPart.FromFile(file.ToLowerInvariant(), text2, ytyps);
				}
			}
			return dictionary;
		}
		catch
		{
			return null;
		}
	}

	private static IArchiveDirectory? Walk(IArchiveDirectory root, string path)
	{
		IArchiveDirectory archiveDirectory = root;
		string[] array = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		foreach (string part in array)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		return archiveDirectory;
	}
}
