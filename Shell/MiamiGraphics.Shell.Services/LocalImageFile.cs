using System;
using System.Buffers.Binary;
using System.IO;

namespace MiamiGraphics.Shell.Services;

internal static class LocalImageFile
{
	public const int HeaderBytes = 32;

	public const long MaxImageBytes = 33554432L;

	public const long MaxPreviewBytes = 8000000L;

	public static bool IsPlainLocalPath(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return false;
		}
		if (path.StartsWith("\\\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal) || path.StartsWith("\\/", StringComparison.Ordinal) || path.StartsWith("/\\", StringComparison.Ordinal))
		{
			return false;
		}
		if (!Path.IsPathFullyQualified(path))
		{
			return false;
		}
		string pathRoot = Path.GetPathRoot(path);
		if (pathRoot != null && pathRoot.Length == 3 && char.IsAsciiLetter(pathRoot[0]))
		{
			return pathRoot[1] == ':';
		}
		return false;
	}

	public static string? SniffMime(ReadOnlySpan<byte> b, long fileLength = -1L)
	{
		if (b.Length >= 16 && b[0] == 137 && b[1] == 80 && b[2] == 78 && b[3] == 71 && b[4] == 13 && b[5] == 10 && b[6] == 26 && b[7] == 10 && b[12] == 73 && b[13] == 72 && b[14] == 68 && b[15] == 82)
		{
			return "image/png";
		}
		if (b.Length >= 4 && b[0] == byte.MaxValue && b[1] == 216 && b[2] == byte.MaxValue && b[3] != 0)
		{
			return "image/jpeg";
		}
		if (b.Length >= 6 && b[0] == 71 && b[1] == 73 && b[2] == 70 && b[3] == 56 && (b[4] == 55 || b[4] == 57) && b[5] == 97)
		{
			return "image/gif";
		}
		if (b.Length >= 16 && b[0] == 82 && b[1] == 73 && b[2] == 70 && b[3] == 70 && b[8] == 87 && b[9] == 69 && b[10] == 66 && b[11] == 80 && b[12] == 86 && b[13] == 80 && b[14] == 56 && (b[15] == 32 || b[15] == 76 || b[15] == 88))
		{
			long num = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(4, 4));
			if (fileLength < 0 || (num >= 12 && num + 8 <= fileLength + 1))
			{
				return "image/webp";
			}
			return null;
		}
		if (b.Length >= 18 && b[0] == 66 && b[1] == 77)
		{
			long num2 = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(2, 4));
			long num3 = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(10, 4));
			long num4 = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(14, 4));
			bool flag;
			switch (num4)
			{
			case 12L:
			case 40L:
			case 52L:
			case 56L:
			case 64L:
			case 108L:
			case 124L:
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				return null;
			}
			if (num3 < 14 + num4)
			{
				return null;
			}
			if (fileLength >= 0)
			{
				if (num2 != 0L && (num2 < num3 || num2 > fileLength))
				{
					return null;
				}
				if (num3 >= fileLength)
				{
					return null;
				}
			}
			return "image/bmp";
		}
		return null;
	}

	public static bool IsLocalImage(string? path)
	{
		if (!IsPlainLocalPath(path) || !File.Exists(path))
		{
			return false;
		}
		try
		{
			Span<byte> buffer = stackalloc byte[32];
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			long length = fileStream.Length;
			if (length < 16 || length > 33554432)
			{
				return false;
			}
			return SniffMime(buffer[..fileStream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false)], length) != null;
		}
		catch
		{
			return false;
		}
	}
}
