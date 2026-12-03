using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using CodeWalker.GameFiles;
using Microsoft.Win32.SafeHandles;

namespace MiamiGraphics.Core.Services.Vegetation.Index;

public static class RpfReader
{
	public const uint Magic = 1380992567u;

	private const uint EncNone = 0u;

	private const uint EncOpen = 1313165391u;

	private const uint EncAes = 268435449u;

	public static SafeFileHandle Open(string disk)
	{
		return File.OpenHandle(disk, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.None, 0L);
	}

	public static RpfToc ReadRoot(SafeFileHandle handle, string disk)
	{
		return ReadToc(handle, Path.GetFileName(disk), 0L, RandomAccess.GetLength(handle));
	}

	public static RpfToc ReadNested(SafeFileHandle handle, RpfItem archive)
	{
		return ReadToc(handle, archive.Name, archive.At, archive.Size);
	}

	public static RpfToc ReadToc(SafeFileHandle handle, string name, long start, long length)
	{
		Span<byte> span = stackalloc byte[16];
		if (RandomAccess.Read(handle, span, start) != 16)
		{
			throw new InvalidDataException(name + ": архив обрезан.");
		}
		if (BinaryPrimitives.ReadUInt32LittleEndian(span) != 1380992567)
		{
			throw new InvalidDataException(name + ": не RPF7.");
		}
		ref Span<byte> reference = ref span;
		uint num = BinaryPrimitives.ReadUInt32LittleEndian(reference.Slice(4, reference.Length - 4));
		reference = ref span;
		uint num2 = BinaryPrimitives.ReadUInt32LittleEndian(reference.Slice(8, reference.Length - 8));
		reference = ref span;
		uint num3 = BinaryPrimitives.ReadUInt32LittleEndian(reference.Slice(12, reference.Length - 12));
		if (num == 0 || num > 2000000 || num2 > 67108864)
		{
			throw new InvalidDataException($"{name}: оглавление не то ({num} записей).");
		}
		byte[] array = new byte[num * 16];
		byte[] names = new byte[num2];
		if (RandomAccess.Read(handle, array, start + 16) != array.Length || RandomAccess.Read(handle, names, start + 16 + array.Length) != names.Length)
		{
			throw new InvalidDataException(name + ": оглавление обрезано.");
		}
		bool aes = false;
		switch (num3)
		{
		case 268435449u:
			array = GTACrypto.DecryptAES(array);
			names = GTACrypto.DecryptAES(names);
			aes = true;
			break;
		default:
			array = GTACrypto.DecryptNG(array, name, (uint)length);
			names = GTACrypto.DecryptNG(names, name, (uint)length);
			break;
		case 0u:
		case 1313165391u:
			break;
		}
		(uint, int, uint, uint, uint, uint)[] array2 = new (uint, int, uint, uint, uint, uint)[num];
		List<RpfItem> list = new List<RpfItem>((int)num);
		for (int i = 0; i < num; i++)
		{
			Span<byte> span2 = array.AsSpan(i * 16, 16);
			reference = ref span2;
			uint num4 = BinaryPrimitives.ReadUInt32LittleEndian(reference.Slice(4, reference.Length - 4));
			if (num4 == 2147483392)
			{
				int num5 = i;
				uint item = BinaryPrimitives.ReadUInt32LittleEndian(span2);
				reference = ref span2;
				uint item2 = BinaryPrimitives.ReadUInt32LittleEndian(reference.Slice(8, reference.Length - 8));
				reference = ref span2;
				array2[num5] = (item, 0, item2, BinaryPrimitives.ReadUInt32LittleEndian(reference.Slice(12, reference.Length - 12)), 0u, 0u);
			}
			else if ((num4 & 0x80000000u) == 0)
			{
				ulong num6 = BinaryPrimitives.ReadUInt64LittleEndian(span2);
				int num7 = i;
				uint item3 = (uint)(num6 & 0xFFFF);
				uint item4 = (uint)((num6 >> 16) & 0xFFFFFF);
				uint item5 = (uint)((num6 >> 40) & 0xFFFFFF);
				reference = ref span2;
				uint item6 = BinaryPrimitives.ReadUInt32LittleEndian(reference.Slice(8, reference.Length - 8));
				reference = ref span2;
				array2[num7] = (item3, 1, item4, item5, item6, BinaryPrimitives.ReadUInt32LittleEndian(reference.Slice(12, reference.Length - 12)));
			}
			else
			{
				uint item7 = (uint)(span2[2] | (span2[3] << 8) | (span2[4] << 16));
				uint item8 = (uint)((span2[5] | (span2[6] << 8) | (span2[7] << 16)) & 0x7FFFFF);
				int num8 = i;
				ushort item9 = BinaryPrimitives.ReadUInt16LittleEndian(span2);
				reference = ref span2;
				uint item10 = BinaryPrimitives.ReadUInt32LittleEndian(reference.Slice(8, reference.Length - 8));
				reference = ref span2;
				array2[num8] = (item9, 2, item7, item8, item10, BinaryPrimitives.ReadUInt32LittleEndian(reference.Slice(12, reference.Length - 12)));
			}
		}
		if (array2[0].Item2 != 0)
		{
			throw new InvalidDataException(name + ": первая запись не папка.");
		}
		Stack<(int, string)> stack = new Stack<(int, string)>();
		stack.Push((0, ""));
		HashSet<int> hashSet = new HashSet<int> { 0 };
		Span<byte> buffer = stackalloc byte[16];
		while (stack.Count > 0)
		{
			(int, string) tuple = stack.Pop();
			int item11 = tuple.Item1;
			string item12 = tuple.Item2;
			uint item13 = array2[item11].Item3;
			uint item14 = array2[item11].Item4;
			if (item13 > num || item13 + item14 > num)
			{
				throw new InvalidDataException(name + ": папка за краем оглавления.");
			}
			for (uint num9 = item13; num9 < item13 + item14; num9++)
			{
				if (!hashSet.Add((int)num9))
				{
					continue;
				}
				(uint, int, uint, uint, uint, uint) tuple2 = array2[num9];
				string text = NameAt(tuple2.Item1);
				string text2 = ((item12.Length == 0) ? text.ToLowerInvariant() : (item12 + "/" + text.ToLowerInvariant()));
				if (tuple2.Item2 == 0)
				{
					stack.Push(((int)num9, text2));
					continue;
				}
				long num10 = start + (long)tuple2.Item4 * 512L;
				if (tuple2.Item2 == 1)
				{
					uint item15 = tuple2.Item3;
					uint item16 = tuple2.Item5;
					long size = ((item15 == 0) ? item16 : item15);
					list.Add(new RpfItem(text2, text, Resource: false, num10, size, 0u, 0u, item16, tuple2.Item6 == 1)
					{
						Compressed = (item15 != 0)
					});
					continue;
				}
				long num11 = tuple2.Item3;
				if (tuple2.Item3 == 16777215)
				{
					if (RandomAccess.Read(handle, buffer, num10) != 16)
					{
						throw new InvalidDataException(name + ": " + text + " обрезан.");
					}
					num11 = (uint)(buffer[7] | (buffer[14] << 8) | (buffer[5] << 16) | (buffer[2] << 24));
				}
				else if (num11 == 0L)
				{
					num11 = RpfResourceFileEntry.GetSizeFromFlags(tuple2.Item5) + RpfResourceFileEntry.GetSizeFromFlags(tuple2.Item6);
				}
				list.Add(new RpfItem(text2, text, Resource: true, num10, num11, tuple2.Item5, tuple2.Item6, 0u, text.EndsWith(".ysc", StringComparison.OrdinalIgnoreCase)));
			}
		}
		return new RpfToc
		{
			Name = name,
			Start = start,
			Length = length,
			Aes = aes,
			Items = list
		};
		string NameAt(uint offset)
		{
			if (offset >= names.Length)
			{
				return "";
			}
			int num12 = Array.IndexOf(names, (byte)0, (int)offset);
			if (num12 < 0)
			{
				num12 = names.Length;
			}
			return Encoding.ASCII.GetString(names, (int)offset, Math.Min(256, num12 - (int)offset));
		}
	}

