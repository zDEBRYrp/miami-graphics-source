using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services.CoreRedux;

internal static class ShadowRpfSnapshot
{
	internal sealed class Node
	{
		public string Name = "";

		public byte[]? Bytes;

		public readonly List<Node> Kids = new List<Node>();

		public bool IsDir => Bytes == null;

		public int Count => 1 + Kids.Sum((Node k) => k.Count);

		public Node? Child(string name)
		{
			return Kids.FirstOrDefault((Node k) => k.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
		}

		public Node Dir(string name)
		{
			Node node = Child(name);
			if (node != null && node.IsDir)
			{
				return node;
			}
			node = new Node
			{
				Name = name
			};
			Kids.Add(node);
			return node;
		}

		public void File(string name, byte[] bytes)
		{
			Kids.RemoveAll((Node k) => !k.IsDir && k.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
			Kids.Add(new Node
			{
				Name = name,
				Bytes = bytes
			});
		}
	}

	internal static Node FromFiles(IEnumerable<KeyValuePair<string, byte[]?>> files)
	{
		Node node = new Node();
		foreach (var (text2, array2) in files)
		{
			if (array2 == null)
			{
				continue;
			}
			string[] array3 = (from p in text2.Split('/', '\\')
				where p.Length > 0
				select p).ToArray();
			if (array3.Length != 0)
			{
				Node node2 = node;
				string[] subArray = array3[..^1];
				foreach (string name in subArray)
				{
					node2 = node2.Dir(name);
				}
				node2.File(array3[^1], array2);
			}
		}
		return node;
	}

	internal static void ListInto(Node into, IArchiveDirectory dir)
	{
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			into.Dir(archiveDirectory.Name);
		}
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (into.Child(archiveFile.Name) == null)
			{
				into.Kids.Add(new Node
				{
					Name = archiveFile.Name,
					Bytes = Array.Empty<byte>()
				});
			}
		}
	}

	internal static string Write(string path, Node root)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Create(path);
		Fill(rageArchiveWrapper.Root, root);
		rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
		rageArchiveWrapper.Flush();
		return path;
	}

	private static void Fill(IArchiveDirectory dir, Node node)
	{
		foreach (Node kid in node.Kids)
		{
			if (kid.IsDir)
			{
				IArchiveDirectory archiveDirectory = dir.CreateDirectory();
				archiveDirectory.Name = kid.Name;
				Fill(archiveDirectory, kid);
				continue;
			}
			IArchiveBinaryFile archiveBinaryFile = dir.CreateBinaryFile();
			archiveBinaryFile.Name = kid.Name;
			archiveBinaryFile.Import(new MemoryStream(kid.Bytes));
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.UncompressedSize = (uint)kid.Bytes.Length;
		}
	}
}
