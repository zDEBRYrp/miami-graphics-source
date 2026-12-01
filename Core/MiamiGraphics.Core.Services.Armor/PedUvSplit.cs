using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using MiamiGraphics.Core.Gunsmith;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public static class PedUvSplit
{
	internal sealed class Island
	{
		public int Id;

		public readonly List<int> Tris = new List<int>();

		public readonly List<int> Verts = new List<int>();

		public Vector2 Min = new Vector2(float.MaxValue);

		public Vector2 Max = new Vector2(float.MinValue);

		public Vector2 Tile;

		public bool OneTile;

		public readonly List<int> Cells = new List<int>();

		public UvMove? Move;
	}

	internal sealed class Mesh
	{
		public readonly List<DrawableGeometry> Geoms = new List<DrawableGeometry>();

		public int[] VGeom = Array.Empty<int>();

		public int[] VLocal = Array.Empty<int>();

		public Vector3[] Pos = Array.Empty<Vector3>();

		public Vector2[] Uv = Array.Empty<Vector2>();

		public int[] Tri = Array.Empty<int>();

		public int[] TriGeom = Array.Empty<int>();

		public int[] TriAt = Array.Empty<int>();

		public int[] Weld = Array.Empty<int>();

		public int[] TriIsland = Array.Empty<int>();

		public List<Island> Islands = new List<Island>();

		public Vector2 Rel(Island isl, int v)
		{
			return Uv[v] - isl.Tile;
		}
	}

	internal sealed class Raster
	{
		public readonly int W;

		public readonly int H;

		public readonly int[] Count;

		public readonly int[] Isl;

		public readonly Vector3[] P;

		public Raster(int w, int h)
		{
			W = w;
			H = h;
			Count = new int[w * h];
			Isl = new int[w * h * 4];
			P = new Vector3[w * h * 4];
		}
	}

	private sealed class Bits
	{
		public readonly int W;

		public readonly int H;

		public readonly int Words;

		public readonly ulong[] Data;

		public Bits(int w, int h)
		{
			W = w;
			H = h;
			Words = w + 63 >> 6;
			Data = new ulong[Words * h];
		}

		public void Set(int x, int y)
		{
			if (x >= 0 && y >= 0 && x < W && y < H)
			{
				Data[y * Words + (x >> 6)] |= (ulong)(1L << x);
			}
		}

		public bool Get(int x, int y)
		{
			if (x >= 0 && y >= 0 && x < W && y < H)
			{
				return (Data[y * Words + (x >> 6)] & (ulong)(1L << x)) != 0;
			}
			return false;
		}

		public Bits Dilate(int r)
		{
			Bits bits = new Bits(W, H);
			for (int i = 0; i < H; i++)
			{
				for (int j = 0; j < W; j++)
				{
					if (!Get(j, i))
					{
						continue;
					}
					for (int k = -r; k <= r; k++)
					{
						for (int l = -r; l <= r; l++)
						{
							bits.Set(j + l, i + k);
						}
					}
				}
			}
			return bits;
		}

		private ulong Window(int y, int x)
		{
			int num = x >> 6;
			int num2 = x & 0x3F;
			ulong num3 = ((num < Words) ? Data[y * Words + num] : ulong.MaxValue);
			if (num2 == 0)
			{
				return num3;
			}
			ulong num4 = ((num + 1 < Words) ? Data[y * Words + num + 1] : ulong.MaxValue);
			return (num3 >> num2) | (num4 << 64 - num2);
		}

		public bool Fits(Bits m, int x, int y)
		{
			for (int i = 0; i < m.H; i++)
			{
				for (int j = 0; j < m.Words; j++)
				{
					ulong num = m.Data[i * m.Words + j];
					if (num != 0L && (Window(y + i, x + 64 * j) & num) != 0L)
					{
						return false;
					}
				}
			}
			return true;
		}

		public void Or(Bits m, int x, int y)
		{
			for (int i = 0; i < m.H; i++)
			{
				for (int j = 0; j < m.W; j++)
				{
					if (m.Get(j, i))
					{
						Set(x + j, y + i);
					}
				}
			}
		}
	}

	public const float FarApart = 0.03f;

	public const int GridSide = 512;

	private const int Margin = 2;

	private const int MinSharedCells = 3;

	private const int Slots = 4;

	private static readonly float[] Scales = new float[3] { 1f, 0.75f, 0.5f };

	internal static Mesh Read(Drawable d, DrawableModel[] models, int gw, int gh)
	{
		Mesh mesh = new Mesh();
		foreach (var item2 in PedGeometryWriter.VestGeometries(d, models))
		{
			DrawableGeometry item = item2.Geom;
			mesh.Geoms.Add(item);
		}
		int num = ((IEnumerable<DrawableGeometry>)mesh.Geoms).Sum((Func<DrawableGeometry, int>)PedVertexData.VertexCount);
		mesh.VGeom = new int[num];
		mesh.VLocal = new int[num];
		mesh.Pos = new Vector3[num];
		mesh.Uv = new Vector2[num];
		List<int> list = new List<int>();
		List<int> list2 = new List<int>();
		List<int> list3 = new List<int>();
		int num2 = 0;
		for (int i = 0; i < mesh.Geoms.Count; i++)
		{
			DrawableGeometry drawableGeometry = mesh.Geoms[i];
			VertexData vertexData = drawableGeometry.VertexData;
			int num3 = PedVertexData.VertexCount(drawableGeometry);
			for (int j = 0; j < num3; j++)
			{
				mesh.VGeom[num2 + j] = i;
				mesh.VLocal[num2 + j] = j;
				mesh.Pos[num2 + j] = PedVertexData.Position(vertexData, j);
				mesh.Uv[num2 + j] = PedVertexData.Uv0(vertexData, j);
			}
			ushort[] array = PedVertexData.Indices(drawableGeometry);
			for (int k = 0; k + 2 < array.Length; k += 3)
			{
				if (array[k] < num3 && array[k + 1] < num3 && array[k + 2] < num3)
				{
					list.Add(num2 + array[k]);
					list.Add(num2 + array[k + 1]);
					list.Add(num2 + array[k + 2]);
					list2.Add(i);
					list3.Add(k);
				}
			}
			num2 += num3;
		}
		mesh.Tri = list.ToArray();
		mesh.TriGeom = list2.ToArray();
		mesh.TriAt = list3.ToArray();
		int[] parent = Enumerable.Range(0, num).ToArray();
		Dictionary<(int, int, int, int, int), int> dictionary = new Dictionary<(int, int, int, int, int), int>();
		mesh.Weld = new int[num];
		for (int l = 0; l < num; l++)
		{
			Vector2 vector = mesh.Uv[l];
			Vector3 vector2 = mesh.Pos[l];
			(int, int, int, int, int) key = ((int)MathF.Round(vector.X * 8192f), (int)MathF.Round(vector.Y * 8192f), (int)MathF.Round(vector2.X * 2000f), (int)MathF.Round(vector2.Y * 2000f), (int)MathF.Round(vector2.Z * 2000f));
			if (dictionary.TryGetValue(key, out var value))
			{
				Union(l, value);
				mesh.Weld[l] = value;
			}
			else
			{
				dictionary[key] = l;
				mesh.Weld[l] = l;
			}
		}
		for (int m = 0; m < mesh.Tri.Length; m += 3)
		{
			Union(mesh.Tri[m], mesh.Tri[m + 1]);
			Union(mesh.Tri[m], mesh.Tri[m + 2]);
		}
		Dictionary<int, Island> dictionary2 = new Dictionary<int, Island>();
		List<Island> list4 = new List<Island>();
		for (int n = 0; n < mesh.Tri.Length / 3; n++)
		{
			int key2 = Find(mesh.Tri[n * 3]);
			if (!dictionary2.TryGetValue(key2, out var value2))
			{
				value2 = (dictionary2[key2] = new Island());
				list4.Add(value2);
			}
			value2.Tris.Add(n);
		}
		foreach (Island item3 in list4)
		{
			Bound(mesh, item3);
		}
		mesh.Islands = new List<Island>();
		foreach (Island item4 in list4)
		{
			mesh.Islands.AddRange(Layers(mesh, item4, gw, gh));
		}
		mesh.TriIsland = new int[mesh.Tri.Length / 3];
		for (int num4 = 0; num4 < mesh.Islands.Count; num4++)
		{
			Island island2 = mesh.Islands[num4];
			island2.Id = num4;
			foreach (int tri in island2.Tris)
			{
				mesh.TriIsland[tri] = num4;
			}
		}
		return mesh;
		int Find(int x)
		{
			while (parent[x] != x)
			{
				parent[x] = parent[parent[x]];
				x = parent[x];
			}
			return x;
		}
		void Union(int a, int b)
		{
			a = Find(a);
			b = Find(b);
			if (a != b)
			{
				parent[Math.Max(a, b)] = Math.Min(a, b);
			}
		}
	}

	private static void Bound(Mesh m, Island isl)
	{
		isl.Min = new Vector2(float.MaxValue);
		isl.Max = new Vector2(float.MinValue);
		isl.Verts.Clear();
		HashSet<int> hashSet = new HashSet<int>();
		foreach (int tri in isl.Tris)
		{
			for (int i = 0; i < 3; i++)
			{
				int num = m.Tri[tri * 3 + i];
				isl.Min = Vector2.Min(isl.Min, m.Uv[num]);
				isl.Max = Vector2.Max(isl.Max, m.Uv[num]);
				if (hashSet.Add(num))
				{
					isl.Verts.Add(num);
				}
			}
		}
		isl.Tile = new Vector2(MathF.Floor(isl.Min.X + 0.0001f), MathF.Floor(isl.Min.Y + 0.0001f));
		isl.OneTile = isl.Max.X - isl.Tile.X <= 1.0005f && isl.Max.Y - isl.Tile.Y <= 1.0005f;
	}

	private static IEnumerable<Island> Layers(Mesh m, Island isl, int gw, int gh)
	{
		Dictionary<int, List<(int Cell, Vector3 P)>> cells = new Dictionary<int, List<(int, Vector3)>>();
		Dictionary<int, Vector3> dictionary = new Dictionary<int, Vector3>();
		bool flag = false;
		foreach (int tri in isl.Tris)
		{
			List<(int, Vector3)> list = new List<(int, Vector3)>();
			int num = m.Tri[tri * 3];
			int num2 = m.Tri[tri * 3 + 1];
			int num3 = m.Tri[tri * 3 + 2];
			RasterTri(G(num), G(num2), G(num3), m.Pos[num], m.Pos[num2], m.Pos[num3], gw, gh, (int x, int y, Vector3 p) =>
			{
				list.Add((y * gw + x, p));
			});
			cells[tri] = list;
			foreach (var (key, vector) in list)
			{
				if (dictionary.TryGetValue(key, out var value))
				{
					if (Vector3.Distance(vector, value) > 0.03f)
					{
						flag = true;
					}
				}
				else
				{
					dictionary[key] = vector;
				}
			}
		}
		if (!flag)
		{
			yield return isl;
			yield break;
		}
		Dictionary<(int, int), List<int>> byEdge = new Dictionary<(int, int), List<int>>();
		foreach (int tri2 in isl.Tris)
		{
			for (int num4 = 0; num4 < 3; num4++)
			{
				int val = m.Weld[m.Tri[tri2 * 3 + num4]];
				int val2 = m.Weld[m.Tri[tri2 * 3 + (num4 + 1) % 3]];
				(int, int) key2 = (Math.Min(val, val2), Math.Max(val, val2));
				if (!byEdge.TryGetValue(key2, out List<int> value2))
				{
					value2 = (byEdge[key2] = new List<int>());
				}
				value2.Add(tri2);
			}
		}
		HashSet<int> done = new HashSet<int>();
		foreach (int item in from t in isl.Tris
			orderby cells[t].Count descending, t
			select t)
		{
			if (done.Contains(item))
			{
				continue;
			}
			Island island = new Island();
			Dictionary<int, Vector3> claim = new Dictionary<int, Vector3>();
			Queue<int> queue = new Queue<int>();
			queue.Enqueue(item);
			while (queue.Count > 0)
			{
				int num5 = queue.Dequeue();
				if (done.Contains(num5) || cells[num5].Any(((int Cell, Vector3 P) c) => claim.TryGetValue(c.Cell, out var value4) && Vector3.Distance(value4, c.P) > 0.03f))
				{
					continue;
				}
				done.Add(num5);
				island.Tris.Add(num5);
				foreach (var (key3, value3) in cells[num5])
				{
					claim.TryAdd(key3, value3);
				}
				for (int num6 = 0; num6 < 3; num6++)
				{
					int val3 = m.Weld[m.Tri[num5 * 3 + num6]];
					int val4 = m.Weld[m.Tri[num5 * 3 + (num6 + 1) % 3]];
					foreach (int item2 in byEdge[(Math.Min(val3, val4), Math.Max(val3, val4))])
					{
						if (!done.Contains(item2))
						{
							queue.Enqueue(item2);
						}
					}
				}
			}
			Bound(m, island);
			yield return island;
		}
		Vector2 G(int v)
		{
			Vector2 vector2 = m.Rel(isl, v);
			return new Vector2(vector2.X * (float)gw, vector2.Y * (float)gh);
		}
	}

	private static void RasterTri(Vector2 a, Vector2 b, Vector2 c, Vector3 pa, Vector3 pb, Vector3 pc, int w, int h, Action<int, int, Vector3> visit)
	{
		float num = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
		int num2 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X))));
		int num3 = Math.Min(w - 1, (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X))));
		int num4 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y))));
		int num5 = Math.Min(h - 1, (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
		bool flag = false;
		if (MathF.Abs(num) > 1E-09f)
		{
			for (int i = num4; i <= num5; i++)
			{
				for (int j = num2; j <= num3; j++)
				{
					float num6 = (float)j + 0.5f;
					float num7 = (float)i + 0.5f;
					float num8 = ((b.X - num6) * (c.Y - num7) - (c.X - num6) * (b.Y - num7)) / num;
					float num9 = ((c.X - num6) * (a.Y - num7) - (a.X - num6) * (c.Y - num7)) / num;
					float num10 = 1f - num8 - num9;
					if (!(num8 < -1E-05f) && !(num9 < -1E-05f) && !(num10 < -1E-05f))
					{
						flag = true;
						visit(j, i, pa * num8 + pb * num9 + pc * num10);
					}
				}
			}
		}
		if (!flag)
		{
			Vector2 vector = (a + b + c) / 3f;
			int num11 = (int)MathF.Floor(vector.X);
			int num12 = (int)MathF.Floor(vector.Y);
			if (num11 >= 0 && num12 >= 0 && num11 < w && num12 < h)
			{
				visit(num11, num12, (pa + pb + pc) / 3f);
			}
		}
	}

	private static (Raster R, int Covered, int Shared, Dictionary<(int, int), int> Pairs) Rasterize(Mesh m, int gw, int gh, Func<Island, Vector2, Vector2> map, bool fillCells)
	{
		Raster raster = new Raster(gw, gh);
		int[] stamp = new int[gw * gh];
		Array.Fill(stamp, -1);
		bool[] array = new bool[gw * gh];
		Dictionary<(int, int), int> dictionary = new Dictionary<(int, int), int>();
		List<(int Cell, Vector3 P)> mine = new List<(int, Vector3)>();
		foreach (Island island in m.Islands)
		{
			Island isl = island;
			mine.Clear();
			foreach (int tri in isl.Tris)
			{
				int num = m.Tri[tri * 3];
				int num2 = m.Tri[tri * 3 + 1];
				int num3 = m.Tri[tri * 3 + 2];
				RasterTri(G(num), G(num2), G(num3), m.Pos[num], m.Pos[num2], m.Pos[num3], gw, gh, (int x, int y, Vector3 p) =>
				{
					int num9 = y * gw + x;
					if (stamp[num9] != isl.Id)
					{
						stamp[num9] = isl.Id;
						mine.Add((num9, p));
					}
				});
			}
			foreach (var item3 in mine)
			{
				int item = item3.Cell;
				Vector3 item2 = item3.P;
				int num4 = raster.Count[item];
				for (int num5 = 0; num5 < num4; num5++)
				{
					int val = raster.Isl[item * 4 + num5];
					if (!(Vector3.Distance(raster.P[item * 4 + num5], item2) <= 0.03f))
					{
						array[item] = true;
						(int, int) key = (Math.Min(val, isl.Id), Math.Max(val, isl.Id));
						dictionary[key] = ((!dictionary.TryGetValue(key, out var value)) ? 1 : (value + 1));
					}
				}
				if (num4 < 4)
				{
					raster.Isl[item * 4 + num4] = isl.Id;
					raster.P[item * 4 + num4] = item2;
					raster.Count[item] = num4 + 1;
				}
				if (fillCells)
				{
					isl.Cells.Add(item);
				}
			}
			Vector2 G(int v)
			{
				Vector2 vector = map(isl, m.Rel(isl, v));
				return new Vector2(vector.X * (float)gw, vector.Y * (float)gh);
			}
		}
		int num6 = 0;
		int num7 = 0;
		for (int num8 = 0; num8 < gw * gh; num8++)
		{
			if (raster.Count[num8] > 0)
			{
				num6++;
			}
			if (array[num8])
			{
				num7++;
			}
		}
		return (R: raster, Covered: num6, Shared: num7, Pairs: dictionary);
	}

	public static UvSplitPlan Plan(Drawable d, int texW, int texH)
	{
		if (texW < 4 || texH < 4)
		{
			throw new ArgumentOutOfRangeException("texW", $"{texW}×{texH}");
		}
		DrawableModel[] models = d.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		int num = ((texW >= texH) ? 512 : Math.Max(16, (int)Math.Round(512.0 * (double)texW / (double)texH)));
		int num2 = ((texH >= texW) ? 512 : Math.Max(16, (int)Math.Round(512.0 * (double)texH / (double)texW)));
		Mesh mesh = Read(d, models, num, num2);
		(Raster R, int Covered, int Shared, Dictionary<(int, int), int> Pairs) tuple = Rasterize(mesh, num, num2, (Island _, Vector2 u) => u, fillCells: true);
		Raster item = tuple.R;
		int item2 = tuple.Covered;
		int item3 = tuple.Shared;
		Dictionary<(int, int), int> item4 = tuple.Pairs;
		double num3 = ((item2 == 0) ? 0.0 : ((double)item3 * 100.0 / (double)item2));
		List<int>[] array = mesh.Islands.Select((Island _) => new List<int>()).ToArray();
		foreach (KeyValuePair<(int, int), int> item7 in item4)
		{
			item7.Deconstruct(out var key, out var value);
			var (num4, num5) = key;
			if (value >= 3)
			{
				array[num4].Add(num5);
				array[num5].Add(num4);
			}
		}
		int conflicting = array.Count((List<int> x) => x.Count > 0);
		bool[] keep = new bool[mesh.Islands.Count];
		List<Island> list = new List<Island>();
		int num6 = 0;
		foreach (Island item8 in from i in mesh.Islands
			orderby i.Cells.Count descending, i.Id
			select i)
		{
			if (!array[item8.Id].Any((int j) => keep[j]))
			{
				keep[item8.Id] = true;
			}
			else if (!item8.OneTile || item8.Cells.Count == 0)
			{
				keep[item8.Id] = true;
				num6++;
			}
			else
			{
				list.Add(item8);
			}
		}
		List<UvMove> list2 = new List<UvMove>();
		if (list.Count > 0)
		{
			Bits bits = new Bits(num, num2);
			foreach (Island island in mesh.Islands)
			{
				foreach (int cell in island.Cells)
				{
					bits.Set(cell % num, cell / num);
				}
			}
			bits = bits.Dilate(2);
			foreach (Island item9 in list)
			{
				UvMove uvMove = Place(mesh, item9, bits, num, num2, texW, texH);
				if (uvMove == null)
				{
					num6++;
					continue;
				}
				item9.Move = uvMove;
				list2.Add(uvMove);
			}
		}
		double sharedAfter = num3;
		if (list2.Count > 0)
		{
			(Raster R, int Covered, int Shared, Dictionary<(int, int), int> Pairs) tuple3 = Rasterize(mesh, num, num2, (Island isl, Vector2 u) => isl.Move?.Apply(u) ?? u, fillCells: false);
			int item5 = tuple3.Covered;
			int item6 = tuple3.Shared;
			sharedAfter = ((item5 == 0) ? 0.0 : ((double)item6 * 100.0 / (double)item5));
		}
		return new UvSplitPlan(mesh, item, list2, new UvSplitReport(mesh.Islands.Count, conflicting, list2.Count, num6, num3, sharedAfter));
	}

	private static UvMove? Place(Mesh m, Island isl, Bits occ, int gw, int gh, int texW, int texH)
	{
		Vector2 srcMin = isl.Min - isl.Tile;
		Vector2 vector = new Vector2(Frac(srcMin.X * (float)texW) / (float)texW, Frac(srcMin.Y * (float)texH) / (float)texH);
		float[] scales = Scales;
		foreach (float s in scales)
		{
			Vector2 vector2 = (isl.Max - isl.Min) * s;
			int num = (int)MathF.Ceiling(vector2.X * (float)gw) + 2 + 4;
			int num2 = (int)MathF.Ceiling(vector2.Y * (float)gh) + 2 + 4;
			if (num > gw || num2 > gh)
			{
				continue;
			}
			Bits mask = new Bits(num, num2);
			foreach (int tri in isl.Tris)
			{
				int t = tri;
				RasterTri(G(0), G(1), G(2), default, default, default, num, num2, (int x, int y, Vector3 _) =>
				{
					mask.Set(x, y);
				});
				Vector2 G(int v)
				{
					return (m.Rel(isl, m.Tri[t * 3 + v]) - srcMin) * s * new Vector2(gw, gh) + new Vector2(3f, 3f);
				}
			}
			mask = mask.Dilate(2);
			for (int num3 = 0; num3 + num2 <= gh; num3++)
			{
				for (int num4 = 0; num4 + num <= gw; num4++)
				{
					if (occ.Fits(mask, num4, num3))
					{
						occ.Or(mask, num4, num3);
						return new UvMove
						{
							Island = isl,
							SrcMin = srcMin,
							Scale = s,
							DstMin = new Vector2((float)(num4 + 2 + 1) / (float)gw, (float)(num3 + 2 + 1) / (float)gh) + ((s == 1f) ? vector : Vector2.Zero)
						};
					}
				}
			}
		}
		return null;
		static float Frac(float v)
		{
			return v - MathF.Floor(v);
		}
	}

	public static void ApplyGeometry(Drawable d, UvSplitPlan plan)
	{
		if (plan.Empty)
		{
			return;
		}
		ApplyMoves(plan.High, plan.Moves.ToDictionary((UvMove x) => x.Island.Id));
		Raster raster = plan.Raster;
		Dictionary<int, UvMove> dictionary = plan.Moves.ToDictionary((UvMove x) => x.Island.Id);
		foreach (var (text, models) in PedGeometryWriter.Lods(d))
		{
			if (text == "H")
			{
				continue;
			}
			Mesh mesh = Read(d, models, raster.W, raster.H);
			Dictionary<int, UvMove> dictionary2 = new Dictionary<int, UvMove>();
			foreach (Island island in mesh.Islands)
			{
				if (!island.OneTile)
				{
					continue;
				}
				Dictionary<int, int> dictionary3 = new Dictionary<int, int>();
				foreach (int tri in island.Tris)
				{
					int num = mesh.Tri[tri * 3];
					int num2 = mesh.Tri[tri * 3 + 1];
					int num3 = mesh.Tri[tri * 3 + 2];
					Vector2 vector = (mesh.Rel(island, num) + mesh.Rel(island, num2) + mesh.Rel(island, num3)) / 3f;
					Vector3 value = (mesh.Pos[num] + mesh.Pos[num2] + mesh.Pos[num3]) / 3f;
					int num4 = Math.Clamp((int)MathF.Floor(vector.X * (float)raster.W), 0, raster.W - 1);
					int num5 = Math.Clamp((int)MathF.Floor(vector.Y * (float)raster.H), 0, raster.H - 1) * raster.W + num4;
					int num6 = -1;
					float num7 = float.MaxValue;
					for (int num8 = 0; num8 < raster.Count[num5]; num8++)
					{
						float num9 = Vector3.Distance(raster.P[num5 * 4 + num8], value);
						if (num9 < num7)
						{
							num7 = num9;
							num6 = raster.Isl[num5 * 4 + num8];
						}
					}
					if (num6 >= 0)
					{
						dictionary3[num6] = ((!dictionary3.TryGetValue(num6, out var value2)) ? 1 : (value2 + 1));
					}
				}
				if (dictionary3.Count != 0)
				{
					int key = dictionary3.OrderByDescending((KeyValuePair<int, int> kv) => kv.Value).First().Key;
					if (dictionary.TryGetValue(key, out var value3))
					{
						dictionary2[island.Id] = new UvMove
						{
							Island = island,
							SrcMin = value3.SrcMin,
							DstMin = value3.DstMin,
							Scale = value3.Scale
						};
					}
				}
			}
			ApplyMoves(mesh, dictionary2);
		}
	}

	private static void ApplyMoves(Mesh m, Dictionary<int, UvMove> moves)
	{
		if (moves.Count == 0)
		{
			return;
		}
		int[] array = new int[m.Pos.Length];
		Array.Fill(array, -1);
		for (int i = 0; i < m.TriIsland.Length; i++)
		{
			for (int j = 0; j < 3; j++)
			{
				int num = m.Tri[i * 3 + j];
				int num2 = m.TriIsland[i];
				array[num] = ((array[num] == -1 || array[num] == num2) ? num2 : (-2));
			}
		}
		Dictionary<(int, int), int> dictionary = new Dictionary<(int, int), int>();
		List<(int, Vector2)>[] array2 = m.Geoms.Select((DrawableGeometry _) => new List<(int, Vector2)>()).ToArray();
		foreach (var (num4, uvMove2) in moves)
		{
			Island island = m.Islands[num4];
			foreach (int tri in island.Tris)
			{
				for (int num5 = 0; num5 < 3; num5++)
				{
					int num6 = m.Tri[tri * 3 + num5];
					Vector2 vector = uvMove2.Apply(m.Rel(island, num6));
					if (array[num6] == num4)
					{
						PedVertexData.SetUv0(m.Geoms[m.VGeom[num6]].VertexData, m.VLocal[num6], vector);
						continue;
					}
					int num7 = m.VGeom[num6];
					if (!dictionary.TryGetValue((num6, num4), out var value))
					{
						value = PedVertexData.VertexCount(m.Geoms[num7]) + array2[num7].Count;
						if (value > 65535)
						{
							throw new InvalidDataException("Развязка: в геометрии жилета больше 65535 вершин.");
						}
						array2[num7].Add((m.VLocal[num6], vector));
						dictionary[(num6, num4)] = value;
					}
					m.Geoms[num7].IndexBuffer.Indices[m.TriAt[tri] + num5] = (ushort)value;
				}
			}
		}
		for (int num8 = 0; num8 < m.Geoms.Count; num8++)
		{
			if (array2[num8].Count == 0)
			{
				continue;
			}
			DrawableGeometry drawableGeometry = m.Geoms[num8];
			VertexData vertexData = drawableGeometry.VertexData;
			int vertexStride = vertexData.VertexStride;
			int vertexCount = vertexData.VertexCount;
			int num9 = vertexCount + array2[num8].Count;
			byte[] array3 = new byte[num9 * vertexStride];
			Buffer.BlockCopy(vertexData.VertexBytes, 0, array3, 0, vertexCount * vertexStride);
			for (int num10 = 0; num10 < array2[num8].Count; num10++)
			{
				Buffer.BlockCopy(vertexData.VertexBytes, array2[num8][num10].Item1 * vertexStride, array3, (vertexCount + num10) * vertexStride, vertexStride);
			}
			vertexData.VertexBytes = array3;
			vertexData.VertexCount = num9;
			if (drawableGeometry.VertexBuffer != null)
			{
				drawableGeometry.VertexBuffer.VertexCount = (uint)num9;
				if (drawableGeometry.VertexBuffer.Data1 != null && drawableGeometry.VertexBuffer.Data1 != vertexData)
				{
					drawableGeometry.VertexBuffer.Data1.VertexBytes = array3;
					drawableGeometry.VertexBuffer.Data1.VertexCount = num9;
				}
				if (drawableGeometry.VertexBuffer.Data2 != null && drawableGeometry.VertexBuffer.Data2 != vertexData)
				{
					drawableGeometry.VertexBuffer.Data2.VertexBytes = array3;
					drawableGeometry.VertexBuffer.Data2.VertexCount = num9;
				}
			}
			drawableGeometry.VerticesCount = (ushort)num9;
			for (int num11 = 0; num11 < array2[num8].Count; num11++)
			{
				PedVertexData.SetUv0(vertexData, vertexCount + num11, array2[num8][num11].Item2);
			}
		}
	}

	private static int PixelMargin(int w, int h)
	{
		return Math.Max(2, (int)Math.Round(3.0 * (double)Math.Max(w, h) / 1024.0));
	}

	public static byte[] ApplyImage(byte[] px, int w, int h, UvSplitPlan plan)
	{
		List<(int, int, int, int)> dirty;
		return ApplyImage(px, w, h, plan, out dirty);
	}

	public static byte[] ApplyImage(byte[] px, int w, int h, UvSplitPlan plan, out List<(int X0, int Y0, int X1, int Y1)> dirty)
	{
		if (px.Length < w * h * 4)
		{
			throw new ArgumentException($"{w}×{h}: мало байт ({px.Length})", "px");
		}
		byte[] array = (byte[])px.Clone();
		dirty = new List<(int, int, int, int)>();
		if (plan.Empty)
		{
			return array;
		}
		int num = PixelMargin(w, h);
		Mesh m = plan.High;
		foreach (UvMove move in plan.Moves)
		{
			UvMove mv = move;
			Island isl = mv.Island;
			Vector2 vector = mv.Apply(isl.Min - isl.Tile);
			Vector2 vector2 = mv.Apply(isl.Max - isl.Tile);
			int bx0 = Math.Max(0, (int)MathF.Floor(vector.X * (float)w) - num - 1);
			int by0 = Math.Max(0, (int)MathF.Floor(vector.Y * (float)h) - num - 1);
			int num2 = Math.Min(w, (int)MathF.Ceiling(vector2.X * (float)w) + num + 1);
			int num3 = Math.Min(h, (int)MathF.Ceiling(vector2.Y * (float)h) + num + 1);
			int num4 = num2 - bx0;
			int num5 = num3 - by0;
			if (num4 <= 0 || num5 <= 0)
			{
				continue;
			}
			Bits mask = new Bits(num4, num5);
			foreach (int tri in isl.Tris)
			{
				int t = tri;
				RasterTri(P(0), P(1), P(2), default, default, default, num4, num5, (int x, int y, Vector3 _) =>
				{
					mask.Set(x, y);
				});
				Vector2 P(int k)
				{
					Vector2 vector4 = mv.Apply(m.Rel(isl, m.Tri[t * 3 + k]));
					return new Vector2(vector4.X * (float)w - (float)bx0, vector4.Y * (float)h - (float)by0);
				}
			}
			mask = mask.Dilate(num);
			for (int num6 = 0; num6 < num5; num6++)
			{
				for (int num7 = 0; num7 < num4; num7++)
				{
					if (mask.Get(num7, num6))
					{
						Vector2 vector3 = mv.Inverse(new Vector2(((float)(bx0 + num7) + 0.5f) / (float)w, ((float)(by0 + num6) + 0.5f) / (float)h));
						Sample(px, w, h, vector3.X * (float)w - 0.5f, vector3.Y * (float)h - 0.5f, array, ((by0 + num6) * w + bx0 + num7) * 4);
					}
				}
			}
			dirty.Add((bx0, by0, num2, num3));
		}
		return array;
	}

	private static void Sample(byte[] src, int w, int h, float fx, float fy, byte[] dst, int at)
	{
		int num = (int)MathF.Floor(fx);
		int num2 = (int)MathF.Floor(fy);
		float num3 = fx - (float)num;
		float num4 = fy - (float)num2;
		int num5 = Wrap(num, w);
		int num6 = Wrap(num + 1, w);
		int num7 = Wrap(num2, h);
		int num8 = Wrap(num2 + 1, h);
		int num9 = (num7 * w + num5) * 4;
		int num10 = (num7 * w + num6) * 4;
		int num11 = (num8 * w + num5) * 4;
		int num12 = (num8 * w + num6) * 4;
		for (int i = 0; i < 4; i++)
		{
			float num13 = (float)(int)src[num9 + i] + (float)(src[num10 + i] - src[num9 + i]) * num3;
			float num14 = (float)(int)src[num11 + i] + (float)(src[num12 + i] - src[num11 + i]) * num3;
			dst[at + i] = (byte)Math.Clamp((int)MathF.Round(num13 + (num14 - num13) * num4), 0, 255);
		}
		static int Wrap(int v, int n)
		{
			return (v % n + n) % n;
		}
	}

	public static int ApplyDetailMaps(Drawable d, UvSplitPlan plan)
	{
		if (plan.Empty)
		{
			return 0;
		}
		HashSet<Texture> hashSet = new HashSet<Texture>();
		int num = 0;
		ShaderFX[] array = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		foreach (ShaderFX shaderFX in array)
		{
			if (!PedGeometryWriter.IsVestShader(shaderFX))
			{
				continue;
			}
			ShaderParametersBlock parametersList = shaderFX.ParametersList;
			for (int j = 0; j < (parametersList?.Parameters?.Length).GetValueOrDefault(); j++)
			{
				if (parametersList.Parameters[j]?.Data is Texture texture && hashSet.Add(texture))
				{
					uint num2 = (uint)parametersList.Hashes[j];
					if (num2 == 1186448975 || num2 == 1619499462)
					{
						Replace(texture, Moved(texture, plan));
						num++;
					}
				}
			}
		}
		return num;
	}

	private static Texture Moved(Texture t, UvSplitPlan plan)
	{
		int width = t.Width;
		int height = t.Height;
		byte[] array = ApplyImage(DDSIO.GetPixels(t, 0), width, height, plan, out List<(int, int, int, int)> dirty);
		bool flag = t.Format == TextureFormat.D3DFMT_DXT1;
		bool flag2 = t.Format == TextureFormat.D3DFMT_DXT5;
		if (!flag && !flag2)
		{
			return PedTextureEncoder.Encode(array, width, height, t.Name, PedTextureFormat.Auto, t, Math.Max(width, height));
		}
		int num = (flag ? 8 : 16);
		byte[] fullData = t.Data.FullData;
		List<byte[]> list = new List<byte[]>();
		byte[] array2 = array;
		int num2 = width;
		int num3 = height;
		int num4 = 0;
		for (int i = 0; i < t.Levels; i++)
		{
			if (i > 0)
			{
				(array2, num2, num3) = PedTextureEncoder.Half(array2, num2, num3);
			}
			if (num2 < 4 || num3 < 4)
			{
				list.Add(fullData.AsSpan(num4).ToArray());
				break;
			}
			int num5 = Math.Max(1, (num2 + 3) / 4);
			int num6 = Math.Max(1, (num3 + 3) / 4);
			if (num4 + num5 * num6 * num > fullData.Length)
			{
				throw new InvalidDataException($"{t.Name}: данные уровня {i} оборваны ({t.Width}×{t.Height}, уровней {t.Levels}, {t.Format}, байт {fullData.Length}, нужно {num4 + num5 * num6 * num}).");
			}
			bool[] array3 = new bool[num5 * num6];
			int num7 = 1 << i;
			for (int j = 0; j < num6; j++)
			{
				for (int k = 0; k < num5; k++)
				{
					int num8 = k * 4 * num7;
					int num9 = j * 4 * num7;
					int num10 = num8 + 4 * num7;
					int num11 = num9 + 4 * num7;
					foreach (var (num12, num13, num14, num15) in dirty)
					{
						if (num10 > num12 - num7 && num8 < num14 + num7 && num11 > num13 - num7 && num9 < num15 + num7)
						{
							array3[j * num5 + k] = true;
							break;
						}
					}
				}
			}
			list.Add(BcBlockEncoder.Encode(array2, num2, num3, flag2, fullData, num4, array3));
			num4 += num5 * num6 * num;
		}
		return new Texture
		{
			Width = t.Width,
			Height = t.Height,
			Levels = t.Levels,
			Format = t.Format,
			Stride = t.Stride,
			Data = new TextureData
			{
				FullData = list.SelectMany((byte[] b) => b).ToArray()
			}
		};
	}

	private static void Replace(Texture t, Texture built)
	{
		t.Width = built.Width;
		t.Height = built.Height;
		t.Levels = built.Levels;
		t.Format = built.Format;
		t.Stride = built.Stride;
		t.Data = built.Data;
	}
}
