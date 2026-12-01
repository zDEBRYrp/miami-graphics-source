using System;
using System.IO;
using System.IO.Compression;
using RageLib.Archives;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Parser;

public static class RpfRealBytes
{
	public static byte[] Get(IArchiveFile file)
	{
		if (file is IArchiveBinaryFile archiveBinaryFile)
		{
			using MemoryStream memoryStream = new MemoryStream();
			archiveBinaryFile.Export(memoryStream);
			byte[] array = memoryStream.ToArray();
			if (archiveBinaryFile.IsEncrypted)
			{
				uint num = (uint)((int)GTA5Hash.CalculateHash(archiveBinaryFile.Name) + (int)archiveBinaryFile.UncompressedSize + 61) % 101u;
				byte[] array2 = ((GTA5Constants.PC_NG_KEYS != null && GTA5Constants.PC_NG_KEYS.Length > num) ? GTA5Constants.PC_NG_KEYS[num] : null);
				if (array2 == null || array2.Length == 0)
				{
					throw new InvalidOperationException($"Нет NG-ключа для записи {archiveBinaryFile.Name} (idx={num}) - ключи не загружены (GTA5Constants.LoadFromPath)?");
				}
				array = GTA5Crypto.Decrypt(array, array2);
			}
			if (archiveBinaryFile.IsCompressed)
			{
				using (DeflateStream deflateStream = new DeflateStream(new MemoryStream(array), CompressionMode.Decompress))
				{
					using MemoryStream memoryStream2 = new MemoryStream();
					deflateStream.CopyTo(memoryStream2);
					return memoryStream2.ToArray();
				}
			}
			return array;
		}
		using MemoryStream memoryStream3 = new MemoryStream();
		file.Export(memoryStream3);
		byte[] array3 = memoryStream3.ToArray();
		if (array3.Length >= 4 && array3[0] == 82 && array3[1] == 83 && array3[2] == 67 && array3[3] == 7)
		{
			array3[3] = 55;
		}
		return array3;
	}
}
