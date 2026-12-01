using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MiamiGraphics.Core.Services;

internal static class MgSwf
{
	internal readonly struct Tag(int c, int s, int e, int bs, int be)
	{
		public readonly int Code = c;

		public readonly int Start = s;

		public readonly int End = e;

		public readonly int BodyStart = bs;

		public readonly int BodyEnd = be;

		public int SpriteId(byte[] d)
		{
			return U16(d, BodyStart);
		}
	}

	internal readonly struct Po2Info(int flags, int depth, int charId, (double, double, double, double, int, int) matrix, string? name)
	{
		public readonly int Flags = flags;

		public readonly int Depth = depth;

		public readonly int CharId = charId;

		public readonly (double A, double R0, double R1, double D, int Tx, int Ty) Matrix = matrix;

		public readonly string? Name = name;
	}

	internal readonly record struct SolidFill(int AlphaOffset, byte R, byte G, byte B, byte A, (int X0, int Y0, int X1, int Y1) Rect);

	internal sealed class BitReader
	{
		private readonly byte[] _d;

		private int _bytePos;

		private int _bitPos;

		public int AlignedPos
		{
			get
			{
				if (_bitPos != 0)
				{
					return _bytePos + 1;
				}
				return _bytePos;
			}
		}

		public int BytePos => _bytePos;

		public BitReader(byte[] d, int pos)
		{
			_d = d;
			_bytePos = pos;
		}

		public int ReadUB(int n)
		{
			int num = 0;
			for (int i = 0; i < n; i++)
			{
				num = (num << 1) | ((_d[_bytePos] >> 7 - _bitPos) & 1);
				_bitPos++;
				if (_bitPos == 8)
				{
					_bitPos = 0;
					_bytePos++;
				}
			}
			return num;
		}

		public int ReadSB(int n)
		{
			if (n == 0)
			{
				return 0;
			}
			int num = ReadUB(n);
			if ((num & (1 << n - 1)) != 0)
			{
				num -= 1 << n;
			}
			return num;
		}
	}

	internal sealed class BitWriter
	{
		private readonly List<byte> _bytes = new List<byte>();

		private int _bitPos;

		public void WriteBits(int value, int count)
		{
			for (int num = count - 1; num >= 0; num--)
			{
				if (_bitPos == 0)
				{
					_bytes.Add(0);
				}
				if (((value >> num) & 1) != 0)
				{
					List<byte> bytes = _bytes;
					bytes[bytes.Count - 1] |= (byte)(128 >> _bitPos);
				}
				_bitPos = (_bitPos + 1) & 7;
			}
		}

		public void Align()
		{
			_bitPos = 0;
		}

		public void WriteByte(byte b)
		{
			Align();
			_bytes.Add(b);
			_bitPos = 0;
		}

		public void WriteUInt16(ushort v)
		{
			Align();
			_bytes.Add((byte)v);
			_bytes.Add((byte)(v >> 8));
		}

		public byte[] ToArray()
		{
			return _bytes.ToArray();
		}
	}

	internal static ushort U16(byte[] d, int p)
	{
		return (ushort)(d[p] | (d[p + 1] << 8));
	}

	internal static bool IsDefineWithId(int code)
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
		case 37:
		case 46:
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

	internal static byte[] TagHeader(int code, int length)
	{
		byte[] array = new byte[6];
		ushort num = (ushort)((code << 6) | 0x3F);
		array[0] = (byte)num;
		array[1] = (byte)(num >> 8);
		BitConverter.GetBytes(length).CopyTo(array, 2);
		return array;
	}

	internal static List<Tag> WalkTop(byte[] d, out int tagStart)
	{
		int num = d[8] >> 3;
		int num2 = (5 + num * 4 + 7) / 8;
		tagStart = 8 + num2 + 4;
		return Walk(d, tagStart, d.Length);
	}

