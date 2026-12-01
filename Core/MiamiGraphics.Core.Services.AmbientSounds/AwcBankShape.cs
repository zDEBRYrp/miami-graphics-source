using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.GunSounds;

namespace MiamiGraphics.Core.Services.AmbientSounds;

internal sealed class AwcBankShape
{
	private const uint MagicLe = 1413563457u;

	private readonly byte[] _plain;

	private readonly Dictionary<uint, List<(byte Type, int Off, int Size)>> _streams;

	private AwcBankShape(byte[] plain, Dictionary<uint, List<(byte Type, int Off, int Size)>> streams)
	{
		_plain = plain;
		_streams = streams;
	}

	public static bool TryRead(byte[] bank, out AwcBankShape shape)
	{
		shape = null;
		try
		{
			if (bank.Length < 16)
			{
				return false;
			}
			byte[] array = bank;
			if (BitConverter.ToUInt32(array, 0) != 1413563457)
			{
				if (array.Length % 4 != 0)
				{
					return false;
				}
				array = (byte[])bank.Clone();
				GunSoundKeys.Ensure();
				AwcFile.Decrypt_RSXXTEA(array);
				if (BitConverter.ToUInt32(array, 0) != 1413563457)
				{
					return false;
				}
			}
			ushort num = BitConverter.ToUInt16(array, 6);
			int num2 = BitConverter.ToInt32(array, 8);
			bool flag = (num & 1) != 0;
			if (num2 <= 0 || num2 > 1000000)
			{
				return false;
			}
			long num3 = 16 + (flag ? ((long)num2 * 2L) : 0);
			if (num3 + (long)num2 * 4L > array.Length)
			{
				return false;
			}
			(uint, int)[] array2 = new (uint, int)[num2];
			int num4 = 0;
			while (num4 < num2)
			{
				uint num5 = BitConverter.ToUInt32(array, (int)num3);
				array2[num4] = (num5 & 0x1FFFFFFF, (int)(num5 >> 29));
				num4++;
				num3 += 4;
			}
			Dictionary<uint, List<(byte, int, int)>> dictionary = new Dictionary<uint, List<(byte, int, int)>>();
			(uint, int)[] array3 = array2;
			for (int i = 0; i < array3.Length; i++)
			{
				var (key, num6) = array3[i];
				if (num3 + (long)num6 * 8L > array.Length)
				{
					return false;
				}
				List<(byte, int, int)> list = new List<(byte, int, int)>(num6);
				for (int j = 0; j < num6; j++)
				{
					ulong num7 = BitConverter.ToUInt64(array, (int)(num3 + j * 8));
					byte item = (byte)(num7 >> 56);
					int num8 = (int)((num7 >> 28) & 0xFFFFFFF);
					int num9 = (int)(num7 & 0xFFFFFFF);
					if ((long)num9 + (long)num8 > array.Length)
					{
						return false;
					}
					list.Add((item, num9, num8));
				}
				num3 += (long)num6 * 8L;
				if (!dictionary.TryAdd(key, list))
				{
					return false;
				}
			}
			shape = new AwcBankShape(array, dictionary);
			return true;
		}
		catch (Exception ex) when ((ex is ArgumentException || ex is IndexOutOfRangeException || ex is InvalidOperationException || ex is InvalidDataException) ? true : false)
		{
			return false;
		}
	}

	public bool CouldBeOver(AwcBankShape before, IReadOnlySet<uint> ours)
	{
		if (_streams.Count != before._streams.Count)
		{
			return false;
		}
		bool flag = true;
		uint key;
		List<(byte, int, int)> value;
		foreach (KeyValuePair<uint, List<(byte, int, int)>> stream in _streams)
		{
			stream.Deconstruct(out key, out value);
			uint num = key;
			List<(byte, int, int)> list = value;
			if (!before._streams.TryGetValue(num, out List<(byte Type, int Off, int Size)> was))
			{
				return false;
			}
			if (ours.Contains(num))
			{
				if (list.Count != was.Count || list.Where(((byte Type, int Off, int Size) c, int i) => c.Off != was[i].Off).Any())
				{
					flag = false;
				}
				continue;
			}
			if (list.Count != was.Count)
			{
				return false;
			}
			for (int num2 = 0; num2 < list.Count; num2++)
			{
				if (list[num2].Item1 != was[num2].Type || list[num2].Item3 != was[num2].Size)
				{
					return false;
				}
				if (list[num2].Item2 != was[num2].Off)
				{
					flag = false;
				}
			}
		}
		if (!flag)
		{
			return true;
		}
		foreach (KeyValuePair<uint, List<(byte, int, int)>> stream2 in _streams)
		{
			stream2.Deconstruct(out key, out value);
			uint item = key;
			List<(byte, int, int)> list2 = value;
			if (ours.Contains(item))
			{
				continue;
			}
			foreach (var item4 in list2)
			{
				int item2 = item4.Item2;
				int item3 = item4.Item3;
				if (!_plain.AsSpan(item2, item3).SequenceEqual(before._plain.AsSpan(item2, item3)))
				{
					return false;
				}
			}
		}
		return true;
	}
}
