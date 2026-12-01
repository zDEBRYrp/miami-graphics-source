using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services;

public static class MinimapRangeRingsService
{
	private readonly struct TopTag(int c, int s, int e, int bs, int be)
	{
		public readonly int Code = c;

		public readonly int Start = s;

		public readonly int End = e;

		public readonly int BodyStart = bs;

		public readonly int BodyEnd = be;
	}

	private sealed class BitWriter
	{
		private readonly List<int> _bits = new List<int>();

		public void UB(int value, int n)
		{
			for (int num = n - 1; num >= 0; num--)
			{
				_bits.Add((value >> num) & 1);
			}
		}

		public void SB(int value, int n)
		{
			if (value < 0)
			{
				value = (1 << n) + value;
			}
			UB(value, n);
		}

		public byte[] ToBytes()
		{
			while (_bits.Count % 8 != 0)
			{
				_bits.Add(0);
			}
			byte[] array = new byte[_bits.Count / 8];
			for (int i = 0; i < _bits.Count; i += 8)
			{
				int num = 0;
				for (int j = 0; j < 8; j++)
				{
					num = (num << 1) | _bits[i + j];
				}
				array[i / 8] = (byte)num;
			}
			return array;
		}
	}

	private const string ContainerExport = "HEALTH_ARMOUR_ABILITY_BIG";

	private const string OutlineExport = "radar_radius_outline_blip";

	private const int RingDepthBase = 1111;

	private static (double sx, double sy) ScaleForMeters(int meters)
	{
		switch (meters)
		{
		case 100:
			return (sx: 5287.0 / 32768.0, sy: 5263.0 / 32768.0);
		case 125:
			return (sx: 6291.0 / 32768.0, sy: 12517.0 / 65536.0);
		default:
		{
			double item = 5287.0 / 32768.0 + (double)(meters - 100) * (251.0 / 8192.0) / 25.0;
			double item2 = 5263.0 / 32768.0 + (double)(meters - 100) * (1991.0 / 65536.0) / 25.0;
			return (sx: item, sy: item2);
		}
		}
	}

	public static bool Apply(string gfxPath, IReadOnlyList<int>? radiiMeters)
	{
		byte[] array;
		try
		{
			array = File.ReadAllBytes(gfxPath);
		}
		catch
		{
			return false;
		}
		if (array.Length < 12 || array[0] != 71 || array[1] != 70 || array[2] != 88)
		{
			return false;
		}
		IReadOnlyList<int> readOnlyList = radiiMeters ?? Array.Empty<int>();
		MinimapPartsCore.Call call = MinimapPartsCore.Run("rings", MinimapPartsCore.Input.Gfx, array, new Dictionary<string, object> { ["radii"] = readOnlyList });
		byte[] result;
		if (call.Done)
		{
			result = call.Bytes;
		}
		else
		{
			if (!TryRebuild(array, readOnlyList, out result))
			{
				call.Finish(null, "круги не легли");
				return false;
			}
			call.Finish(result);
		}
		string text = gfxPath + ".rings.tmp";
		try
		{
			File.WriteAllBytes(text, result);
			File.Copy(text, gfxPath, overwrite: true);
			return true;
		}
		catch
		{
			return false;
		}
		finally
		{
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
			catch
			{
			}
		}
	}

	public static bool Detect(string gfxPath)
	{
		try
		{
			return Detect(File.ReadAllBytes(gfxPath));
		}
		catch
		{
			return false;
		}
	}

	public static bool Detect(byte[] data)
	{
		if (data == null || data.Length < 12 || data[0] != 71 || data[1] != 70 || data[2] != 88)
		{
			return false;
		}
		try
		{
			return HasRings(data);
		}
		catch
		{
			return false;
		}
	}