	internal static List<Tag> Walk(byte[] d, int start, int limit)
	{
		List<Tag> list = new List<Tag>();
		int num = start;
		while (num + 2 <= limit)
		{
			int num2 = d[num] | (d[num + 1] << 8);
			int num3 = num2 >> 6;
			int num4 = num2 & 0x3F;
			int num5 = 2;
			if (num4 == 63)
			{
				if (num + 6 > limit)
				{
					break;
				}
				num4 = d[num + 2] | (d[num + 3] << 8) | (d[num + 4] << 16) | (d[num + 5] << 24);
				num5 = 6;
			}
			int num6 = num + num5;
			int num7 = num6 + num4;
			if (num7 > limit || num4 < 0)
			{
				break;
			}
			list.Add(new Tag(num3, num, num7, num6, num7));
			if (num3 == 0)
			{
				break;
			}
			num = num7;
		}
		return list;
	}

	internal static Dictionary<int, (int X0, int Y0, int X1, int Y1)> IndexShapeBounds(byte[] d, List<Tag> top)
	{
		Dictionary<int, (int, int, int, int)> dictionary = new Dictionary<int, (int, int, int, int)>();
		foreach (Tag item5 in top)
		{
			bool flag;
			switch (item5.Code)
			{
			case 2:
			case 22:
			case 32:
			case 83:
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag && item5.BodyEnd - item5.BodyStart >= 3)
			{
				int key = U16(d, item5.BodyStart);
				BitReader bitReader = new BitReader(d, item5.BodyStart + 2);
				int n = bitReader.ReadUB(5);
				int item = bitReader.ReadSB(n);
				int item2 = bitReader.ReadSB(n);
				int item3 = bitReader.ReadSB(n);
				int item4 = bitReader.ReadSB(n);
				dictionary[key] = (item, item3, item2, item4);
			}
		}
		return dictionary;
	}

	internal static Dictionary<int, Tag> IndexSprites(byte[] d, List<Tag> top)
	{
		Dictionary<int, Tag> dictionary = new Dictionary<int, Tag>();
		foreach (Tag item in top)
		{
			if (item.Code == 39 && item.BodyEnd - item.BodyStart >= 4)
			{
				dictionary[U16(d, item.BodyStart)] = item;
			}
		}
		return dictionary;
	}

	internal static (int, int, int, int)? SpriteContentRect(byte[] d, Tag sprite, Dictionary<int, (int X0, int Y0, int X1, int Y1)> shapeBounds, Dictionary<int, Tag> sprites, Dictionary<int, (int, int, int, int)?> memo, int depth)
	{
		if (depth > 4)
		{
			return null;
		}
		(int, int, int, int)? result = null;
		foreach (Tag item in Walk(d, sprite.BodyStart + 4, sprite.BodyEnd))
		{
			if (item.Code != 26)
			{
				continue;
			}
			Po2Info? po2Info = ParsePlaceObject2(d, item);
			if (po2Info.HasValue && po2Info.Value.CharId > 0)
			{
				Po2Info value = po2Info.Value;
				(int, int, int, int)? value2 = null;
				Tag value4;
				if (shapeBounds.TryGetValue(value.CharId, out (int, int, int, int) value3))
				{
					value2 = value3;
				}
				else if (sprites.TryGetValue(value.CharId, out value4) && !memo.TryGetValue(value.CharId, out value2))
				{
					memo[value.CharId] = null;
					value2 = SpriteContentRect(d, value4, shapeBounds, sprites, memo, depth + 1);
					memo[value.CharId] = value2;
				}
				if (value2.HasValue)
				{
					(int, int, int, int) tuple = TransformRect((X0: value2.Value.Item1, Y0: value2.Value.Item2, X1: value2.Value.Item3, Y1: value2.Value.Item4), value.Matrix);
					result = ((!result.HasValue) ? tuple : (Math.Min(result.Value.Item1, tuple.Item1), Math.Min(result.Value.Item2, tuple.Item2), Math.Max(result.Value.Item3, tuple.Item3), Math.Max(result.Value.Item4, tuple.Item4)));
				}
			}
		}
		return result;
	}

