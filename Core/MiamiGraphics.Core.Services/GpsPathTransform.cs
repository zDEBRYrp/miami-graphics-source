using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Services.Billboards;

namespace MiamiGraphics.Core.Services;

public static class GpsPathTransform
{
	public sealed class Cell
	{
		public string Name = "";

		public byte[] Rsc7 = Array.Empty<byte>();

		public byte[] Data = Array.Empty<byte>();

		public int NodeAt;

		public int NodeCount;

		public int VehicleCount;

		public int LinkAt;

		public int LinkCount;
	}

	public sealed class Graph
	{
		public List<Cell> Cells = new List<Cell>();

		public int N;

		public float[] X = Array.Empty<float>();

		public float[] Y = Array.Empty<float>();

		public float[] Z = Array.Empty<float>();

		public byte[] F0 = Array.Empty<byte>();

		public byte[] F2 = Array.Empty<byte>();

		public byte[] Lc = Array.Empty<byte>();

		public int[] NodeCell = Array.Empty<int>();

		public int[] NodeOffset = Array.Empty<int>();

		public int[] LinkStart = Array.Empty<int>();

		public int[] LinkCount = Array.Empty<int>();

		public int L;

		public int[] LinkTarget = Array.Empty<int>();

		public byte[] LinkF0 = Array.Empty<byte>();

		public byte[] LinkF2 = Array.Empty<byte>();

		public int[] LinkCell = Array.Empty<int>();

		public int[] LinkOffset = Array.Empty<int>();

		public int[] LinkReverse = Array.Empty<int>();
	}

	public sealed record Flags(byte[] NodeF0, byte[] NodeF2, byte[] LinkF0);

	public sealed record Route(double LengthM, double EtaMin, double AgainstOneWayM, double NoGpsM, double OffroadM, float StartX, float StartY, float GoalX, float GoalY, List<(float X, float Y)> Points);

