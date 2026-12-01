using System.IO;
using RageLib.Archives;

namespace MiamiGraphics.Core.Services;

public static class RpfBinaryCopy
{
	public static IArchiveBinaryFile Write(IArchiveDirectory dest, string name, byte[] raw, bool encrypted, bool compressed, long uncompressedSize)
	{
		IArchiveBinaryFile archiveBinaryFile = dest.CreateBinaryFile();
		archiveBinaryFile.Name = name;
		archiveBinaryFile.Import(new MemoryStream(raw));
		archiveBinaryFile.IsEncrypted = encrypted;
		if (compressed)
		{
			archiveBinaryFile.IsCompressed = true;
		}
		archiveBinaryFile.UncompressedSize = uncompressedSize;
		return archiveBinaryFile;
	}

	public static IArchiveBinaryFile Copy(IArchiveBinaryFile src, IArchiveDirectory dest, byte[]? raw = null)
	{
		if (raw == null)
		{
			using MemoryStream memoryStream = new MemoryStream();
			src.Export(memoryStream);
			raw = memoryStream.ToArray();
		}
		return Write(dest, src.Name, raw, src.IsEncrypted, src.IsCompressed, src.UncompressedSize);
	}
}
