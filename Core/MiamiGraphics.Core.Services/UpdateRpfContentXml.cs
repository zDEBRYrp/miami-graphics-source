using System;
using System.IO;
using System.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class UpdateRpfContentXml
{
	public const string FileName = "content.xml";

	public static IArchiveFile? Find(IArchiveDirectory root)
	{
		return root.GetFiles().FirstOrDefault((IArchiveFile f) => (f.Name ?? "").Equals("content.xml", StringComparison.OrdinalIgnoreCase));
	}

	public static IArchiveFile Require(IArchiveDirectory root)
	{
		return Find(root) ?? throw Missing(root);
	}

	public static ContentXmlMissingException Missing(IArchiveDirectory root)
	{
		return new ContentXmlMissingException(Diagnostics(root));
	}

	public static string Diagnostics(IArchiveDirectory root)
	{
		try
		{
			string[] names = (from f in root.GetFiles()
				select f.Name ?? "").ToArray();
			string[] names2 = (from d in root.GetDirectories()
				select d.Name ?? "").ToArray();
			return "root files=" + Names(names) + " dirs=" + Names(names2);
		}
		catch (Exception ex)
		{
			return "root unreadable: " + ex.Message;
		}
		static string Names(string[] array)
		{
			return $"{array.Length} [{string.Join(", ", from n in array.Take(24)
				select "'" + n + "'")}{((array.Length > 24) ? ", ..." : "")}]";
		}
	}

	public static string? Probe(string updateRpfPath)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			if (Find(rageArchiveWrapper.Root) != null)
			{
				return null;
			}
			return $"{Path.GetFileName(updateRpfPath)} length={new FileInfo(updateRpfPath).Length} toc={rageArchiveWrapper.archive_.Encryption} {Diagnostics(rageArchiveWrapper.Root)}";
		}
		catch
		{
			return null;
		}
	}
}
