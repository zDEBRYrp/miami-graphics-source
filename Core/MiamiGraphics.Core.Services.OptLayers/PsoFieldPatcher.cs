using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MiamiGraphics.Core.Services.OptLayers;

public static class PsoFieldPatcher
{
	public enum FieldType : byte
	{
		Bool = 0,
		SByte = 1,
		UByte = 2,
		SShort = 3,
		UShort = 4,
		SInt = 5,
		UInt = 6,
		Float = 7,
		String = 11,
		Enum = 14,
		Flags = 15
	}

	private sealed record Field(uint Hash, byte Type, int Offset);

	private sealed record Struct(uint Hash, int Length, IReadOnlyList<Field> Fields);

	private sealed record Block(uint StructHash, int Offset, int Length);

	private sealed class Layout
	{
		public int PsinStart = -1;

		public int ChksStart = -1;

		public readonly Dictionary<uint, Struct> Structs = new Dictionary<uint, Struct>();

		public readonly List<Block> Blocks = new List<Block>();
	}

	private const uint PSIN = 1347635534u;

	private const uint PMAP = 1347240272u;

	private const uint PSCH = 1347633992u;

	private const uint CHKS = 1128811347u;

	private const uint ChecksumSeed = 1068265765u;

	public static bool IsPso(byte[] data)
	{
		if (data.Length >= 8)
		{
			return BinaryPrimitives.ReadUInt32BigEndian(data) == 1347635534;
		}
		return false;
	}

	public static uint LiteralHash(string s)
	{
		uint num = 0u;
		byte[] bytes = Encoding.ASCII.GetBytes(s);
		foreach (byte b in bytes)
		{
			num += b;
			num += num << 10;
			num ^= num >> 6;
		}
		num += num << 3;
		num ^= num >> 11;
		return num + (num << 15);
	}

