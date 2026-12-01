using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Xml.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Climbs;

public static class ClimbSetDetector
{
	public sealed record FoundSet(string RelPath, string? Profile, bool Ours, int Order, IReadOnlyList<string> Models, byte[]? Ytyp, byte[]? Ymap)
	{
		public string? YmapSha
		{
			get
			{
				if (Ymap != null)
				{
					return Convert.ToHexString(SHA256.HashData(Ymap)).ToLowerInvariant();
				}
				return null;
			}
		}
	}

	private static readonly string[] ClimbTokens = new string[14]
	{
		"firstpov", "thirdpov", "peoplehere", "teamneed", "climbs.ymap", "climbs.ytyp", "mirz5rp.ytyp", "mirzus.ymap", "spexpov", "spexrgcl",
		"posltif", "pov1.yd", "pov3.yd", "gucciv3_"
	};

	private const long MaxNestedBytes = 67108864L;

	public static IReadOnlyList<FoundSet> Detect(string updateRpfPath, string? excludeRelPath = null)
	{
		if (!File.Exists(updateRpfPath))
		{
			return new List<FoundSet>();
		}
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			return DetectOn(rageArchiveWrapper.Root, excludeRelPath);
		}
		catch
		{
			return new List<FoundSet>();
		}
	}

	public static IReadOnlyList<FoundSet> DetectOn(IArchiveDirectory root, string? excludeRelPath = null, bool refuseUnreadable = false)
	{
		List<FoundSet> list = new List<FoundSet>();
		try
		{
			foreach (var (text, order) in DataFilesOrder(root).Select((string r, int i) => (r: r, i: i)))
			{
				if (!text.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || (excludeRelPath != null && text.Equals(excludeRelPath, StringComparison.OrdinalIgnoreCase)) || !(Find(root, text) is IArchiveBinaryFile archiveBinaryFile) || archiveBinaryFile.Size > 67108864)
				{
					continue;
				}
				try
				{
					FoundSet foundSet = Inspect(archiveBinaryFile, text, order);
					if ((object)foundSet != null)
					{
						list.Add(foundSet);
					}
				}
				catch (NotSupportedException ex) when (refuseUnreadable && ex.Message.StartsWith("svoy.", StringComparison.Ordinal))
				{
					throw;
				}
				catch
				{
				}
			}
		}
		catch (NotSupportedException ex2) when (refuseUnreadable && ex2.Message.StartsWith("svoy.", StringComparison.Ordinal))
		{
			throw;
		}
		catch
		{
		}
		return list;
	}

	internal static List<string> DataFilesOrder(IArchiveDirectory root)
	{
		List<string> list = new List<string>();
		IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile == null)
		{
			return list;
		}
		foreach (XElement item in XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile))).Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			string text = ZalazyService.UpdateRelPath(item.Element("filename")?.Value);
			if (text != null && !list.Contains(text))
			{
				list.Add(text);
			}
		}
		return list;
	}

	private static IArchiveFile? Find(IArchiveDirectory root, string rel)
	{
		string[] parts = rel.Split('/', StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			if (archiveDirectory == null)
			{
				break;
			}
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory x) => x.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
		}
		return archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
	}

	private static FoundSet? Inspect(IArchiveBinaryFile bin, string rel, int order)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_climbset_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Path.Combine(text, bin.Name);
			using (FileStream stream = File.Create(text2))
			{
				bin.Export(stream);
			}
			return InspectFile(text2, rel, order);
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	public static FoundSet? InspectFile(string rpfPath, string rel, int order = 0)
	{
		List<string> list;
		using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(rpfPath))
		{
			list = (from f in rageArchiveWrapper.Root.GetFiles()
				select f.Name).ToList();
		}
		if (!list.Any((string n) => ClimbTokens.Any((string t) => n.Contains(t, StringComparison.OrdinalIgnoreCase))))
		{
			return null;
		}
		string text = ClimbProfiles.Of(list);
		List<string> models = (from n in list
			where n.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase)
			select Path.GetFileNameWithoutExtension(n).ToLowerInvariant()).Where(ClimbSlots.ModelNames.Contains).ToList();
		byte[] value = null;
		byte[] value2 = null;
		if (text != null)
		{
			(string, string)? tuple = ClimbProfiles.Files(text);
			if (tuple.HasValue)
			{
				(string, string) valueOrDefault = tuple.GetValueOrDefault();
				Dictionary<string, byte[]> dictionary = PatchCustomizationSupport.ExtractManyFromArchive(rpfPath, new string[2] { valueOrDefault.Item1, valueOrDefault.Item2 });
				dictionary.TryGetValue(valueOrDefault.Item1, out value);
				dictionary.TryGetValue(valueOrDefault.Item2, out value2);
				if (value == null || value2 == null)
				{
					text = null;
				}
			}
		}
		bool ours = ZalazyService.All.Any((ZalazyService.Variant v) => v.RelPath.Equals(rel, StringComparison.OrdinalIgnoreCase));
		return new FoundSet(rel, text, ours, order, models, value, value2);
	}
}