	public static byte[] Read(SafeFileHandle handle, RpfToc owner, RpfItem item)
	{
		if (item.Size <= 0 || item.Size > int.MaxValue)
		{
			throw new InvalidDataException($"{item.Name}: длина {item.Size}.");
		}
		byte[] array = new byte[item.Size];
		if (RandomAccess.Read(handle, array, item.At) != array.Length)
		{
			throw new InvalidDataException(item.Name + ": запись обрезана.");
		}
		if (item.Resource)
		{
			return FixResourceHeader(array, item.SystemFlags, item.GraphicsFlags);
		}
		if (item.Encrypted)
		{
			array = (owner.Aes ? GTACrypto.DecryptAES(array) : GTACrypto.DecryptNG(array, item.Name, item.Uncompressed));
		}
		if (!item.Compressed)
		{
			return array;
		}
		using DeflateStream deflateStream = new DeflateStream(new MemoryStream(array), CompressionMode.Decompress);
		using MemoryStream memoryStream = new MemoryStream((int)Math.Max(1024u, item.Uncompressed));
		deflateStream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}

	public static byte[] FixResourceHeader(byte[] bytes, uint systemFlags, uint graphicsFlags)
	{
		if (bytes.Length < 16)
		{
			throw new InvalidDataException("Ресурс короче заголовка.");
		}
		uint value = (((systemFlags >> 28) & 0xF) << 4) | ((graphicsFlags >> 28) & 0xF);
		BinaryPrimitives.WriteUInt32LittleEndian(bytes, 927159122u);
		BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), value);
		BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), systemFlags);
		BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), graphicsFlags);
		return bytes;
	}

	public static string? ReadText(SafeFileHandle handle, RpfToc owner, string path)
	{
		RpfItem rpfItem = owner.Find(path);
		if (rpfItem == null || rpfItem.Resource)
		{
			return null;
		}
		byte[] bytes = Read(handle, owner, rpfItem);
		return Encoding.UTF8.GetString(bytes).TrimStart('\ufeff');
	}
}
