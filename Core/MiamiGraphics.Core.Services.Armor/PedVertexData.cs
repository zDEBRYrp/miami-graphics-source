using System;
using System.IO;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

internal static class PedVertexData
{
	public static bool Has(VertexDeclaration decl, VertexSemantics s)
	{
		return ((decl.Flags >> (int)s) & 1) == 1;
	}

	public static int Offset(VertexDeclaration decl, VertexSemantics s)
	{
		if (!Has(decl, s))
		{
			return -1;
		}
		return decl.GetComponentOffset((int)s);
	}

	public static VertexComponentType Type(VertexDeclaration decl, VertexSemantics s)
	{
		return decl.GetComponentType((int)s);
	}

	public static Vector3 Position(VertexData vd, int v)
	{
		return ReadFloat3(vd, v, VertexSemantics.Position);
	}

	public static Vector3 Normal(VertexData vd, int v)
	{
		if (!Has(vd.Info, VertexSemantics.Normal))
		{
			return Vector3.UnitZ;
		}
		return ReadFloat3(vd, v, VertexSemantics.Normal);
	}

	public static Vector2 Uv0(VertexData vd, int v)
	{
		int num = Offset(vd.Info, VertexSemantics.TexCoord0);
		if (num < 0)
		{
			return Vector2.Zero;
		}
		RequireType(vd.Info, VertexSemantics.TexCoord0, VertexComponentType.Float2);
		int num2 = v * vd.VertexStride + num;
		return new Vector2(BitConverter.ToSingle(vd.VertexBytes, num2), BitConverter.ToSingle(vd.VertexBytes, num2 + 4));
	}

	public static void SetUv0(VertexData vd, int v, Vector2 uv)
	{
		int num = Offset(vd.Info, VertexSemantics.TexCoord0);
		if (num < 0)
		{
			throw new InvalidDataException("У геометрии нет TexCoord0.");
		}
		RequireType(vd.Info, VertexSemantics.TexCoord0, VertexComponentType.Float2);
		int num2 = v * vd.VertexStride + num;
		WriteFloat(vd.VertexBytes, num2, uv.X);
		WriteFloat(vd.VertexBytes, num2 + 4, uv.Y);
	}

	public static (byte[] Bones, byte[] Weights) Blend(VertexData vd, int v)
	{
		byte[] array = new byte[4];
		byte[] array2 = new byte[4];
		int num = Offset(vd.Info, VertexSemantics.BlendIndices);
		int num2 = Offset(vd.Info, VertexSemantics.BlendWeights);
		if (num >= 0)
		{
			Buffer.BlockCopy(vd.VertexBytes, v * vd.VertexStride + num, array, 0, 4);
		}
		if (num2 >= 0)
		{
			Buffer.BlockCopy(vd.VertexBytes, v * vd.VertexStride + num2, array2, 0, 4);
		}
		return (Bones: array, Weights: array2);
	}

	private static Vector3 ReadFloat3(VertexData vd, int v, VertexSemantics s)
	{
		int num = Offset(vd.Info, s);
		if (num < 0)
		{
			throw new InvalidDataException($"У геометрии нет {s}.");
		}
		RequireType(vd.Info, s, VertexComponentType.Float3);
		int num2 = v * vd.VertexStride + num;
		return new Vector3(BitConverter.ToSingle(vd.VertexBytes, num2), BitConverter.ToSingle(vd.VertexBytes, num2 + 4), BitConverter.ToSingle(vd.VertexBytes, num2 + 8));
	}

	private static void RequireType(VertexDeclaration decl, VertexSemantics s, VertexComponentType want)
	{
		VertexComponentType vertexComponentType = Type(decl, s);
		if (vertexComponentType != want)
		{
			throw new InvalidDataException($"{s} в декларации 0x{decl.Flags:X} имеет тип {vertexComponentType}, ожидался {want}.");
		}
	}

	public static void WriteFloat(byte[] b, int at, float f)
	{
		if (at < 0 || at + 4 > b.Length)
		{
			throw new IndexOutOfRangeException($"Запись за концом вершинного буфера ({at}).");
		}
		BitConverter.TryWriteBytes(b.AsSpan(at, 4), f);
	}

	public static void Write(byte[] dst, int at, VertexComponentType type, Vector4 value, VertexSemantics s, uint declFlags)
	{
		switch (type)
		{
		case VertexComponentType.Float:
			WriteFloat(dst, at, value.X);
			break;
		case VertexComponentType.Float2:
			WriteFloat(dst, at, value.X);
			WriteFloat(dst, at + 4, value.Y);
			break;
		case VertexComponentType.Float3:
			WriteFloat(dst, at, value.X);
			WriteFloat(dst, at + 4, value.Y);
			WriteFloat(dst, at + 8, value.Z);
			break;
		case VertexComponentType.Float4:
			WriteFloat(dst, at, value.X);
			WriteFloat(dst, at + 4, value.Y);
			WriteFloat(dst, at + 8, value.Z);
			WriteFloat(dst, at + 12, value.W);
			break;
		case VertexComponentType.UByte4:
		case VertexComponentType.Colour:
			if (at < 0 || at + 4 > dst.Length)
			{
				throw new IndexOutOfRangeException($"Запись за концом вершинного буфера ({at}).");
			}
			dst[at] = ToByte(value.X);
			dst[at + 1] = ToByte(value.Y);
			dst[at + 2] = ToByte(value.Z);
			dst[at + 3] = ToByte(value.W);
			break;
		default:
			throw new NotSupportedException($"Декларация 0x{declFlags:X}: {s} типа {type} не пишется.");
		}
	}

	private static byte ToByte(float v)
	{
		return (byte)Math.Clamp((int)Math.Round(v), 0, 255);
	}

	public static ushort[] Indices(DrawableGeometry g)
	{
		return g.IndexBuffer?.Indices ?? throw new InvalidDataException("У геометрии нет индексного буфера.");
	}

	public static int VertexCount(DrawableGeometry g)
	{
		return g.VertexData?.VertexCount ?? 0;
	}
}
