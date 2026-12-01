using System.IO;

namespace MiamiGraphics.Core.Services.Vegetation.Dlc;

public sealed class Rpf7Entry
{
	public string ArchivePath { get; }

	public string? SourcePath { get; }

	public long SourceOffset { get; }

	public byte[]? Bytes { get; }

	public long Size { get; }

	public string? ExpectSha256 { get; }

	private Rpf7Entry(string archivePath, string? source, long offset, byte[]? bytes, long size, string? sha)
	{
		ArchivePath = archivePath.Replace('\\', '/').Trim('/');
		SourcePath = source;
		SourceOffset = offset;
		Bytes = bytes;
		Size = size;
		ExpectSha256 = sha;
	}

	public static Rpf7Entry FromFile(string archivePath, string sourcePath, string? sha256 = null)
	{
		return new Rpf7Entry(archivePath, sourcePath, -1L, null, new FileInfo(sourcePath).Length, sha256);
	}

	public static Rpf7Entry FromFileRange(string archivePath, string sourcePath, long offset, long size)
	{
		return new Rpf7Entry(archivePath, sourcePath, offset, null, size, null);
	}

	public static Rpf7Entry FromBytes(string archivePath, byte[] bytes)
	{
		return new Rpf7Entry(archivePath, null, -1L, bytes, bytes.Length, null);
	}

	public Stream OpenRead()
	{
		if (Bytes != null)
		{
			return new MemoryStream(Bytes, writable: false);
		}
		FileStream fileStream = new FileStream(SourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536);
		if (SourceOffset < 0)
		{
			return fileStream;
		}
		if (fileStream.Length < SourceOffset + Size)
		{
			fileStream.Dispose();
			throw new IOException($"{ArchivePath}: в {SourcePath} нет {Size} байт с {SourceOffset}.");
		}
		return new WindowStream(fileStream, SourceOffset, Size);
	}
}