	internal static (int X0, int Y0, int X1, int Y1) TransformRect((int X0, int Y0, int X1, int Y1) r, (double A, double R0, double R1, double D, int Tx, int Ty) m)
	{
		double num = double.MaxValue;
		double num2 = double.MaxValue;
		double num3 = double.MinValue;
		double num4 = double.MinValue;
		(int, int)[] array = new (int, int)[4]
		{
			(r.X0, r.Y0),
			(r.X1, r.Y0),
			(r.X0, r.Y1),
			(r.X1, r.Y1)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(int, int) tuple = array[i];
			int item = tuple.Item1;
			int item2 = tuple.Item2;
			double val = m.A * (double)item + m.R1 * (double)item2 + (double)m.Tx;
			double val2 = m.R0 * (double)item + m.D * (double)item2 + (double)m.Ty;
			num = Math.Min(num, val);
			num3 = Math.Max(num3, val);
			num2 = Math.Min(num2, val2);
			num4 = Math.Max(num4, val2);
		}
		return (X0: (int)Math.Floor(num), Y0: (int)Math.Floor(num2), X1: (int)Math.Ceiling(num3), Y1: (int)Math.Ceiling(num4));
	}

	internal static Po2Info? ParsePlaceObject2(byte[] d, Tag t)
	{
		try
		{
			if (t.BodyEnd - t.BodyStart < 3)
			{
				return null;
			}
			int num = d[t.BodyStart];
			int depth = U16(d, t.BodyStart + 1);
			int i = t.BodyStart + 3;
			int charId = -1;
			if ((num & 2) != 0)
			{
				charId = U16(d, i);
				i += 2;
			}
			(double, double, double, double, int, int) matrix = (1.0, 0.0, 0.0, 1.0, 0, 0);
			if ((num & 4) != 0)
			{
				BitReader bitReader = new BitReader(d, i);
				double item = 1.0;
				double item2 = 1.0;
				double item3 = 0.0;
				double item4 = 0.0;
				if (bitReader.ReadUB(1) == 1)
				{
					int n = bitReader.ReadUB(5);
					item = (double)bitReader.ReadSB(n) / 65536.0;
					item2 = (double)bitReader.ReadSB(n) / 65536.0;
				}
				if (bitReader.ReadUB(1) == 1)
				{
					int n2 = bitReader.ReadUB(5);
					item3 = (double)bitReader.ReadSB(n2) / 65536.0;
					item4 = (double)bitReader.ReadSB(n2) / 65536.0;
				}
				int n3 = bitReader.ReadUB(5);
				int item5 = bitReader.ReadSB(n3);
				int item6 = bitReader.ReadSB(n3);
				matrix = (item, item3, item4, item2, item5, item6);
				i = bitReader.AlignedPos;
			}
			if ((num & 8) != 0)
			{
				BitReader bitReader2 = new BitReader(d, i);
				int num2 = bitReader2.ReadUB(1);
				int num3 = bitReader2.ReadUB(1);
				int n4 = bitReader2.ReadUB(4);
				int num4 = ((num3 == 1) ? 4 : 0) + ((num2 == 1) ? 4 : 0);
				for (int j = 0; j < num4; j++)
				{
					bitReader2.ReadSB(n4);
				}
				i = bitReader2.AlignedPos;
			}
			if ((num & 0x10) != 0)
			{
				i += 2;
			}
			string name = null;
			if ((num & 0x20) != 0)
			{
				int num5 = i;
				for (; i < t.BodyEnd && d[i] != 0; i++)
				{
				}
				name = Encoding.ASCII.GetString(d, num5, i - num5);
				i++;
			}
			return new Po2Info(num, depth, charId, matrix, name);
		}
		catch
		{
			return null;
		}
	}

	internal static int? ExportId(byte[] d, List<Tag> top, string name)
	{
		foreach (Tag item in top)
		{
			if (item.Code != 56)
			{
				continue;
			}
			int bodyStart = item.BodyStart;
			int num = U16(d, bodyStart);
			bodyStart += 2;
			for (int i = 0; i < num; i++)
			{
				if (bodyStart >= item.BodyEnd)
				{
					break;
				}
				int value = U16(d, bodyStart);
				bodyStart += 2;
				int num2 = bodyStart;
				for (; bodyStart < item.BodyEnd && d[bodyStart] != 0; bodyStart++)
				{
				}
				string text = Encoding.ASCII.GetString(d, num2, bodyStart - num2);
				bodyStart++;
				if (text.Equals(name, StringComparison.Ordinal))
				{
					return value;
				}
			}
		}
		return null;
	}