	private static Layout Parse(byte[] d)
	{
		if (!IsPso(d))
		{
			throw new OptLayerException(OptLayerError.Unreadable, "pso", "not PSIN");
		}
		Layout layout = new Layout();
		int num = -1;
		int num2 = -1;
		int num4;
		for (int i = 0; i + 8 <= d.Length; i += num4)
		{
			uint num3 = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(i));
			num4 = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(i + 4));
			if (num4 < 8 || i + num4 > d.Length)
			{
				throw new OptLayerException(OptLayerError.Unreadable, "pso", $"section {num3:X8}");
			}
			switch (num3)
			{
			case 1347635534u:
				layout.PsinStart = i;
				break;
			case 1347240272u:
				num = i;
				break;
			case 1347633992u:
				num2 = i;
				break;
			case 1128811347u:
				layout.ChksStart = i;
				break;
			}
		}
		if (layout.PsinStart < 0 || num < 0 || num2 < 0)
		{
			throw new OptLayerException(OptLayerError.Unreadable, "pso", "sections");
		}
		uint num5 = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(num2 + 8));
		for (int j = 0; j < num5; j++)
		{
			int num6 = num2 + 12 + j * 8;
			uint num7 = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(num6));
			int num8 = num2 + BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(num6 + 4));
			uint num9 = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(num8));
			if (num9 >> 24 == 0)
			{
				int num10 = (int)(num9 & 0xFFFF);
				int length = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(num8 + 4));
				List<Field> list = new List<Field>(num10);
				for (int k = 0; k < num10; k++)
				{
					int num11 = num8 + 12 + k * 12;
					list.Add(new Field(BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(num11)), d[num11 + 4], BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(num11 + 6))));
				}
				layout.Structs[num7] = new Struct(num7, length, list);
			}
		}
		short num12 = BinaryPrimitives.ReadInt16BigEndian(d.AsSpan(num + 12));
		for (int l = 0; l < num12; l++)
		{
			int num13 = num + 16 + l * 16;
			layout.Blocks.Add(new Block(BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(num13)), BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(num13 + 4)), BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(num13 + 12))));
		}
		return layout;
	}

	private static Struct FindStruct(Layout l, string name)
	{
		if (l.Structs.TryGetValue(LiteralHash(name), out Struct value))
		{
			return value;
		}
		if (l.Structs.TryGetValue(LiteralHash(name.ToLowerInvariant()), out value))
		{
			return value;
		}
		throw new OptLayerException(OptLayerError.NothingMatched, name);
	}

	private static Field FindField(Struct s, string structName, string name)
	{
		uint lit = LiteralHash(name);
		uint low = LiteralHash(name.ToLowerInvariant());
		return s.Fields.FirstOrDefault((Field f) => f.Hash == lit) ?? s.Fields.FirstOrDefault((Field f) => f.Hash == low) ?? throw new OptLayerException(OptLayerError.NothingMatched, structName + "." + name);
	}

	public static int CountInstances(byte[] pso, string structName)
	{
		Layout layout = Parse(pso);
		Struct s = FindStruct(layout, structName);
		if (s.Length > 0)
		{
			return layout.Blocks.Where((Block b) => b.StructHash == s.Hash).Sum((Block b) => b.Length / s.Length);
		}
		return 0;
	}

	public static IReadOnlyList<double> ReadField(byte[] pso, string structName, string field)
	{
		Layout layout = Parse(pso);
		Struct s = FindStruct(layout, structName);
		Field field2 = FindField(s, structName, field);
		List<double> list = new List<double>();
		foreach (Block item in layout.Blocks.Where((Block b) => b.StructHash == s.Hash))
		{
			for (int num = 0; num + s.Length <= item.Length; num += s.Length)
			{
				list.Add(ReadValue(pso, layout.PsinStart + item.Offset + num + field2.Offset, field2.Type));
			}
		}
		return list;
	}

	public static (byte[] Bytes, int Changed, int Instances) Patch(byte[] pso, string structName, IReadOnlyDictionary<string, double> values)
	{
		Layout layout = Parse(pso);
		Struct s = FindStruct(layout, structName);
		if (s.Length <= 0)
		{
			throw new OptLayerException(OptLayerError.Unreadable, structName, "length");
		}
		List<(Field, double)> list = values.Select((KeyValuePair<string, double> p) => (Field: FindField(s, structName, p.Key), Value: p.Value)).ToList();
		byte[] array = (byte[])pso.Clone();
		int num = 0;
		int num2 = 0;
		foreach (Block item3 in layout.Blocks.Where((Block b) => b.StructHash == s.Hash))
		{
			for (int num3 = 0; num3 + s.Length <= item3.Length; num3 += s.Length)
			{
				num2++;
				bool flag = false;
				foreach (var item4 in list)
				{
					Field item = item4.Item1;
					double item2 = item4.Item2;
					int num4 = layout.PsinStart + item3.Offset + num3 + item.Offset;
					if (num4 < 0 || num4 + Size(item.Type) > array.Length)
					{
						throw new OptLayerException(OptLayerError.Unreadable, structName, "offset");
					}
					if (ReadValue(array, num4, item.Type) != item2)
					{
						WriteValue(array, num4, item.Type, item2);
						flag = true;
					}
				}
				if (flag)
				{
					num++;
				}
			}
		}
		if (num2 == 0)
		{
			throw new OptLayerException(OptLayerError.NothingMatched, structName);
		}
		if (num > 0)
		{
			UpdateChecksum(array, layout.ChksStart);
		}
		return (Bytes: array, Changed: num, Instances: num2);
	}

	private static int Size(byte type)
	{
		switch (type)
		{
		case 0:
		case 1:
		case 2:
		case 14:
			return 1;
		case 3:
		case 4:
			return 2;
		default:
			return 4;
		}
	}

	private static double ReadValue(byte[] d, int at, byte type)
	{
		float num;
		switch (type)
		{
		case 0:
		case 2:
		case 14:
			num = (int)d[at];
			break;
		case 1:
			num = (sbyte)d[at];
			break;
		case 3:
			num = BinaryPrimitives.ReadInt16BigEndian(d.AsSpan(at));
			break;
		case 4:
			num = (int)BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(at));
			break;
		case 5:
			num = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(at));
			break;
		case 7:
			num = BinaryPrimitives.ReadSingleBigEndian(d.AsSpan(at));
			break;
		case 6:
		case 11:
		case 15:
			num = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(at));
			break;
		default:
			throw new OptLayerException(OptLayerError.Unreadable, "pso", $"type {type:X2}");
		}
		return num;
	}

	private static void WriteValue(byte[] d, int at, byte type, double v)
	{
		switch (type)
		{
		case 0:
			d[at] = ((v != 0.0) ? ((byte)1) : ((byte)0));
			break;
		case 2:
		case 14:
			d[at] = (byte)v;
			break;
		case 1:
			d[at] = (byte)(sbyte)v;
			break;
		case 3:
			BinaryPrimitives.WriteInt16BigEndian(d.AsSpan(at), (short)v);
			break;
		case 4:
			BinaryPrimitives.WriteUInt16BigEndian(d.AsSpan(at), (ushort)v);
			break;
		case 5:
			BinaryPrimitives.WriteInt32BigEndian(d.AsSpan(at), (int)v);
			break;
		case 7:
			BinaryPrimitives.WriteSingleBigEndian(d.AsSpan(at), (float)v);
			break;
		case 6:
		case 11:
		case 15:
			BinaryPrimitives.WriteUInt32BigEndian(d.AsSpan(at), (uint)v);
			break;
		default:
			throw new OptLayerException(OptLayerError.Unreadable, "pso", $"type {type:X2}");
		}
	}

	public static uint ComputeChecksum(byte[] d, int chksStart)
	{
		byte[] array = (byte[])d.Clone();
		if (chksStart >= 0)
		{
			Array.Clear(array, chksStart + 8, 8);
		}
		uint num = 1068265765u;
		byte[] array2 = array;
		foreach (byte b in array2)
		{
			num += (uint)(sbyte)b;
			num += num << 10;
			num ^= num >> 6;
		}
		num += num << 3;
		num ^= num >> 11;
		return num + (num << 15);
	}

	public static uint? StoredChecksum(byte[] d)
	{
		Layout layout = Parse(d);
		if (layout.ChksStart >= 0)
		{
			return BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(layout.ChksStart + 12));
		}
		return null;
	}

	public static bool ChecksumValid(byte[] d)
	{
		Layout layout = Parse(d);
		if (layout.ChksStart < 0)
		{
			return true;
		}
		return BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(layout.ChksStart + 12)) == ComputeChecksum(d, layout.ChksStart);
	}

	private static void UpdateChecksum(byte[] d, int chksStart)
	{
		if (chksStart >= 0)
		{
			uint value = ComputeChecksum(d, chksStart);
			BinaryPrimitives.WriteUInt32BigEndian(d.AsSpan(chksStart + 8), (uint)d.Length);
			BinaryPrimitives.WriteUInt32BigEndian(d.AsSpan(chksStart + 12), value);
		}
	}
}
