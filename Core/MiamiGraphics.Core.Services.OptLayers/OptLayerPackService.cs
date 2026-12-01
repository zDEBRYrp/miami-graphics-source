using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Xml.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.OptLayers;

public static class OptLayerPackService
{
	public sealed record Snapshot(IReadOnlySet<string> Containers, IReadOnlyDictionary<string, string?> EntrySha);

	public static void Apply(string updateRpfPath, IReadOnlyList<OptLayerOp> ops)
	{
		if (ops.Count == 0)
		{
			return;
		}
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		if (ops.Any((OptLayerOp o) => (o is OptLayerOp.PutContainer || o is OptLayerOp.DropContainer) ? true : false))
		{
			IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) ?? throw UpdateRpfContentXml.Missing(rageArchiveWrapper.Root);
			XDocument doc = XDocument.Parse(MiamiOptPackService.DecodeText(MiamiOptPackService.ReadEntryDecoded(archiveFile)));
			foreach (OptLayerOp op in ops)
			{
				string suffix = "/miami_opt_layers/" + op.Def.ContainerFile;
				if (op is OptLayerOp.PutContainer)
				{
					MiamiOptPackService.AddEntries(doc, "miami_opt_layers", op.Def.ContainerFile);
				}
				else if (op is OptLayerOp.DropContainer)
				{
					MiamiOptPackService.RemoveEntriesBySuffix(doc, suffix);
				}
			}
			if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
			{
				byte[] array = MiamiOptPackService.SerializeXml(doc);
				archiveBinaryFile.Import(new MemoryStream(array));
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.UncompressedSize = (uint)array.Length;
			}
		}
		foreach (OptLayerOp op2 in ops)
		{
			OptLayerOp.PutContainer putContainer = op2 as OptLayerOp.PutContainer;
			if ((object)putContainer == null)
			{
				OptLayerOp.DropContainer dropContainer = op2 as OptLayerOp.DropContainer;
				if ((object)dropContainer == null)
				{
					if (!(op2 is OptLayerOp.PutEntry putEntry))
					{
						if (op2 is OptLayerOp.DeleteEntry deleteEntry)
						{
							var (archiveDirectory, archiveFile2) = Locate(rageArchiveWrapper.Root, deleteEntry.Def.EntryPath);
							if (archiveDirectory != null && archiveFile2 != null)
							{
								archiveDirectory.DeleteFile(archiveFile2);
							}
						}
					}
					else
					{
						MiamiOptPackService.WriteFile(rageArchiveWrapper.Root, putEntry.Def.EntryPath, putEntry.Bytes);
					}
					continue;
				}
				IArchiveDirectory archiveDirectory2 = MiamiOptPackService.FindDir(rageArchiveWrapper.Root, "miami_opt_layers", createMissing: false);
				IArchiveFile archiveFile3 = archiveDirectory2?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(dropContainer.Def.ContainerFile, StringComparison.OrdinalIgnoreCase));
				if (archiveFile3 != null)
				{
					try
					{
						archiveDirectory2.DeleteFile(archiveFile3);
					}
					catch
					{
					}
				}
			}
			else
			{
				IArchiveDirectory archiveDirectory3 = MiamiOptPackService.FindDir(rageArchiveWrapper.Root, "miami_opt_layers", createMissing: true);
				IArchiveBinaryFile archiveBinaryFile2 = (archiveDirectory3.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(putContainer.Def.ContainerFile, StringComparison.OrdinalIgnoreCase)) as IArchiveBinaryFile) ?? archiveDirectory3.CreateBinaryFile();
				archiveBinaryFile2.Name = putContainer.Def.ContainerFile;
				using (FileStream stream = File.OpenRead(putContainer.Path))
				{
					archiveBinaryFile2.Import(stream);
				}
				archiveBinaryFile2.IsCompressed = false;
				archiveBinaryFile2.IsEncrypted = false;
				archiveBinaryFile2.UncompressedSize = (uint)new FileInfo(putContainer.Path).Length;
			}
		}
		rageArchiveWrapper.Flush();
	}

	private static (IArchiveDirectory? Dir, IArchiveFile? File) Locate(IArchiveDirectory root, string path)
	{
		string[] parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = root;
		string[] subArray = parts[..^1];
		foreach (string part in subArray)
		{
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 == null)
			{
				return (Dir: null, File: null);
			}
			archiveDirectory = archiveDirectory2;
		}
		return (Dir: archiveDirectory, File: archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)));
	}

	public static Snapshot Read(string updateRpfPath)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		if (!File.Exists(updateRpfPath))
		{
			return new Snapshot(hashSet, dictionary);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
		IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile != null)
		{
			HashSet<string> hashSet2 = XDocument.Parse(MiamiOptPackService.DecodeText(MiamiOptPackService.ReadEntryDecoded(archiveFile))).Root?.Element("dataFiles")?.Elements("Item").Select((XElement it) => (it.Element("filename")?.Value ?? "").Trim()).Where((string v) => v.Contains("/miami_opt_layers/", StringComparison.OrdinalIgnoreCase))
				.Select((string v) =>
				{
					int num2 = v.LastIndexOf('/') + 1;
					return v.Substring(num2, v.Length - num2);
				})
				.ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>();
			IArchiveFile[] array = MiamiOptPackService.FindDir(rageArchiveWrapper.Root, "miami_opt_layers", createMissing: false)?.GetFiles() ?? Array.Empty<IArchiveFile>();
			foreach (IArchiveFile archiveFile2 in array)
			{
				if (hashSet2.Contains(archiveFile2.Name))
				{
					hashSet.Add(archiveFile2.Name);
				}
			}
		}
		foreach (OptLayerDef item2 in OptLayerCatalog.All.Where((OptLayerDef d) => d.Kind == OptLayerKind.Entry))
		{
			if (!dictionary.ContainsKey(item2.EntryPath))
			{
				IArchiveFile item = Locate(rageArchiveWrapper.Root, item2.EntryPath).File;
				byte[] array2 = ((item == null) ? null : OptLayerGameFiles.Decode(item));
				dictionary[item2.EntryPath] = ((array2 == null) ? null : Sha(array2));
			}
		}
		return new Snapshot(hashSet, dictionary);
	}

	public static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}
}
