using System.IO;

namespace MiamiGraphics.Core.Services.Fingerprints;

public static class Crc32
{
	private static readonly uint[] Table = Build();

	private static uint[] Build()
	{
		uint[] array = new uint[256];
		for (uint num = 0u; num < 256; num++)
		{
			uint num2 = num;
			for (int i = 0; i < 8; i++)
			{
				num2 = (((num2 & 1) != 0) ? (0xEDB88320u ^ (num2 >> 1)) : (num2 >> 1));
			}
			array[num] = num2;
		}
		return array;
	}

	public static uint Of(Stream s)
	{
		uint num = uint.MaxValue;
		byte[] array = new byte[65536];
		int num2;
		while ((num2 = s.Read(array, 0, array.Length)) > 0)
		{
			for (int i = 0; i < num2; i++)
			{
				num = Table[(num ^ array[i]) & 0xFF] ^ (num >> 8);
			}
		}
		return num ^ 0xFFFFFFFFu;
	}

	public static uint Of(byte[] b)
	{
		using MemoryStream s = new MemoryStream(b, writable: false);
		return Of(s);
	}
}