	private static bool HasRings(byte[] data)
	{
		int start = TagStart(data);
		List<TopTag> top = Walk(data, start, data.Length);
		if (top.Count != 0)
		{
			List<TopTag> list = top;
			if (list[list.Count - 1].Code == 0)
			{
				Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
				foreach (TopTag item in top)
				{
					if (item.Code != 56)
					{
						continue;
					}
					int num = U16(data, item.BodyStart);
					int num2 = item.BodyStart + 2;
					for (int i = 0; i < num; i++)
					{
						if (num2 + 2 > item.BodyEnd)
						{
							break;
						}
						int value = U16(data, num2);
						num2 += 2;
						int num3 = num2;
						for (; num2 < item.BodyEnd && data[num2] != 0; num2++)
						{
						}
						dictionary[Encoding.UTF8.GetString(data, num3, num2 - num3)] = value;
						num2++;
					}
				}
				if (!dictionary.TryGetValue("HEALTH_ARMOUR_ABILITY_BIG", out var value2))
				{
					return false;
				}
				if (!dictionary.TryGetValue("radar_radius_outline_blip", out var value3))
				{
					return false;
				}
				TopTag? topTag = SpriteById(value2);
				TopTag? topTag2 = SpriteById(value3);
				if (!topTag.HasValue || !topTag2.HasValue)
				{
					return false;
				}
				int num4 = -1;
				foreach (TopTag item2 in Walk(data, topTag2.Value.BodyStart + 4, topTag2.Value.BodyEnd))
				{
					if (item2.Code == 26 && (data[item2.BodyStart] & 2) != 0)
					{
						num4 = U16(data, item2.BodyStart + 3);
						break;
					}
				}
				if (num4 < 0)
				{
					return false;
				}
				HashSet<int> hashSet = new HashSet<int>();
				foreach (TopTag item3 in top)
				{
					if (item3.Code != 39)
					{
						continue;
					}
					int num5 = U16(data, item3.BodyStart);
					if (num5 == value3)
					{
						continue;
					}
					foreach (TopTag item4 in Walk(data, item3.BodyStart + 4, item3.BodyEnd))
					{
						if (item4.Code == 26 && (data[item4.BodyStart] & 2) != 0 && U16(data, item4.BodyStart + 3) == num4)
						{
							hashSet.Add(num5);
							break;
						}
					}
				}
				if (hashSet.Count == 0)
				{
					return false;
				}
				foreach (TopTag item5 in Walk(data, topTag.Value.BodyStart + 4, topTag.Value.BodyEnd))
				{
					if (item5.Code == 26 && (data[item5.BodyStart] & 2) != 0 && hashSet.Contains(U16(data, item5.BodyStart + 3)))
					{
						return true;
					}
				}
				return false;
			}
		}
		return false;
		TopTag? SpriteById(int sid)
		{
			foreach (TopTag item6 in top)
			{
				if (item6.Code == 39 && U16(data, item6.BodyStart) == sid)
				{
					return item6;
				}
			}
			return null;
		}
	}

	private static int TagStart(byte[] d)
	{
		int num = (d[8] >> 3) & 0x1F;
		int num2 = (5 + 4 * num + 7) / 8;
		return 8 + num2 + 2 + 2;
	}

	private static List<TopTag> Walk(byte[] d, int start, int limit)
	{
		List<TopTag> list = new List<TopTag>();
		int num = start;
		while (num + 2 <= limit)
		{
			int num2 = d[num] | (d[num + 1] << 8);
			int num3 = num2 >> 6;
			int num4 = num2 & 0x3F;
			int num5 = 2;
			if (num4 == 63)
			{
				num4 = d[num + 2] | (d[num + 3] << 8) | (d[num + 4] << 16) | (d[num + 5] << 24);
				num5 = 6;
			}
			int num6 = num + num5;
			int num7 = num6 + num4;
			if (num7 > limit)
			{
				break;
			}
			list.Add(new TopTag(num3, num, num7, num6, num7));
			if (num3 == 0)
			{
				break;
			}
			num = num7;
		}
		return list;
	}

	private static ushort U16(byte[] d, int p)
	{
		return (ushort)(d[p] | (d[p + 1] << 8));
	}

