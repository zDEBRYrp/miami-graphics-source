using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace MiamiGraphics.Core.Services.Vegetation.Formats;

public sealed class GrassMap
{
	public const int BatchBytes = 96;

	public const int InstanceBytes = 16;

	private const int MapGrassList = 208;

	private static readonly uint BatchType = 2085051229u;

	private static readonly uint InstanceType = 3985044770u;

	private readonly List<(uint Type, long DataAt, int Length)> _blocks = new List<(uint, long, int)>();

	private readonly List<GrassBatch> _batches = new List<GrassBatch>();

	private readonly List<(long At, int Count)[]> _segments = new List<(long, int)[]>();

	public Rsc7Resource Resource { get; }

	public IReadOnlyList<GrassBatch> Batches => _batches;

	public bool Changed { get; private set; }

	public long Instances
	{
		get
		{
			long num = 0L;
			foreach (GrassBatch batch in _batches)
			{
				num += batch.Count;
			}
			return num;
		}
	}

	private Span<byte> D => Resource.Data;

	private GrassMap(Rsc7Resource res)
	{
		Resource = res;
	}

	public static GrassMap Open(byte[] rsc7)
	{
		return Open(Rsc7Resource.Open(rsc7));
	}

	public static GrassMap Open(Rsc7Resource res)
	{
		GrassMap grassMap = new GrassMap(res);
		grassMap.Parse();
		return grassMap;
	}

