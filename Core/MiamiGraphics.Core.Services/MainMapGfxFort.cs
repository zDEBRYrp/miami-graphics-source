using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace MiamiGraphics.Core.Services;

public static class MainMapGfxFort
{
	private readonly record struct Tag(int Code, int Body, int Length, bool Long);

	private const float MinX = -614.6f;

	private const float MaxX = 673f;

	private const float MinY = -396f;

	private const float MaxY = 330.65f;

	private const float Tolerance = 8f;

	private const int TagEnd = 0;

	private const int TagPlaceObject = 4;

	private const int TagPlaceObject2 = 26;

	private const int TagPlaceObject3 = 70;

	private const int TagDefineSprite = 39;

	private static readonly int[] ShapeTags = new int[4] { 2, 22, 32, 83 };

	public static bool HasFort(byte[] gfx)
	{
		byte[] patched;
		return TryRemoveFort(gfx, out patched);
	}

	public static bool TryRemoveFort(byte[] gfx, out byte[] patched)
	{
		patched = gfx;
		byte[] array = Decompress(gfx);
		int num = HeaderEnd(array);
		List<Tag> list = ReadTags(array, num, array.Length);
		HashSet<ushort> hashSet = new HashSet<ushort>();
		foreach (Tag item in list)
		{
			if (Array.IndexOf(ShapeTags, item.Code) >= 0 && item.Length > 4 && IsFortBounds(array, item.Body + 2))
			{
				hashSet.Add(BitConverter.ToUInt16(array, item.Body));
			}
		}
		if (hashSet.Count == 0)
		{
			return false;
		}
		int num2 = 0;
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(array, 0, num);
		foreach (Tag item2 in list)
		{
			if (IsPlacing(array, item2, hashSet))
			{
				num2++;
				continue;
			}
			if (item2.Code == 39)
			{
				List<Tag> list2 = ReadTags(array, item2.Body + 4, item2.Body + item2.Length);
				MemoryStream memoryStream2 = new MemoryStream();
				memoryStream2.Write(array, item2.Body, 4);
				bool flag = false;
				foreach (Tag item3 in list2)
				{
					if (IsPlacing(array, item3, hashSet))
					{
						num2++;
						flag = true;
					}
					else
					{
						WriteTag(memoryStream2, item3.Code, array, item3.Body, item3.Length, item3.Long);
					}
				}
				if (flag)
				{
					byte[] array2 = memoryStream2.ToArray();
					WriteTag(memoryStream, item2.Code, array2, 0, array2.Length, item2.Long);
					continue;
				}
			}
			WriteTag(memoryStream, item2.Code, array, item2.Body, item2.Length, item2.Long);
		}
		if (num2 == 0)
		{
			return false;
		}
		byte[] array3 = memoryStream.ToArray();
		array3[0] = 71;
		array3[1] = 70;
		array3[2] = 88;
		BitConverter.GetBytes(array3.Length).CopyTo(array3, 4);
		patched = array3;
		return true;
	}

	private static byte[] Decompress(byte[] gfx)
	{
		if (gfx.Length < 8)
		{
			throw new InvalidDataException("gfx: file too short");
		}
		string text = $"{(char)gfx[0]}{(char)gfx[1]}{(char)gfx[2]}";
		if ((text == "GFX" || text == "FWS") ? true : false)
		{
			return gfx;
		}
		if ((!(text == "CFX") && !(text == "CWS")) || 1 == 0)
		{
			throw new InvalidDataException("gfx: unknown signature " + text);
		}
		using ZLibStream zLibStream = new ZLibStream(new MemoryStream(gfx, 8, gfx.Length - 8), CompressionMode.Decompress);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(gfx, 0, 8);
		zLibStream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}

	private static int HeaderEnd(byte[] b)
	{
		int num = b[8] >> 3;
		return 8 + (5 + num * 4 + 7) / 8 + 4;
	}

	private static List<Tag> ReadTags(byte[] b, int pos, int end)
	{
		List<Tag> list = new List<Tag>();
		while (pos + 2 <= end)
		{
			ushort num = BitConverter.ToUInt16(b, pos);
			pos += 2;
			int num2 = num >> 6;
			int num3 = num & 0x3F;
			bool flag = num3 == 63;
			if (flag)
			{
				num3 = BitConverter.ToInt32(b, pos);
				pos += 4;
			}
			if (num3 < 0 || pos + num3 > end)
			{
				throw new InvalidDataException("gfx: truncated tag");
			}
			list.Add(new Tag(num2, pos, num3, flag));
			pos += num3;
			if (num2 == 0)
			{
				break;
			}
		}
		return list;
	}

	private static void WriteTag(Stream s, int code, byte[] src, int off, int len, bool isLong)
	{
		if (!isLong && len < 63)
		{
			s.Write(BitConverter.GetBytes((ushort)((code << 6) | len)));
		}
		else
		{
			s.Write(BitConverter.GetBytes((ushort)((code << 6) | 0x3F)));
			s.Write(BitConverter.GetBytes(len));
		}
		s.Write(src, off, len);
	}

	private static bool IsFortBounds(byte[] b, int pos)
	{
		int nbits = b[pos] >> 3;
		int bit = 5;
		float num = Next();
		float num2 = Next();
		float num3 = Next();
		float num4 = Next();
		if (Math.Abs(num - -614.6f) < 8f && Math.Abs(num2 - 673f) < 8f && Math.Abs(num3 - -396f) < 8f)
		{
			return Math.Abs(num4 - 330.65f) < 8f;
		}
		return false;
		float Next()
		{
			int num5 = 0;
			int num6 = 0;
			while (num6 < nbits)
			{
				num5 = (num5 << 1) | ((b[pos + bit / 8] >> 7 - bit % 8) & 1);
				num6++;
				bit++;
			}
			if (nbits > 0 && num5 >> nbits - 1 != 0)
			{
				num5 -= 1 << nbits;
			}
			return (float)num5 / 20f;
		}
	}

	private static bool IsPlacing(byte[] b, Tag t, HashSet<ushort> ids)
	{
		switch (t.Code)
		{
		case 4:
			if (t.Length >= 2)
			{
				return ids.Contains(BitConverter.ToUInt16(b, t.Body));
			}
			return false;
		case 26:
			if (t.Length >= 5 && (b[t.Body] & 2) != 0)
			{
				return ids.Contains(BitConverter.ToUInt16(b, t.Body + 3));
			}
			return false;
		case 70:
		{
			if (t.Length < 6)
			{
				return false;
			}
			byte b2 = b[t.Body];
			byte b3 = b[t.Body + 1];
			int i = t.Body + 4;
			if ((b3 & 8) != 0 || ((b3 & 0x10) != 0 && (b2 & 2) != 0))
			{
				for (; i < t.Body + t.Length && b[i] != 0; i++)
				{
				}
				i++;
			}
			if ((b2 & 2) != 0 && i + 2 <= t.Body + t.Length)
			{
				return ids.Contains(BitConverter.ToUInt16(b, i));
			}
			return false;
		}
		default:
			return false;
		}
	}
}