	internal static int? DisplayDepth(byte[] d, Tag t)
	{
		int num = t.BodyEnd - t.BodyStart;
		switch (t.Code)
		{
		case 26:
			if (num >= 3)
			{
				return U16(d, t.BodyStart + 1);
			}
			break;
		case 70:
			if (num >= 4)
			{
				return U16(d, t.BodyStart + 2);
			}
			break;
		case 4:
		case 5:
			if (num >= 4)
			{
				return U16(d, t.BodyStart + 2);
			}
			break;
		case 28:
			if (num >= 2)
			{
				return U16(d, t.BodyStart);
			}
			break;
		}
		return null;
	}

	internal static (int Start, int End) Po2MatrixSpan(byte[] d, Tag t)
	{
		int num = d[t.BodyStart];
		int num2 = t.BodyStart + 3 + (((num & 2) != 0) ? 2 : 0);
		if ((num & 4) == 0)
		{
			return (Start: num2, End: num2);
		}
		return (Start: num2, End: SkipMatrix(d, num2));
	}

	internal static int SkipMatrix(byte[] d, int p)
	{
		BitReader bitReader = new BitReader(d, p);
		if (bitReader.ReadUB(1) == 1)
		{
			int n = bitReader.ReadUB(5);
			bitReader.ReadSB(n);
			bitReader.ReadSB(n);
		}
		if (bitReader.ReadUB(1) == 1)
		{
			int n2 = bitReader.ReadUB(5);
			bitReader.ReadSB(n2);
			bitReader.ReadSB(n2);
		}
		int n3 = bitReader.ReadUB(5);
		bitReader.ReadSB(n3);
		bitReader.ReadSB(n3);
		return bitReader.AlignedPos;
	}

