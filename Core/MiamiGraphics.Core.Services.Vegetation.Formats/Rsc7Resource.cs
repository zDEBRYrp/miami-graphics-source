using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Vegetation.Formats;

public sealed class Rsc7Resource
{
	public const uint Magic = 927159122u;

	public const int HeaderBytes = 16;

	public const ulong SystemBase = 1342177280uL;

	public const ulong GraphicsBase = 1610612736uL;

	private readonly byte[] _header;

	public byte[] Header => (byte[])_header.Clone();

	public int Version { get; }

	public uint SystemFlags { get; }

	public uint GraphicsFlags { get; }

	public int SystemSize { get; }

	public int GraphicsSize { get; }

	public byte[] Data { get; }

	private Rsc7Resource(byte[] header, byte[] data)
	{
		_header = header;
		Version = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
		SystemFlags = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8));
		GraphicsFlags = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(12));
		SystemSize = RpfResourceFileEntry.GetSizeFromFlags(SystemFlags);
		GraphicsSize = RpfResourceFileEntry.GetSizeFromFlags(GraphicsFlags);
		Data = data;
	}

	public static bool IsRsc7(ReadOnlySpan<byte> bytes)
	{
		if (bytes.Length >= 16)
		{
			return BinaryPrimitives.ReadUInt32LittleEndian(bytes) == 927159122;
		}
		return false;
	}

	public static Rsc7Resource Open(byte[] rsc7)
	{
		if (rsc7 == null)
		{
			throw new ArgumentNullException("rsc7");
		}
		if (!IsRsc7(rsc7))
		{
			throw new InvalidDataException("Не ресурс RSC7: нет заголовка.");
		}
		byte[] array = rsc7.AsSpan(0, 16).ToArray();
		uint flags = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(8));
		uint flags2 = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(12));
		long num = (long)RpfResourceFileEntry.GetSizeFromFlags(flags) + (long)RpfResourceFileEntry.GetSizeFromFlags(flags2);
		if (num < 0 || num > 536870912)
		{
			throw StreamLimits.TooLarge(536870912L);
		}
		byte[] array2 = Inflate(rsc7.AsSpan(16), num);
		if (array2.Length < num)
		{
			throw new InvalidDataException($"Ресурс RSC7 короче своих страниц: {array2.Length} из {num} байт.");
		}
		return new Rsc7Resource(array, array2);
	}

	public long Offset(ulong pointer)
	{
		if (pointer == 0L)
		{
			return -1L;
		}
		ulong num = pointer & 0xF0000000u;
		long num2;
		if (num == 1342177280 && pointer >> 32 == 0L)
		{
			num2 = (long)(pointer - 1342177280);
		}
		else
		{
			if (num != 1610612736 || pointer >> 32 != 0L)
			{
				return -1L;
			}
			num2 = (long)SystemSize + (long)(pointer - 1610612736);
		}
		if (num2 < 0 || num2 >= Data.Length)
		{
			return -1L;
		}
		return num2;
	}

	public RpfResourceFileEntry Entry(string name = "")
	{
		return new RpfResourceFileEntry
		{
			SystemFlags = SystemFlags,
			GraphicsFlags = GraphicsFlags,
			Name = name,
			NameLower = name.ToLowerInvariant()
		};
	}

	public byte[] Finish(int level = 6)
	{
		if (NativeCodecs.Deflate)
		{
			byte[] array = MgNative.TryDeflate(Data, Math.Clamp(level, 0, 12));
			if (array != null)
			{
				byte[] array2 = GC.AllocateUninitializedArray<byte>(16 + array.Length);
				Buffer.BlockCopy(_header, 0, array2, 0, 16);
				Buffer.BlockCopy(array, 0, array2, 16, array.Length);
				return array2;
			}
		}
		CompressionLevel compressionLevel = ((level <= 0) ? CompressionLevel.NoCompression : ((level <= 2) ? CompressionLevel.Fastest : ((level > 6) ? CompressionLevel.SmallestSize : CompressionLevel.Optimal)));
		using MemoryStream memoryStream = new MemoryStream(Math.Max(1024, Data.Length / 3));
		memoryStream.Write(_header, 0, 16);
		using (DeflateStream deflateStream = new DeflateStream(memoryStream, compressionLevel, leaveOpen: true))
		{
			deflateStream.Write(Data, 0, Data.Length);
		}
		return memoryStream.ToArray();
	}

	private static byte[] Inflate(ReadOnlySpan<byte> compressed, long expect)
	{
		if (NativeCodecs.Deflate && expect > 0 && expect <= 536870912)
		{
			byte[] array = GC.AllocateUninitializedArray<byte>((int)expect);
			try
			{
				if (MgNative.TryInflate(compressed, array))
				{
					return array;
				}
			}
			catch (InvalidDataException)
			{
			}
		}
		using MemoryStream stream = new MemoryStream(compressed.ToArray(), writable: false);
		using DeflateStream deflateStream = new DeflateStream(stream, CompressionMode.Decompress);
		if (expect > 0 && expect < int.MaxValue)
		{
			byte[] array2 = new byte[expect];
			int i;
			int num;
			for (i = 0; i < array2.Length; i += num)
			{
				num = deflateStream.Read(array2, i, array2.Length - i);
				if (num <= 0)
				{
					break;
				}
			}
			if (i == array2.Length)
			{
				MemoryStream memoryStream = new MemoryStream();
				StreamLimits.CopyToLimited(deflateStream, memoryStream, 536870912L - (long)array2.Length);
				if (memoryStream.Length == 0L)
				{
					return array2;
				}
				byte[] array3 = new byte[array2.Length + memoryStream.Length];
				Buffer.BlockCopy(array2, 0, array3, 0, array2.Length);
				memoryStream.Position = 0L;
				memoryStream.Read(array3, array2.Length, (int)memoryStream.Length);
				return array3;
			}
			Array.Resize(ref array2, i);
			return array2;
		}
		using MemoryStream memoryStream2 = new MemoryStream();
		StreamLimits.CopyToLimited(deflateStream, memoryStream2, 536870912L);
		return memoryStream2.ToArray();
	}
}