	public static readonly Regex YndName = new Regex("^nodes\\d+\\.ynd$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private const long SystemBase = 1342177280L;

	private static readonly (float X0, float Y0, float X1, float Y1)[] ClosedZones = new (float, float, float, float)[3]
	{
		(-3300f, 2800f, -1600f, 3500f),
		(-1900f, -3600f, -900f, -2500f),
		(1530f, 2440f, 1900f, 2780f)
	};

	private static readonly double[] SpeedKmh = new double[4] { 30.0, 50.0, 80.0, 110.0 };

	public static bool InClosedZone(float x, float y)
	{
		(float, float, float, float)[] closedZones = ClosedZones;
		for (int i = 0; i < closedZones.Length; i++)
		{
			(float, float, float, float) tuple = closedZones[i];
			if (x >= tuple.Item1 && x <= tuple.Item3 && y >= tuple.Item2 && y <= tuple.Item4)
			{
				return true;
			}
		}
		return false;
	}

	public static int LanesForward(byte linkF2)
	{
		return (linkF2 >> 5) & 7;
	}

	public static int LanesBackward(byte linkF2)
	{
		return (linkF2 >> 2) & 7;
	}

	private static Cell? ParseCell(string name, byte[] rsc7)
	{
		if (rsc7.Length <= 16 || BinaryPrimitives.ReadUInt32LittleEndian(rsc7) != 927159122)
		{
			return null;
		}
		byte[] array;
		try
		{
			array = ResourceEditor.Inflate(rsc7, 16);
		}
		catch
		{
			return null;
		}
		if (array.Length < 112)
		{
			return null;
		}
		Cell cell = new Cell
		{
			Name = name,
			Rsc7 = rsc7,
			Data = array
		};
		cell.NodeCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(24));
		cell.VehicleCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(28));
		cell.LinkCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(48));
		long num = (long)BinaryPrimitives.ReadUInt64LittleEndian(array.AsSpan(16));
		long num2 = (long)BinaryPrimitives.ReadUInt64LittleEndian(array.AsSpan(40));
		cell.NodeAt = (int)((cell.NodeCount > 0) ? (num - 1342177280) : 0);
		cell.LinkAt = (int)((cell.LinkCount > 0) ? (num2 - 1342177280) : 0);
		if (cell.NodeCount < 0 || cell.VehicleCount < 0 || cell.VehicleCount > cell.NodeCount || cell.LinkCount < 0)
		{
			return null;
		}
		if (cell.NodeCount > 0 && (cell.NodeAt < 0 || cell.NodeAt + (long)cell.NodeCount * 40L > array.Length))
		{
			return null;
		}
		if (cell.LinkCount > 0 && (cell.LinkAt < 0 || cell.LinkAt + (long)cell.LinkCount * 8L > array.Length))
		{
			return null;
		}
		return cell;
	}

	public static Graph Build(IReadOnlyDictionary<string, byte[]> ynd)
	{
		Graph graph = new Graph();
		foreach (KeyValuePair<string, byte[]> item in ynd.OrderBy((KeyValuePair<string, byte[]> k) => k.Key, StringComparer.OrdinalIgnoreCase))
		{
			if (YndName.IsMatch(Path.GetFileName(item.Key)))
			{
				Cell cell = ParseCell(item.Key, item.Value);
				if (cell != null)
				{
					graph.Cells.Add(cell);
				}
			}
		}
		int num = (graph.N = graph.Cells.Sum((Cell c) => c.VehicleCount));
		graph.X = new float[num];
		graph.Y = new float[num];
		graph.Z = new float[num];
		graph.F0 = new byte[num];
		graph.F2 = new byte[num];
		graph.Lc = new byte[num];
		graph.NodeCell = new int[num];
		graph.NodeOffset = new int[num];
		graph.LinkStart = new int[num];
		graph.LinkCount = new int[num];
		Dictionary<int, int> dictionary = new Dictionary<int, int>(num);
		int[] array = new int[num];
		int num2 = 0;
		int num3 = 0;
		for (int num4 = 0; num4 < graph.Cells.Count; num4++)
		{
			Cell cell2 = graph.Cells[num4];
			byte[] data = cell2.Data;
			int num5 = 0;
			while (num5 < cell2.VehicleCount)
			{
				int num6 = cell2.NodeAt + num5 * 40;
				int num7 = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(num6 + 16));
				int num8 = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(num6 + 18));
				dictionary[(num7 << 16) | num8] = num2;
				array[num2] = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(num6 + 26));
				graph.X[num2] = (float)BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(num6 + 28)) / 4f;
				graph.Y[num2] = (float)BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(num6 + 30)) / 4f;
				graph.Z[num2] = (float)BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(num6 + 34)) / 32f;
				graph.F0[num2] = data[num6 + 32];
				graph.F2[num2] = data[num6 + 36];
				graph.Lc[num2] = data[num6 + 37];
				graph.NodeCell[num2] = num4;
				graph.NodeOffset[num2] = num6;
				int num9 = data[num6 + 37] >> 3;
				if (array[num2] + num9 > cell2.LinkCount)
				{
					num9 = Math.Max(0, cell2.LinkCount - array[num2]);
				}
				graph.LinkCount[num2] = num9;
				num3 += num9;
				num5++;
				num2++;
			}
		}
		graph.L = num3;
		graph.LinkTarget = new int[num3];
		graph.LinkF0 = new byte[num3];
		graph.LinkF2 = new byte[num3];
		graph.LinkCell = new int[num3];
		graph.LinkOffset = new int[num3];
		graph.LinkReverse = new int[num3];
		int num10 = 0;
		for (int num11 = 0; num11 < num; num11++)
		{
			Cell cell3 = graph.Cells[graph.NodeCell[num11]];
			graph.LinkStart[num11] = num10;
			int num12 = 0;
			while (num12 < graph.LinkCount[num11])
			{
				int num13 = cell3.LinkAt + (array[num11] + num12) * 8;
				int num14 = BinaryPrimitives.ReadUInt16LittleEndian(cell3.Data.AsSpan(num13));
				int num15 = BinaryPrimitives.ReadUInt16LittleEndian(cell3.Data.AsSpan(num13 + 2));
				graph.LinkTarget[num10] = (dictionary.TryGetValue((num14 << 16) | num15, out var value) ? value : (-1));
				graph.LinkF0[num10] = cell3.Data[num13 + 4];
				graph.LinkF2[num10] = cell3.Data[num13 + 6];
				graph.LinkCell[num10] = graph.NodeCell[num11];
				graph.LinkOffset[num10] = num13;
				num12++;
				num10++;
			}
		}
		for (int num16 = 0; num16 < num; num16++)
		{
			int num17 = graph.LinkStart[num16];
			for (int num18 = num17 + graph.LinkCount[num16]; num17 < num18; num17++)
			{
				graph.LinkReverse[num17] = -1;
				int num19 = graph.LinkTarget[num17];
				if (num19 < 0)
				{
					continue;
				}
				int num20 = graph.LinkStart[num19];
				for (int num21 = num20 + graph.LinkCount[num19]; num20 < num21; num20++)
				{
					if (graph.LinkTarget[num20] == num16)
					{
						graph.LinkReverse[num17] = num20;
						break;
					}
				}
			}
		}
		return graph;
	}

	public static Flags Stock(Graph g)
	{
		return new Flags((byte[])g.F0.Clone(), (byte[])g.F2.Clone(), (byte[])g.LinkF0.Clone());
	}

	public static Flags Short(Graph g, bool keepClosed)
	{
		Flags flags = Stock(g);
		for (int i = 0; i < g.N; i++)
		{
			if (Water(i) || Closed(i))
			{
				continue;
			}
			if ((g.F2[i] & 1) != 0)
			{
				flags.NodeF2[i] = (byte)(g.F2[i] & -2);
				if ((g.F0[i] & 3) == 0)
				{
					flags.NodeF0[i] = (byte)(g.F0[i] | 2);
				}
			}
			int j = g.LinkStart[i];
			for (int num = j + g.LinkCount[i]; j < num; j++)
			{
				int num2 = g.LinkTarget[j];
				if (num2 >= 0 && !Water(num2) && !Closed(num2))
				{
					bool flag = LanesForward(g.LinkF2[j]) == 0;
					bool flag2 = LanesBackward(g.LinkF2[j]) == 0;
					if (flag != flag2)
					{
						flags.LinkF0[j] = (byte)(g.LinkF0[j] | 1);
					}
				}
			}
		}
		return flags;
		bool Closed(int v)
		{
			if (keepClosed)
			{
				return InClosedZone(g.X[v], g.Y[v]);
			}
			return false;
		}
		bool Water(int v)
		{
			return (g.F2[v] & 0x20) != 0;
		}
	}

	public static (int Nodes, int Links) CountChanges(Graph g, Flags f)
	{
		int num = 0;
		int num2 = 0;
		for (int i = 0; i < g.N; i++)
		{
			if (f.NodeF0[i] != g.F0[i] || f.NodeF2[i] != g.F2[i])
			{
				num++;
			}
		}
		for (int j = 0; j < g.L; j++)
		{
			if (f.LinkF0[j] != g.LinkF0[j])
			{
				num2++;
			}
		}
		return (Nodes: num, Links: num2);
	}

	public static Dictionary<string, byte[]> Write(Graph g, Flags f)
	{
		HashSet<int> hashSet = new HashSet<int>();
		Dictionary<int, byte[]> copies = new Dictionary<int, byte[]>();
		for (int i = 0; i < g.N; i++)
		{
			if (f.NodeF0[i] != g.F0[i] || f.NodeF2[i] != g.F2[i])
			{
				byte[] array = Data(g.NodeCell[i]);
				array[g.NodeOffset[i] + 32] = f.NodeF0[i];
				array[g.NodeOffset[i] + 36] = f.NodeF2[i];
				hashSet.Add(g.NodeCell[i]);
			}
		}
		for (int j = 0; j < g.L; j++)
		{
			if (f.LinkF0[j] != g.LinkF0[j])
			{
				Data(g.LinkCell[j])[g.LinkOffset[j] + 4] = f.LinkF0[j];
				hashSet.Add(g.LinkCell[j]);
			}
		}
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (int item in hashSet)
		{
			Cell cell = g.Cells[item];
			dictionary[cell.Name] = ResourceEditor.Deflate(cell.Rsc7.AsSpan(0, 16).ToArray(), copies[item]);
		}
		return dictionary;
		byte[] Data(int ci)
		{
			if (!copies.TryGetValue(ci, out byte[] value))
			{
				value = (byte[])g.Cells[ci].Data.Clone();
				copies[ci] = value;
			}
			return value;
		}
	}

	public static Route? FindRoute(Graph g, Flags f, float fx, float fy, float tx, float ty)
	{
		int num = Nearest(fx, fy);
		int goal = Nearest(tx, ty);
		if (num < 0 || goal < 0)
		{
			return null;
		}
		double[] array = new double[g.N];
		Array.Fill(array, double.MaxValue);
		int[] array2 = new int[g.N];
		int[] array3 = new int[g.N];
		Array.Fill(array2, -1);
		bool[] array4 = new bool[g.N];
		PriorityQueue<int, double> priorityQueue = new PriorityQueue<int, double>();
		array[num] = 0.0;
		priorityQueue.Enqueue(num, H(num));
		while (priorityQueue.Count > 0)
		{
			int num2 = priorityQueue.Dequeue();
			if (array4[num2])
			{
				continue;
			}
			array4[num2] = true;
			if (num2 == goal)
			{
				break;
			}
			double num3 = (((f.NodeF2[num2] & 0x40) != 0) ? 0.85 : 1.0);
			int i = g.LinkStart[num2];
			for (int num4 = i + g.LinkCount[num2]; i < num4; i++)
			{
				if (LinkOk(i))
				{
					int num5 = g.LinkTarget[i];
					double num6 = Math.Sqrt((double)(g.X[num5] - g.X[num2]) * (double)(g.X[num5] - g.X[num2]) + (double)(g.Y[num5] - g.Y[num2]) * (double)(g.Y[num5] - g.Y[num2])) * num3;
					double num7 = array[num2] + num6;
					if (num7 < array[num5])
					{
						array[num5] = num7;
						array2[num5] = num2;
						array3[num5] = i;
						priorityQueue.Enqueue(num5, num7 + H(num5));
					}
				}
			}
		}
		if (goal != num && array2[goal] < 0)
		{
			return null;
		}
		double num8 = 0.0;
		double num9 = 0.0;
		double num10 = 0.0;
		double num11 = 0.0;
		double num12 = 0.0;
		List<(float, float)> list = new List<(float, float)>();
		int num13 = goal;
		while (true)
		{
			list.Add((g.X[num13], g.Y[num13]));
			if (num13 == num || array2[num13] < 0)
			{
				break;
			}
			int num14 = array2[num13];
			int num15 = array3[num13];
			double num16 = g.X[num13] - g.X[num14];
			double num17 = g.Y[num13] - g.Y[num14];
			double num18 = g.Z[num13] - g.Z[num14];
			double num19 = Math.Sqrt(num16 * num16 + num17 * num17);
			num8 += Math.Sqrt(num16 * num16 + num17 * num17 + num18 * num18);
			double num20 = SpeedKmh[((g.Lc[num13] & 7) >> 1) & 3] * (((g.F0[num13] & 8) != 0) ? 0.5 : 1.0);
			num9 += num19 / (num20 / 3.6);
			if (LanesForward(g.LinkF2[num15]) == 0)
			{
				num10 += num19;
			}
			if ((g.F2[num13] & 1) != 0)
			{
				num11 += num19;
			}
			if ((g.F0[num13] & 8) != 0)
			{
				num12 += num19;
			}
			num13 = array2[num13];
		}
		list.Reverse();
		return new Route(num8, num9 / 60.0, num10, num11, num12, g.X[num], g.Y[num], g.X[goal], g.Y[goal], list);
		double H(int v)
		{
			return Math.Sqrt((double)(g.X[v] - g.X[goal]) * (double)(g.X[v] - g.X[goal]) + (double)(g.Y[v] - g.Y[goal]) * (double)(g.Y[v] - g.Y[goal])) * 0.8;
		}
		bool Leaves(int v)
		{
			int j = g.LinkStart[v];
			for (int num21 = j + g.LinkCount[v]; j < num21; j++)
			{
				if (LinkOk(j))
				{
					return true;
				}
			}
			return false;
		}
		bool LinkOk(int a)
		{
			int num21 = g.LinkTarget[a];
			if (num21 < 0 || !Usable(num21))
			{
				return false;
			}
			if (LanesForward(g.LinkF2[a]) > 0 || (f.LinkF0[a] & 1) != 0)
			{
				return true;
			}
			int num22 = g.LinkReverse[a];
			if (num22 >= 0)
			{
				return (f.LinkF0[num22] & 1) != 0;
			}
			return false;
		}
		int Nearest(float x, float y)
		{
			int result = -1;
			double num21 = double.MaxValue;
			for (int j = 0; j < g.N; j++)
			{
				if (Usable(j))
				{
					double num22 = (double)(g.X[j] - x) * (double)(g.X[j] - x) + (double)(g.Y[j] - y) * (double)(g.Y[j] - y);
					if (num22 < num21 && Leaves(j))
					{
						num21 = num22;
						result = j;
					}
				}
			}
			return result;
		}
		bool Usable(int v)
		{
			if ((f.NodeF2[v] & 1) == 0)
			{
				return (f.NodeF2[v] & 0x20) == 0;
			}
			return false;
		}
	}

	public static byte[] RenderRoads(Graph g, double x0, double y0, double x1, double y1, int w, int h)
	{
		float[] a = new float[w * h];
		double num = (double)w / (x1 - x0);
		double num2 = (double)h / (y1 - y0);
		for (int i = 0; i < g.N; i++)
		{
			if ((g.F2[i] & 0x20) != 0)
			{
				continue;
			}
			double num3 = ((double)g.X[i] - x0) * num;
			double num4 = (y1 - (double)g.Y[i]) * num2;
			int j = g.LinkStart[i];
			for (int num5 = j + g.LinkCount[i]; j < num5; j++)
			{
				int num6 = g.LinkTarget[j];
				if (num6 < 0 || (g.F2[num6] & 0x20) != 0 || (g.LinkReverse[j] >= 0 && num6 < i))
				{
					continue;
				}
				double num7 = ((double)g.X[num6] - x0) * num;
				double num8 = (y1 - (double)g.Y[num6]) * num2;
				if ((!(num3 < -2.0) || !(num7 < -2.0)) && (!(num3 > (double)(w + 2)) || !(num7 > (double)(w + 2))) && (!(num4 < -2.0) || !(num8 < -2.0)) && (!(num4 > (double)(h + 2)) || !(num8 > (double)(h + 2))))
				{
					bool num9 = (g.F2[i] & 0x40) != 0 && (g.F2[num6] & 0x40) != 0;
					bool flag = (g.F2[i] & 1) != 0 || (g.F2[num6] & 1) != 0;
					float num10;
					if (num9)
					{
						num10 = 0.85f;
					}
					else
					{
						num10 = (flag ? 0.3f : 0.55f);
					}
					double num11 = Math.Sqrt((num7 - num3) * (num7 - num3) + (num8 - num4) * (num8 - num4));
					int num12 = Math.Max(1, (int)Math.Ceiling(num11 / 0.6));
					for (int k = 0; k <= num12; k++)
					{
						double num13 = (double)k / (double)num12;
						Splat(num3 + (num7 - num3) * num13, num4 + (num8 - num4) * num13, num10 * 0.6f);
					}
				}
			}
		}
		byte[] array = new byte[w * h * 4];
		for (int l = 0; l < a.Length; l++)
		{
			array[l * 4] = byte.MaxValue;
			array[l * 4 + 1] = byte.MaxValue;
			array[l * 4 + 2] = byte.MaxValue;
			array[l * 4 + 3] = (byte)Math.Round(255f * Math.Min(1f, a[l]));
		}
		return array;
		void Put(int num14, int num15, float v)
		{
			if ((uint)num14 < (uint)w && (uint)num15 < (uint)h)
			{
				int num16 = num15 * w + num14;
				a[num16] = Math.Min(1f, a[num16] + v);
			}
		}
		void Splat(double px, double py, float v)
		{
			int num14 = (int)Math.Floor(px);
			int num15 = (int)Math.Floor(py);
			double num16 = px - (double)num14;
			double num17 = py - (double)num15;
			Put(num14, num15, v * (float)((1.0 - num16) * (1.0 - num17)));
			Put(num14 + 1, num15, v * (float)(num16 * (1.0 - num17)));
			Put(num14, num15 + 1, v * (float)((1.0 - num16) * num17));
			Put(num14 + 1, num15 + 1, v * (float)(num16 * num17));
		}
	}
}