	internal static List<SolidFill>? ShapeSolidFills(byte[] d, Tag t)
	{
		if (t.Code != 32)
		{
			return null;
		}
		try
		{
			int end = t.BodyEnd;
			BitReader bitReader = new BitReader(d, t.BodyStart + 2);
			int n = bitReader.ReadUB(5);
			bitReader.ReadSB(n);
			bitReader.ReadSB(n);
			bitReader.ReadSB(n);
			bitReader.ReadSB(n);
			int alignedPos = bitReader.AlignedPos;
			List<int> styles = new List<int>();
			Dictionary<int, (int X0, int Y0, int X1, int Y1)> rects = new Dictionary<int, (int, int, int, int)>();
			alignedPos = ReadStyles(alignedPos);
			if (alignedPos < 0)
			{
				return null;
			}
			bitReader = new BitReader(d, alignedPos);
			int n2 = bitReader.ReadUB(4);
			int n3 = bitReader.ReadUB(4);
			int num = 0;
			int num2 = 0;
			int fi = 0;
			int fi2 = 0;
			while (true)
			{
				if (bitReader.BytePos >= end)
				{
					return null;
				}
				if (bitReader.ReadUB(1) == 0)
				{
					int num3 = bitReader.ReadUB(5);
					if (num3 == 0)
					{
						break;
					}
					if ((num3 & 1) != 0)
					{
						int n4 = bitReader.ReadUB(5);
						num = bitReader.ReadSB(n4);
						num2 = bitReader.ReadSB(n4);
					}
					if ((num3 & 2) != 0)
					{
						fi = bitReader.ReadUB(n2);
					}
					if ((num3 & 4) != 0)
					{
						fi2 = bitReader.ReadUB(n2);
					}
					if ((num3 & 8) != 0)
					{
						bitReader.ReadUB(n3);
					}
					if ((num3 & 0x10) != 0)
					{
						int num4 = ReadStyles(bitReader.AlignedPos);
						if (num4 < 0)
						{
							return null;
						}
						bitReader = new BitReader(d, num4);
						n2 = bitReader.ReadUB(4);
						n3 = bitReader.ReadUB(4);
					}
				}
				else if (bitReader.ReadUB(1) == 1)
				{
					int n5 = bitReader.ReadUB(4) + 2;
					int num5 = 0;
					int num6 = 0;
					if (bitReader.ReadUB(1) == 1)
					{
						num5 = bitReader.ReadSB(n5);
						num6 = bitReader.ReadSB(n5);
					}
					else if (bitReader.ReadUB(1) == 1)
					{
						num6 = bitReader.ReadSB(n5);
					}
					else
					{
						num5 = bitReader.ReadSB(n5);
					}
					Touch(fi, num, num2);
					Touch(fi2, num, num2);
					num += num5;
					num2 += num6;
					Touch(fi, num, num2);
					Touch(fi2, num, num2);
				}
				else
				{
					int n6 = bitReader.ReadUB(4) + 2;
					int num7 = bitReader.ReadSB(n6);
					int num8 = bitReader.ReadSB(n6);
					int num9 = bitReader.ReadSB(n6);
					int num10 = bitReader.ReadSB(n6);
					Touch(fi, num, num2);
					Touch(fi2, num, num2);
					num += num7;
					num2 += num8;
					Touch(fi, num, num2);
					Touch(fi2, num, num2);
					num += num9;
					num2 += num10;
					Touch(fi, num, num2);
					Touch(fi2, num, num2);
				}
			}
			return rects.Select((KeyValuePair<int, (int X0, int Y0, int X1, int Y1)> kv) => new SolidFill(kv.Key, d[kv.Key - 3], d[kv.Key - 2], d[kv.Key - 1], d[kv.Key], kv.Value)).ToList();
			int ReadStyles(int q)
			{
				styles = new List<int>();
				if (q >= end)
				{
					return -1;
				}
				int num11 = d[q++];
				if (num11 == 255)
				{
					num11 = U16(d, q);
					q += 2;
				}
				for (int i = 0; i < num11; i++)
				{
					if (q >= end)
					{
						return -1;
					}
					int num12 = d[q++];
					bool flag;
					switch (num12)
					{
					case 0:
						styles.Add(q + 3);
						q += 4;
						continue;
					case 16:
					case 18:
					case 19:
						flag = true;
						break;
					default:
						flag = false;
						break;
					}
					if (flag)
					{
						q = SkipMatrix(d, q);
						if (q >= end)
						{
							return -1;
						}
						int num13 = d[q++] & 0xF;
						q += num13 * 5;
						if (num12 == 19)
						{
							q += 2;
						}
						styles.Add(-1);
					}
					else
					{
						if ((uint)(num12 - 64) > 3u)
						{
							return -1;
						}
						q = SkipMatrix(d, q + 2);
						styles.Add(-1);
					}
				}
				if (q >= end)
				{
					return -1;
				}
				int num14 = d[q++];
				if (num14 == 255)
				{
					num14 = U16(d, q);
					q += 2;
				}
				q += num14 * 6;
				if (q >= end)
				{
					return -1;
				}
				return q;
			}
			void Touch(int num11, int px, int py)
			{
				if (num11 > 0 && num11 <= styles.Count && styles[num11 - 1] >= 0)
				{
					int key = styles[num11 - 1];
					rects[key] = (rects.TryGetValue(key, out (int, int, int, int) value) ? (Math.Min(value.Item1, px), Math.Min(value.Item2, py), Math.Max(value.Item3, px), Math.Max(value.Item4, py)) : (px, py, px, py));
				}
			}
		}
		catch
		{
			return null;
		}
	}

	internal static int SignedBits(int v)
	{
		if (v == 0)
		{
			return 2;
		}
		int i;
		for (i = 1; -(1L << i - 1) > v || v > (1L << i - 1) - 1; i++)
		{
		}
		return Math.Max(i, 2);
	}
}
