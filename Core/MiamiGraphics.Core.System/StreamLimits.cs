using System;
using System.Buffers;
using System.IO;
using System.Threading;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System.Disk;

namespace MiamiGraphics.Core.System;

public static class StreamLimits
{
	public const long MaxDecompressedBytes = 536870912L;

	public static long CopyToLimited(Stream src, Stream dst, long max)
	{
		return CopyToLimited(src, dst, max, null);
	}

	public static long CopyToLimited(Stream src, Stream dst, long max, DiskPacer? pacer, CancellationToken ct = default(CancellationToken))
	{
		if (src == null)
		{
			throw new ArgumentNullException("src");
		}
		if (dst == null)
		{
			throw new ArgumentNullException("dst");
		}
		byte[] array = ArrayPool<byte>.Shared.Rent(81920);
		try
		{
			long num = 0L;
			int num2;
			while ((num2 = src.Read(array, 0, array.Length)) > 0)
			{
				if (num + num2 > max)
				{
					throw TooLarge(max);
				}
				dst.Write(array, 0, num2);
				num += num2;
				pacer?.Pace(num2, ct);
			}
			return num;
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(array);
		}
	}

	public static InvalidDataException TooLarge(long max)
	{
		return new InvalidDataException(Loc.T("error.decompressedTooLarge", ("limitMb", Math.Max(1L, max / 1048576))));
	}
}