	private static bool TryRebuild(byte[] data, IReadOnlyList<int> radii, out byte[] result)
	{
		result = Array.Empty<byte>();
		int num = TagStart(data);
		List<TopTag> top = Walk(data, num, data.Length);
		if (top.Count != 0)
		{
			List<TopTag> list = top;
			if (list[list.Count - 1].Code == 0)
			{
				Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
				foreach (TopTag item in top)
				{
					if (item.Code != 56)
					{
						continue;
					}
					int num2 = U16(data, item.BodyStart);
					int num3 = item.BodyStart + 2;
					for (int i = 0; i < num2; i++)
					{
						if (num3 + 2 > item.BodyEnd)
						{
							break;
						}
						int value = U16(data, num3);
						num3 += 2;
						int num4 = num3;
						for (; num3 < item.BodyEnd && data[num3] != 0; num3++)
						{
						}
						string key = Encoding.UTF8.GetString(data, num4, num3 - num4);
						num3++;
						dictionary[key] = value;
					}
				}
				if (!dictionary.TryGetValue("HEALTH_ARMOUR_ABILITY_BIG", out var value2))
				{
					return false;
				}
				if (!dictionary.TryGetValue("radar_radius_outline_blip", out var value3))
				{
					return false;
				}
				TopTag? topTag = SpriteById(value2);
				TopTag? topTag2 = SpriteById(value3);
				if (!topTag.HasValue || !topTag2.HasValue)
				{
					return false;
				}
				int num5 = -1;
				foreach (TopTag item2 in Walk(data, topTag2.Value.BodyStart + 4, topTag2.Value.BodyEnd))
				{
					if (item2.Code == 26 && (data[item2.BodyStart] & 2) != 0)
					{
						num5 = U16(data, item2.BodyStart + 3);
						break;
					}
				}
				if (num5 < 0)
				{
					return false;
				}
				HashSet<int> hashSet = new HashSet<int>();
				foreach (TopTag item3 in top)
				{
					if (item3.Code != 39)
					{
						continue;
					}
					int num6 = U16(data, item3.BodyStart);
					if (num6 == value3)
					{
						continue;
					}
					foreach (TopTag item4 in Walk(data, item3.BodyStart + 4, item3.BodyEnd))
					{
						if (item4.Code == 26 && (data[item4.BodyStart] & 2) != 0 && U16(data, item4.BodyStart + 3) == num5)
						{
							hashSet.Add(num6);
							break;
						}
					}
				}
				int num7 = 0;
				foreach (TopTag item5 in top)
				{
					if (item5.Code == 39 || IsDefineWithId(item5.Code))
					{
						int num8 = U16(data, item5.BodyStart);
						if (num8 < 65535 && num8 > num7)
						{
							num7 = num8;
						}
					}
				}
				int num9 = num7 + 1;
				List<byte> list2 = new List<byte>(data.Length + 256);
				list2.AddRange(new ArraySegment<byte>(data, 0, num));
				for (int j = 0; j < top.Count; j++)
				{
					TopTag container = top[j];
					if (container.Code == 39 && U16(data, container.BodyStart) == value2)
					{
						byte[] body = RebuildContainerBody(data, container, hashSet, radii, num9);
						list2.AddRange(Tag(39, body));
					}
					else
					{
						if (container.Code == 39 && hashSet.Contains(U16(data, container.BodyStart)))
						{
							continue;
						}
						if (container.Code == 0)
						{
							if (radii.Count > 0)
							{
								list2.AddRange(WrapperSprite(num9, num5));
							}
							list2.AddRange(new ArraySegment<byte>(data, container.Start, container.End - container.Start));
						}
						else
						{
							list2.AddRange(new ArraySegment<byte>(data, container.Start, container.End - container.Start));
						}
					}
				}
				byte[] array = list2.ToArray();
				array[4] = (byte)(array.Length & 0xFF);
				array[5] = (byte)((array.Length >> 8) & 0xFF);
				array[6] = (byte)((array.Length >> 16) & 0xFF);
				array[7] = (byte)((array.Length >> 24) & 0xFF);
				result = array;
				return true;
			}
		}
		return false;
		TopTag? SpriteById(int sid)
		{
			foreach (TopTag item6 in top)
			{
				if (item6.Code == 39 && U16(data, item6.BodyStart) == sid)
				{
					return item6;
				}
			}
			return null;
		}
	}

	private static bool IsDefineWithId(int code)
	{
		switch (code)
		{
		case 2:
		case 6:
		case 10:
		case 13:
		case 20:
		case 21:
		case 22:
		case 32:
		case 35:
		case 36:
		case 48:
		case 60:
		case 75:
		case 83:
		case 84:
		case 90:
			return true;
		default:
			return false;
		}
	}

