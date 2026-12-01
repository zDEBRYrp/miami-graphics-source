using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using MiamiGraphics.Core.Services.Vegetation.Formats;

namespace MiamiGraphics.Core.Services.Vegetation.Dlc;

public static class Rpf7Writer
{
	private sealed class Node
	{
		public string Name = "";

		public Node? Parent;

		public readonly SortedDictionary<string, Node> Dirs = new SortedDictionary<string, Node>(StringComparer.Ordinal);

		public readonly SortedDictionary<string, Item> Files = new SortedDictionary<string, Item>(StringComparer.Ordinal);
	}

	private sealed class Item
	{
		public string Name = "";

		public Rpf7Entry Entry;

		public bool Resource;

		public uint SystemFlags;

		public uint GraphicsFlags;

		public long Offset;

		public Item? SameAs;
	}

	public const uint Ident = 1380992567u;

	public const uint EncryptionOpen = 1313165391u;

	private const int Block = 512;

	private const int CopyChunk = 1048576;

	private const long MaxBlocks = 8388608L;

	public const int ReadAhead = 4096;

	public static Rpf7WriteResult Write(string outputPath, IReadOnlyList<Rpf7Entry> entries, IProgress<long>? bytesDone = null, CancellationToken ct = default(CancellationToken), bool shareIdentical = false)
	{
		if (entries == null)
		{
			throw new ArgumentNullException("entries");
		}
		Node node = new Node();
		foreach (Rpf7Entry entry in entries)
		{
			Insert(node, entry);
		}
		List<object> list = new List<object> { node };
		Dictionary<Node, (int, int)> dictionary = new Dictionary<Node, (int, int)>();
		Queue<Node> queue = new Queue<Node>();
		queue.Enqueue(node);
		while (queue.Count > 0)
		{
			Node node2 = queue.Dequeue();
			List<object> list2 = node2.Dirs.Values.Cast<object>().Concat(node2.Files.Values).OrderBy(NameOf, StringComparer.Ordinal)
				.ToList();
			dictionary[node2] = (list.Count, list2.Count);
			list.AddRange(list2);
			foreach (object item6 in list2)
			{
				if (item6 is Node item)
				{
					queue.Enqueue(item);
				}
			}
		}
		MemoryStream memoryStream = new MemoryStream();
		Dictionary<string, int> dictionary2 = new Dictionary<string, int>(StringComparer.Ordinal) { [""] = 0 };
		memoryStream.WriteByte(0);
		foreach (object item7 in list.Skip(1))
		{
			string text = NameOf(item7);
			if (!dictionary2.ContainsKey(text))
			{
				dictionary2[text] = (int)memoryStream.Length;
				byte[] bytes = Encoding.Latin1.GetBytes(text);
				memoryStream.Write(bytes, 0, bytes.Length);
				memoryStream.WriteByte(0);
			}
		}
		long length = memoryStream.Length;
		if (dictionary2.Values.Max() > 65535)
		{
			throw new InvalidOperationException($"RPF7: таблица имён {length} байт, смещение имени не влезает в 16 бит.");
		}
		int num = 16 - (int)(length % 16);
		memoryStream.Write(new byte[num], 0, num);
		byte[] array = memoryStream.ToArray();
		long num2 = Align(16 + 16L * (long)list.Count + array.Length);
		long num3 = num2 / 512;
		Span<byte> span = stackalloc byte[16];
		Dictionary<string, Item> dictionary3 = (shareIdentical ? new Dictionary<string, Item>(StringComparer.Ordinal) : null);
		foreach (object item8 in list)
		{
			if (!(item8 is Item item2))
			{
				continue;
			}
			if (dictionary3 != null)
			{
				byte[] bytes2 = item2.Entry.Bytes;
				if (bytes2 != null)
				{
					string key = Convert.ToHexString(SHA256.HashData(bytes2));
					if (dictionary3.TryGetValue(key, out var value) && value.Entry.Bytes.AsSpan().SequenceEqual(bytes2))
					{
						item2.SameAs = value;
						item2.Resource = value.Resource;
						item2.SystemFlags = value.SystemFlags;
						item2.GraphicsFlags = value.GraphicsFlags;
						item2.Offset = value.Offset;
						continue;
					}
					dictionary3[key] = item2;
				}
			}
			ReadHead(item2.Entry, span);
			if (item2.Entry.Size >= 16 && Rsc7Resource.IsRsc7(span))
			{
				item2.Resource = true;
				item2.SystemFlags = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(8));
				item2.GraphicsFlags = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(12));
			}
			else if (item2.Entry.Size > uint.MaxValue)
			{
				throw new InvalidOperationException("RPF7: " + item2.Entry.ArchivePath + " больше 4 ГБ.");
			}
			item2.Offset = num3;
			num3 += (item2.Entry.Size + 512 - 1) / 512;
			if (item2.Offset >= 8388608 || num3 > 8388608)
			{
				throw new InvalidOperationException("RPF7: архив больше 4 ГиБ, смещения не влезают в оглавление.");
			}
		}
		long num4 = (from i in list.OfType<Item>()
			select i.Offset * 512).DefaultIfEmpty(num2).Max();
		long num5 = Math.Max(Math.Max(num2, num3 * 512), num4 + 4096);
		byte[] array2 = new byte[16 * list.Count];
		for (int num6 = 0; num6 < list.Count; num6++)
		{
			Span<byte> destination = array2.AsSpan(num6 * 16, 16);
			object obj = list[num6];
			if (!(obj is Node node3))
			{
				if (obj is Item item3)
				{
					if (item3.Resource)
					{
						uint num7 = (uint)((item3.Entry.Size >= 16777215) ? 16777215u : item3.Entry.Size);
						BinaryPrimitives.WriteUInt16LittleEndian(destination, (ushort)dictionary2[item3.Name]);
						destination[2] = (byte)num7;
						destination[3] = (byte)(num7 >> 8);
						destination[4] = (byte)(num7 >> 16);
						destination[5] = (byte)item3.Offset;
						destination[6] = (byte)(item3.Offset >> 8);
						destination[7] = (byte)(((item3.Offset >> 16) & 0x7F) | 0x80);
						BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(8), item3.SystemFlags);
						BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(12), item3.GraphicsFlags);
					}
					else
					{
						Item item4 = item3;
						BinaryPrimitives.WriteUInt16LittleEndian(destination, (ushort)dictionary2[item4.Name]);
						destination[2] = 0;
						destination[3] = 0;
						destination[4] = 0;
						destination[5] = (byte)item4.Offset;
						destination[6] = (byte)(item4.Offset >> 8);
						destination[7] = (byte)((item4.Offset >> 16) & 0x7F);
						BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(8), (uint)item4.Entry.Size);
						BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(12), 0u);
					}
				}
			}
			else
			{
				var (value2, value3) = dictionary[node3];
				BinaryPrimitives.WriteUInt32LittleEndian(destination, (uint)dictionary2[node3.Name]);
				BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(4), 2147483392u);
				BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(8), (uint)value2);
				BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(12), (uint)value3);
			}
		}
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath)));
		Dictionary<string, string> dictionary4 = new Dictionary<string, string>(StringComparer.Ordinal);
		byte[] array3 = ArrayPool<byte>.Shared.Rent(1048576);
		try
		{
			using FileStream fileStream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536);
			byte[] array4 = new byte[16];
			BinaryPrimitives.WriteUInt32LittleEndian(array4, 1380992567u);
			BinaryPrimitives.WriteUInt32LittleEndian(array4.AsSpan(4), (uint)list.Count);
			BinaryPrimitives.WriteUInt32LittleEndian(array4.AsSpan(8), (uint)array.Length);
			BinaryPrimitives.WriteUInt32LittleEndian(array4.AsSpan(12), 1313165391u);
			fileStream.Write(array4);
			fileStream.Write(array2);
			fileStream.Write(array);
			WriteZeros(fileStream, num2 - fileStream.Position);
			long num8 = 0L;
			foreach (object item9 in list)
			{
				if (!(item9 is Item item5))
				{
					continue;
				}
				ct.ThrowIfCancellationRequested();
				if (item5.SameAs != null)
				{
					dictionary4[item5.Entry.ArchivePath.ToLowerInvariant()] = dictionary4[item5.SameAs.Entry.ArchivePath.ToLowerInvariant()];
					continue;
				}
				if (fileStream.Position != item5.Offset * 512)
				{
					throw new InvalidOperationException("RPF7: сбилось смещение записи.");
				}
				using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
				using (Stream stream = OpenSource(item5.Entry))
				{
					long num9 = item5.Entry.Size;
					bool flag = true;
					while (num9 > 0)
					{
						ct.ThrowIfCancellationRequested();
						int num10 = (int)Math.Min(1048576L, num9);
						int num11 = ReadFully(stream, array3, num10);
						if (num11 != num10)
						{
							throw new IOException($"{item5.Entry.ArchivePath}: файл короче заявленного ({item5.Entry.Size} байт).");
						}
						incrementalHash.AppendData(array3, 0, num11);
						if (flag && item5.Resource && item5.Entry.Size >= 16777215)
						{
							uint num12 = (uint)item5.Entry.Size;
							array3[7] = (byte)num12;
							array3[14] = (byte)(num12 >> 8);
							array3[5] = (byte)(num12 >> 16);
							array3[2] = (byte)(num12 >> 24);
						}
						flag = false;
						fileStream.Write(array3, 0, num11);
						num9 -= num11;
						num8 += num11;
						bytesDone?.Report(num8);
					}
					if (stream.ReadByte() >= 0)
					{
						throw new IOException($"{item5.Entry.ArchivePath}: файл длиннее заявленного ({item5.Entry.Size} байт).");
					}
				}
				string text2 = Convert.ToHexString(incrementalHash.GetHashAndReset()).ToLowerInvariant();
				if (item5.Entry.ExpectSha256 != null && !string.Equals(text2, item5.Entry.ExpectSha256, StringComparison.OrdinalIgnoreCase))
				{
					throw new InvalidDataException(item5.Entry.ArchivePath + ": sha256 не совпал (файл изменился после сборки).");
				}
				dictionary4[item5.Entry.ArchivePath.ToLowerInvariant()] = text2;
				WriteZeros(fileStream, Align(fileStream.Position) - fileStream.Position);
			}
			WriteZeros(fileStream, num5 - fileStream.Position);
			fileStream.Flush(flushToDisk: true);
		}
		catch
		{
			try
			{
				File.Delete(outputPath);
			}
			catch
			{
			}
			throw;
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(array3);
		}
		return new Rpf7WriteResult(num5, list.Count, dictionary4);
	}

	private static string NameOf(object o)
	{
		if (!(o is Node node))
		{
			return ((Item)o).Name;
		}
		return node.Name;
	}

	private static void Insert(Node root, Rpf7Entry e)
	{
		string[] array = e.ArchivePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			throw new ArgumentException("RPF7: пустой путь записи.");
		}
		Node node = root;
		for (int i = 0; i < array.Length - 1; i++)
		{
			string text = CheckName(array[i]);
			if (node.Files.ContainsKey(text))
			{
				throw new ArgumentException("RPF7: " + text + " - и файл, и папка.");
			}
			if (!node.Dirs.TryGetValue(text, out Node value))
			{
				SortedDictionary<string, Node> dirs = node.Dirs;
				Node node2 = new Node
				{
					Name = text,
					Parent = node
				};
				value = node2;
				dirs[text] = node2;
			}
			node = value;
		}
		string text2 = CheckName(array[^1]);
		if (node.Files.ContainsKey(text2) || node.Dirs.ContainsKey(text2))
		{
			throw new ArgumentException("RPF7: запись " + e.ArchivePath + " повторяется.");
		}
		node.Files[text2] = new Item
		{
			Name = text2,
			Entry = e
		};
	}

	private static string CheckName(string name)
	{
		string text = string.Create(name.Length, name, (Span<char> dst, string src) =>
		{
			for (int i = 0; i < src.Length; i++)
			{
				ref char reference = ref dst[i];
				char c2 = src[i];
				reference = ((c2 >= 'A' && c2 <= 'Z') ? ((char)(src[i] + 32)) : src[i]);
			}
		});
		string text2 = text;
		foreach (char c in text2)
		{
			if (c < ' ' || c > 'ÿ')
			{
				throw new ArgumentException("RPF7: имя «" + name + "» не однобайтное.");
			}
		}
		return text;
	}

	private static void ReadHead(Rpf7Entry e, Span<byte> head)
	{
		head.Clear();
		if (e.Bytes != null)
		{
			e.Bytes.AsSpan(0, Math.Min(16, e.Bytes.Length)).CopyTo(head);
			return;
		}
		using Stream stream = e.OpenRead();
		long length = stream.Length;
		if (length != e.Size)
		{
			throw new IOException($"{e.ArchivePath}: на диске {length} байт, заявлено {e.Size}.");
		}
		stream.ReadAtLeast(head, (int)Math.Min(16L, length), throwOnEndOfStream: false);
	}

	private static Stream OpenSource(Rpf7Entry e)
	{
		return e.OpenRead();
	}

	private static int ReadFully(Stream s, byte[] buf, int count)
	{
		int i;
		int num;
		for (i = 0; i < count; i += num)
		{
			num = s.Read(buf, i, count - i);
			if (num <= 0)
			{
				break;
			}
		}
		return i;
	}

	private static long Align(long v)
	{
		return (v + 512 - 1) / 512 * 512;
	}

	private static void WriteZeros(Stream s, long count)
	{
		if (count > 0)
		{
			Span<byte> span = stackalloc byte[512];
			span.Clear();
			while (count > 0)
			{
				int num = (int)Math.Min(512L, count);
				s.Write(span.Slice(0, num));
				count -= num;
			}
		}
	}
}