	private void Parse()
	{
		byte[] data = Resource.Data;
		long num = Resource.Offset(1342177280uL);
		if (num < 0 || num + 80 > data.Length)
		{
			throw new InvalidDataException("Карта травы: нет корня Meta.");
		}
		int num2 = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan((int)num + 28));
		long num3 = Resource.Offset(BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan((int)num + 48)));
		int num4 = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan((int)num + 76));
		if (num3 < 0 || num4 <= 0)
		{
			throw new InvalidDataException("Карта травы: нет таблицы блоков Meta.");
		}
		for (int i = 0; i < num4; i++)
		{
			int num5 = (int)num3 + i * 16;
			uint item = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(num5));
			int item2 = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(num5 + 4));
			long item3 = Resource.Offset(BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(num5 + 8)));
			_blocks.Add((item, item3, item2));
		}
		if (num2 < 1 || num2 > _blocks.Count || _blocks[num2 - 1].DataAt < 0)
		{
			throw new InvalidDataException("Карта травы: нет блока CMapData.");
		}
		long item4 = _blocks[num2 - 1].DataAt;
		ulong num6 = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan((int)item4 + 208));
		int num7 = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan((int)item4 + 208 + 8));
		if (num7 == 0 || num6 == 0L)
		{
			return;
		}
		(long At, int Count)[]? array = Segments(num6, num7, 96, BatchType) ?? throw new InvalidDataException("Карта травы: список пачек не разобран.");
		int num8 = 0;
		(long, int)[] array2 = array;
		for (int j = 0; j < array2.Length; j++)
		{
			(long, int) tuple = array2[j];
			long item5 = tuple.Item1;
			int item6 = tuple.Item2;
			int num9 = 0;
			while (num9 < item6)
			{
				long num10 = item5 + (long)num9 * 96L;
				Span<byte> span = data.AsSpan((int)num10, 96);
				GrassBatch grassBatch = new GrassBatch
				{
					Index = num8,
					At = num10,
					Min = ReadVec3(span, 0),
					Max = ReadVec3(span, 16),
					ScaleRange = ReadVec3(span, 32),
					Archetype = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(48)),
					LodDist = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(52)),
					LodFadeStartDist = BinaryPrimitives.ReadSingleLittleEndian(span.Slice(56)),
					LodInstFadeRange = BinaryPrimitives.ReadSingleLittleEndian(span.Slice(60)),
					OrientToTerrain = BinaryPrimitives.ReadSingleLittleEndian(span.Slice(64)),
					ListPointer = BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(72)),
					Count = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(80)),
					Capacity = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(82))
				};
				(long, int)[] item7 = ((grassBatch.Count == 0) ? Array.Empty<(long, int)>() : (Segments(grassBatch.ListPointer, grassBatch.Count, 16, InstanceType) ?? throw new InvalidDataException($"Карта травы: травинки пачки {num8} не разобраны.")));
				_batches.Add(grassBatch);
				_segments.Add(item7);
				num9++;
				num8++;
			}
		}
	}

	private (long At, int Count)[]? Segments(ulong pointer, int count, int itemSize, uint type)
	{
		int num = (int)(pointer & 0xFFF) - 1;
		int num2 = (int)((pointer >> 12) & 0xFFFFF);
		if (num < 0 || num >= _blocks.Count)
		{
			return null;
		}
		List<(long, int)> list = new List<(long, int)>();
		int num3 = count;
		int num4 = num2 / itemSize;
		while (num3 > 0)
		{
			if (num >= _blocks.Count)
			{
				return null;
			}
			var (num5, num6, num7) = _blocks[num];
			if (num6 < 0 || num5 != type)
			{
				return null;
			}
			int num8 = num7 / itemSize - num4;
			if (num8 <= 0)
			{
				return null;
			}
			int num9 = Math.Min(num8, num3);
			long num10 = num6 + (long)num4 * (long)itemSize;
			if (num10 + (long)num9 * (long)itemSize > Resource.Data.Length)
			{
				return null;
			}
			list.Add((num10, num9));
			num3 -= num9;
			num4 = 0;
			num++;
		}
		return list.ToArray();
	}

	private static Vector3 ReadVec3(ReadOnlySpan<byte> s, int at)
	{
		return new Vector3(BinaryPrimitives.ReadSingleLittleEndian(s.Slice(at)), BinaryPrimitives.ReadSingleLittleEndian(s.Slice(at + 4)), BinaryPrimitives.ReadSingleLittleEndian(s.Slice(at + 8)));
	}

	private static void WriteVec3(Span<byte> s, int at, Vector3 v)
	{
		BinaryPrimitives.WriteSingleLittleEndian(s.Slice(at), v.X);
		BinaryPrimitives.WriteSingleLittleEndian(s.Slice(at + 4), v.Y);
		BinaryPrimitives.WriteSingleLittleEndian(s.Slice(at + 8), v.Z);
	}

	private long InstanceAt(int batch, int i)
	{
		(long At, int Count)[] array = _segments[batch];
		if ((uint)i >= (uint)_batches[batch].Count)
		{
			throw new ArgumentOutOfRangeException("i");
		}
		(long, int)[] array2 = array;
		for (int j = 0; j < array2.Length; j++)
		{
			var (num, num2) = array2[j];
			if (i < num2)
			{
				return num + (long)i * 16L;
			}
			i -= num2;
		}
		throw new ArgumentOutOfRangeException("i");
	}

	public GrassInstance Instance(int batch, int i)
	{
		Span<byte> span = D.Slice((int)InstanceAt(batch, i), 16);
		return new GrassInstance(BinaryPrimitives.ReadUInt16LittleEndian(span), BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(2)), BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(4)), span[6], span[7], span[8], span[9], span[10], span[11], span[12]);
	}

	public IEnumerable<GrassInstance> InstancesOf(int batch)
	{
		int n = _batches[batch].Count;
		for (int i = 0; i < n; i++)
		{
			yield return Instance(batch, i);
		}
	}

	public byte[] InstanceBytesOf(int batch, int i)
	{
		Span<byte> span = D;
		span = span.Slice((int)InstanceAt(batch, i), 16);
		return span.ToArray();
	}

	public void SetColour(int batch, int i, byte r, byte g, byte b)
	{
		Span<byte> span = D.Slice((int)InstanceAt(batch, i) + 8, 3);
		if (span[0] != r || span[1] != g || span[2] != b)
		{
			span[0] = r;
			span[1] = g;
			span[2] = b;
			Changed = true;
		}
	}

	public int Compact(int batch, Func<int, bool> keep)
	{
		GrassBatch grassBatch = _batches[batch];
		int count = grassBatch.Count;
		int num = 0;
		Span<byte> destination = stackalloc byte[16];
		Span<byte> span;
		for (int i = 0; i < count; i++)
		{
			if (keep(i))
			{
				if (num != i)
				{
					span = D;
					span = span.Slice((int)InstanceAt(batch, i), 16);
					span.CopyTo(destination);
					span = D;
					destination.CopyTo(span.Slice((int)InstanceAt(batch, num), 16));
				}
				num++;
			}
		}
		if (num == count)
		{
			return count;
		}
		span = D;
		BinaryPrimitives.WriteUInt16LittleEndian(span.Slice((int)grassBatch.At + 80), (ushort)num);
		grassBatch.Count = num;
		Changed = true;
		return num;
	}

	public void SetScaleRange(int batch, Vector3 range)
	{
		GrassBatch grassBatch = _batches[batch];
		if (!(grassBatch.ScaleRange == range))
		{
			WriteVec3(D.Slice((int)grassBatch.At, 96), 32, range);
			grassBatch.ScaleRange = range;
			Changed = true;
		}
	}

	public void SetLod(int batch, uint lodDist, float fadeStart, float fadeRange)
	{
		GrassBatch grassBatch = _batches[batch];
		if (grassBatch.LodDist != lodDist || grassBatch.LodFadeStartDist != fadeStart || grassBatch.LodInstFadeRange != fadeRange)
		{
			Span<byte> span = D.Slice((int)grassBatch.At, 96);
			BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(52), lodDist);
			BinaryPrimitives.WriteSingleLittleEndian(span.Slice(56), fadeStart);
			BinaryPrimitives.WriteSingleLittleEndian(span.Slice(60), fadeRange);
			grassBatch.LodDist = lodDist;
			grassBatch.LodFadeStartDist = fadeStart;
			grassBatch.LodInstFadeRange = fadeRange;
			Changed = true;
		}
	}

	public void SetArchetype(int batch, uint archetype)
	{
		GrassBatch grassBatch = _batches[batch];
		if (grassBatch.Archetype != archetype)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(D.Slice((int)grassBatch.At + 48), archetype);
			grassBatch.Archetype = archetype;
			Changed = true;
		}
	}

	public byte[] Finish(int level = 6)
	{
		return Resource.Finish(level);
	}
}