	private static byte[] RebuildContainerBody(byte[] data, TopTag container, HashSet<int> ringWrappers, IReadOnlyList<int> radii, int newSpriteId)
	{
		List<TopTag> list = Walk(data, container.BodyStart + 4, container.BodyEnd);
		List<byte> list2 = new List<byte>();
		list2.AddRange(new ArraySegment<byte>(data, container.BodyStart, 4));
		bool flag = false;
		foreach (TopTag item in list)
		{
			if (item.Code == 26 && (data[item.BodyStart] & 2) != 0 && ringWrappers.Contains(U16(data, item.BodyStart + 3)))
			{
				continue;
			}
			if (!flag && (item.Code == 1 || item.Code == 0))
			{
				for (int i = 0; i < radii.Count; i++)
				{
					var (sx, sy) = ScaleForMeters(radii[i]);
					list2.AddRange(RingPlacement(1111 + i, newSpriteId, sx, sy));
				}
				flag = true;
			}
			list2.AddRange(new ArraySegment<byte>(data, item.Start, item.End - item.Start));
		}
		return list2.ToArray();
	}

	private static byte[] WrapperSprite(int spriteId, int graphicId)
	{
		byte[] collection = PlaceObject2(1, graphicId, IdentityMatrix(), null);
		List<byte> list = new List<byte>();
		list.Add((byte)(spriteId & 0xFF));
		list.Add((byte)(spriteId >> 8));
		list.Add(0);
		list.Add(0);
		list.AddRange(collection);
		return Tag(39, list.ToArray());
	}

	private static byte[] RingPlacement(int depth, int spriteId, double sx, double sy)
	{
		return PlaceObject2(depth, spriteId, ScaleMatrix(sx, sy, 1908, 1357), IdentityCxform());
	}

	private static byte[] Tag(int code, byte[] body)
	{
		int num = body.Length;
		if (num < 63)
		{
			byte[] array = new byte[2 + num];
			int num2 = (code << 6) | num;
			array[0] = (byte)(num2 & 0xFF);
			array[1] = (byte)(num2 >> 8);
			Buffer.BlockCopy(body, 0, array, 2, num);
			return array;
		}
		byte[] array2 = new byte[6 + num];
		int num3 = (code << 6) | 0x3F;
		array2[0] = (byte)(num3 & 0xFF);
		array2[1] = (byte)(num3 >> 8);
		array2[2] = (byte)(num & 0xFF);
		array2[3] = (byte)((num >> 8) & 0xFF);
		array2[4] = (byte)((num >> 16) & 0xFF);
		array2[5] = (byte)((num >> 24) & 0xFF);
		Buffer.BlockCopy(body, 0, array2, 6, num);
		return array2;
	}

	private static byte[] PlaceObject2(int depth, int charId, byte[] matrix, byte[]? cxform)
	{
		int num = 6 | ((cxform != null) ? 8 : 0);
		List<byte> list = new List<byte>();
		list.Add((byte)num);
		list.Add((byte)(depth & 0xFF));
		list.Add((byte)(depth >> 8));
		list.Add((byte)(charId & 0xFF));
		list.Add((byte)(charId >> 8));
		list.AddRange(matrix);
		if (cxform != null)
		{
			list.AddRange(cxform);
		}
		return Tag(26, list.ToArray());
	}

	private static byte[] IdentityMatrix()
	{
		BitWriter bitWriter = new BitWriter();
		bitWriter.UB(0, 1);
		bitWriter.UB(0, 1);
		bitWriter.UB(0, 5);
		return bitWriter.ToBytes();
	}

	private static byte[] ScaleMatrix(double sx, double sy, int txTwips, int tyTwips)
	{
		BitWriter bitWriter = new BitWriter();
		bitWriter.UB(1, 1);
		bitWriter.UB(15, 5);
		bitWriter.SB(Fixed16(sx), 15);
		bitWriter.SB(Fixed16(sy), 15);
		bitWriter.UB(1, 1);
		bitWriter.UB(0, 5);
		bitWriter.UB(12, 5);
		bitWriter.SB(txTwips, 12);
		bitWriter.SB(tyTwips, 12);
		return bitWriter.ToBytes();
	}

	private static byte[] IdentityCxform()
	{
		BitWriter bitWriter = new BitWriter();
		bitWriter.UB(0, 1);
		bitWriter.UB(1, 1);
		bitWriter.UB(10, 4);
		bitWriter.SB(256, 10);
		bitWriter.SB(256, 10);
		bitWriter.SB(256, 10);
		bitWriter.SB(256, 10);
		return bitWriter.ToBytes();
	}

	private static int Fixed16(double v)
	{
		return (int)Math.Round(v * 65536.0, MidpointRounding.AwayFromZero);
	}
}
