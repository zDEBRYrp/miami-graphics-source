using System;
using System.Collections.Generic;
using System.IO;
using MiamiGraphics.Core.Services.Vegetation.Dlc;

namespace MiamiGraphics.Core.Services.OwnDlc;

public sealed record OwnDlcPart(string File, byte[] Sealed, IReadOnlyList<string> Ytyps, string? SealedPath = null, long SealedOffset = 0L, long SealedLength = -1L)
{
	public bool IsRange
	{
		get
		{
			if (SealedPath != null)
			{
				return SealedLength >= 0;
			}
			return false;
		}
	}

	public long Length
	{
		get
		{
			if (!IsRange)
			{
				if (SealedPath == null)
				{
					return Sealed?.Length ?? 0;
				}
				return new FileInfo(SealedPath).Length;
			}
			return SealedLength;
		}
	}

	public static OwnDlcPart FromFile(string file, string sealedPath, IReadOnlyList<string> ytyps)
	{
		return new OwnDlcPart(file, Array.Empty<byte>(), ytyps, sealedPath, 0L, -1L);
	}

	public static OwnDlcPart InFile(string file, string path, long offset, long length, IReadOnlyList<string> ytyps)
	{
		return new OwnDlcPart(file, Array.Empty<byte>(), ytyps, path, offset, length);
	}

	public Rpf7Entry Entry(string archivePath)
	{
		if (!IsRange)
		{
			if (SealedPath == null)
			{
				return Rpf7Entry.FromBytes(archivePath, Sealed);
			}
			return Rpf7Entry.FromFile(archivePath, SealedPath);
		}
		return Rpf7Entry.FromFileRange(archivePath, SealedPath, SealedOffset, SealedLength);
	}
}
