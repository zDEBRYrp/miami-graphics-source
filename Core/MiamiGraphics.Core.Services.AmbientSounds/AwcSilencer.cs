using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.GunSounds;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public static class AwcSilencer
{
	private const uint MagicLe = 1413563457u;

	private const byte ChunkData = 85;

	private const byte ChunkFormat = 250;

	private const byte ChunkPeak = 54;

	[ThreadStatic]
	private static Dictionary<int, byte[]>? _encryptedZeros;

	public static byte[] Silence(byte[] bank, IReadOnlyCollection<uint> ids, out List<uint> silenced)
	{
		silenced = new List<uint>();
		if (ids.Count == 0 || bank.Length < 16)
		{
			return bank;
		}
		HashSet<uint> hashSet = ids.Select((uint i) => i & 0x1FFFFFFF).ToHashSet();
		byte[] array = (byte[])bank.Clone();
		bool flag = false;
		if (BitConverter.ToUInt32(array, 0) != 1413563457)
		{
			if (array.Length % 4 != 0)
			{
				throw new InvalidDataException("awc: unexpected magic");
			}
			GunSoundKeys.Ensure();
			AwcFile.Decrypt_RSXXTEA(array);
			if (BitConverter.ToUInt32(array, 0) != 1413563457)
			{
				throw new InvalidDataException("awc: unexpected magic");
			}
			flag = true;
		}
		ushort num = BitConverter.ToUInt16(array, 6);
		int num2 = BitConverter.ToInt32(array, 8);
		bool flag2 = (num & 1) != 0;
		bool flag3 = (num & 2) != 0;
		if ((num & 4) != 0 || num2 <= 0)
		{
			return bank;
		}
		int num3 = 16 + (flag2 ? (num2 * 2) : 0);
		(uint, int)[] array2 = new (uint, int)[num2];
		int num4 = 0;
		while (num4 < num2)
		{
			uint num5 = BitConverter.ToUInt32(array, num3);
			array2[num4] = (num5 & 0x1FFFFFFF, (int)(num5 >> 29));
			num4++;
			num3 += 4;
		}
		(uint, int)[] array3 = array2;
		for (int num6 = 0; num6 < array3.Length; num6++)
		{
			(uint, int) tuple = array3[num6];
			uint item = tuple.Item1;
			int item2 = tuple.Item2;
			int num7 = num3;
			num3 += item2 * 8;
			if (!hashSet.Contains(item))
			{
				continue;
			}
			int num8 = -1;
			int num9 = 0;
			int num10 = -1;
			int num11 = 0;
			int num12 = -1;
			int num13 = 0;
			for (int num14 = 0; num14 < item2; num14++)
			{
				ulong num15 = BitConverter.ToUInt64(array, num7 + num14 * 8);
				byte b = (byte)(num15 >> 56);
				int num16 = (int)((num15 >> 28) & 0xFFFFFFF);
				int num17 = (int)(num15 & 0xFFFFFFF);
				switch (b)
				{
				case 85:
					num8 = num17;
					num9 = num16;
					break;
				case 250:
					num10 = num17;
					num11 = num16;
					break;
				case 54:
					num12 = num17;
					num13 = num16;
					break;
				}
			}
			if (num8 < 0 || num10 < 0 || num11 < 20 || num8 + num9 > array.Length || num10 + 20 > array.Length)
			{
				continue;
			}
			byte b2 = array[num10 + 19];
			if ((b2 != 0 && b2 != 4) || 1 == 0)
			{
				continue;
			}
			if (flag3 && !flag)
			{
				if (num9 % 4 != 0)
				{
					continue;
				}
				Buffer.BlockCopy(EncryptedZeros(num9), 0, array, num8, num9);
			}
			else
			{
				Array.Clear(array, num8, num9);
			}
			if (num12 >= 0 && num12 + num13 <= array.Length)
			{
				Array.Clear(array, num12, num13);
			}
			silenced.Add(item);
		}
		if (silenced.Count == 0)
		{
			return bank;
		}
		if (flag)
		{
			AwcFile.Encrypt_RSXXTEA(array);
		}
		return array;
	}

	private static byte[] EncryptedZeros(int size)
	{
		Dictionary<int, byte[]> dictionary = _encryptedZeros ?? (_encryptedZeros = new Dictionary<int, byte[]>());
		if (dictionary.TryGetValue(size, out var value))
		{
			return value;
		}
		GunSoundKeys.Ensure();
		value = new byte[size];
		AwcFile.Encrypt_RSXXTEA(value);
		if (dictionary.Count > 4096)
		{
			dictionary.Clear();
		}
		return dictionary[size] = value;
	}
}
