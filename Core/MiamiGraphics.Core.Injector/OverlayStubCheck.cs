using System;
using System.IO;
using System.IO.Compression;

namespace MiamiGraphics.Core.Injector;

public static class OverlayStubCheck
{
	public const int MaxStubContainerSize = 4096;

	public static bool IsBrokenOverlayStub(string fileName, ReadOnlySpan<byte> container)
	{
		if (fileName.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
		{
			return IsBrokenOverlayStub(container);
		}
		return false;
	}

	public static bool IsBrokenOverlayStub(ReadOnlySpan<byte> container)
	{
		if (container.Length < 48 || container.Length > 4096)
		{
			return false;
		}
		if (container[0] != 82 || container[1] != 83 || container[2] != 67 || container[3] != 55)
		{
			return false;
		}
		if (BitConverter.ToInt32(container.Slice(4, 4)) != 165)
		{
			return false;
		}
		try
		{
			using MemoryStream stream = new MemoryStream(container.Slice(16).ToArray());
			using DeflateStream deflateStream = new DeflateStream(stream, CompressionMode.Decompress);
			Span<byte> span = stackalloc byte[32];
			int i;
			int num2;
			for (i = 0; i < span.Length; i += num2)
			{
				int num = i;
				num2 = deflateStream.Read(span.Slice(num, span.Length - num));
				if (num2 <= 0)
				{
					break;
				}
			}
			if (i < 32)
			{
				return false;
			}
			ulong num3 = BitConverter.ToUInt64(span.Slice(16, 8));
			ulong num4 = BitConverter.ToUInt64(span.Slice(24, 8));
			return num3 == 0L || num4 == 0;
		}
		catch
		{
			return false;
		}
	}
}
