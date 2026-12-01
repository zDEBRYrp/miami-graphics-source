using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MiamiGraphics.Core.Services.CoreRedux;
using SharpDX;

namespace MiamiGraphics.Core.Gunsmith;

public static class ExtrudeService
{
	public sealed class Mesh
	{
		public List<Vector3> Positions = new List<Vector3>();

		public List<Vector3> Normals = new List<Vector3>();

		public List<Vector2> UVs = new List<Vector2>();

		public List<ushort> Indices = new List<ushort>();
	}

	public static Mesh Build(byte[] bgra, int tw, int th, float widthM, float depthM)
	{
		if (GunsmithPrimary.TryExtrude(bgra, tw, th, widthM, depthM, out Mesh mesh))
		{
			return mesh;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		Mesh mesh2;
		try
		{
			mesh2 = BuildInner(bgra, tw, th, widthM, depthM);
		}
		catch (Exception ex)
		{
			GunsmithShadow.Extrude(bgra, tw, th, widthM, depthM, null, ex.GetType().Name, stopwatch.ElapsedMilliseconds);
			throw;
		}
		GunsmithShadow.Extrude(bgra, tw, th, widthM, depthM, mesh2, null, stopwatch.ElapsedMilliseconds);
		return mesh2;
	}

	private static Mesh BuildInner(byte[] bgra, int tw, int th, float widthM, float depthM)
	{
		int gw;
		int gh;
		if (tw >= th)
		{
			gw = Math.Min(72, tw);
			gh = Math.Max(4, th * gw / tw);
		}
		else
		{
			gh = Math.Min(72, th);
			gw = Math.Max(4, tw * gh / th);
		}
		bool[,] array = new bool[gw, gh];
		int num = 0;
		for (int i = 0; i < gh; i++)
		{
			for (int j = 0; j < gw; j++)
			{
				int num2 = j * tw / gw;
				int num3 = i * th / gh;
				if (bgra[(num3 * tw + num2) * 4 + 3] >= 64)
				{
					array[j, i] = true;
					num++;
				}
			}
		}
		if (num < 8)
		{
			return null;
		}
		List<Vector2> list = TraceContour(array, gw, gh);
		if (list == null || list.Count < 3)
		{
			return null;
		}
		List<Vector2> list2 = SimplifyClosed(list, 1.15f);
		if (list2.Count < 3)
		{
			return null;
		}
		if (SignedArea(list2) < 0f)
		{
			list2.Reverse();
		}
		List<(int, int, int)> list3 = EarClip(list2);
		if (list3 == null || list3.Count == 0)
		{
			return null;
		}
		float num4 = list2.Min((Vector2 p) => p.X);
		float num5 = list2.Max((Vector2 p) => p.X);
		float minY = list2.Min((Vector2 p) => p.Y);
		float scale = widthM / Math.Max(0.001f, num5 - num4);
		float cx = (num4 + num5) / 2f;
		float hd = depthM / 2f;
		Mesh mesh = new Mesh();
		ushort[] array2 = list2.Select((Vector2 p) => AddV(p, hd, new Vector3(0f, 0f, 1f))).ToArray();
		foreach (var (num6, num7, num8) in list3)
		{
			mesh.Indices.AddRange(new ushort[3]
			{
				array2[num8],
				array2[num7],
				array2[num6]
			});
		}
		ushort[] array3 = list2.Select((Vector2 p) => AddV(p, 0f - hd, new Vector3(0f, 0f, -1f))).ToArray();
		foreach (var (num9, num10, num11) in list3)
		{
			mesh.Indices.AddRange(new ushort[3]
			{
				array3[num9],
				array3[num10],
				array3[num11]
			});
		}
		for (int num12 = 0; num12 < list2.Count; num12++)
		{
			Vector2 vector = list2[num12];
			Vector2 vector2 = list2[(num12 + 1) % list2.Count];
			Vector2 vector3 = vector2 - vector;
			Vector2 vector4 = new Vector2(vector3.Y, 0f - vector3.X);
			if (!(vector4.LengthSquared() < 1E-09f))
			{
				vector4.Normalize();
				Vector3 n = new Vector3(vector4.X, 0f - vector4.Y, 0f);
				n.Normalize();
				ushort num13 = AddV(vector, hd, n);
				ushort num14 = AddV(vector2, hd, n);
				ushort num15 = AddV(vector2, 0f - hd, n);
				ushort num16 = AddV(vector, 0f - hd, n);
				mesh.Indices.AddRange(new ushort[6] { num13, num14, num15, num13, num15, num16 });
			}
		}
		if (mesh.Positions.Count > 65000)
		{
			return null;
		}
		return mesh;
		ushort AddV(Vector2 p, float z, Vector3 item)
		{
			mesh.Positions.Add(LocalOf(p, z));
			mesh.Normals.Add(item);
			mesh.UVs.Add(UvOf(p));
			return (ushort)(mesh.Positions.Count - 1);
		}
		Vector3 LocalOf(Vector2 p, float z)
		{
			return new Vector3((p.X - cx) * scale, (0f - (p.Y - minY)) * scale, z);
		}
		Vector2 UvOf(Vector2 p)
		{
			return new Vector2(p.X / (float)gw, p.Y / (float)gh);
		}
	}

	private static List<Vector2> TraceContour(bool[,] m, int w, int h)
	{
		int num = -1;
		int num2 = -1;
		for (int i = 0; i < h; i++)
		{
			if (num >= 0)
			{
				break;
			}
			for (int j = 0; j < w; j++)
			{
				if (m[j, i])
				{
					num = j;
					num2 = i;
					break;
				}
			}
		}
		if (num < 0)
		{
			return null;
		}
		int[] array = new int[8] { 1, 1, 0, -1, -1, -1, 0, 1 };
		int[] array2 = new int[8] { 0, 1, 1, 1, 0, -1, -1, -1 };
		List<Vector2> list = new List<Vector2>();
		int num3 = num;
		int num4 = num2;
		int num5 = 6;
		for (int k = 0; k < w * h * 4; k++)
		{
			list.Add(new Vector2((float)num3 + 0.5f, (float)num4 + 0.5f));
			int num6 = -1;
			for (int l = 0; l < 8; l++)
			{
				int num7 = (num5 + 6 + l) % 8;
				if (At(num3 + array[num7], num4 + array2[num7]))
				{
					num6 = num7;
					break;
				}
			}
			if (num6 < 0)
			{
				break;
			}
			num3 += array[num6];
			num4 += array2[num6];
			num5 = num6;
			if (num3 == num && num4 == num2 && list.Count > 2)
			{
				break;
			}
		}
		if (list.Count < 3)
		{
			return null;
		}
		return list;
		bool At(int x, int y)
		{
			if (x >= 0 && y >= 0 && x < w && y < h)
			{
				return m[x, y];
			}
			return false;
		}
	}

	private static List<Vector2> SimplifyClosed(List<Vector2> pts, float eps)
	{
		if (pts.Count < 8)
		{
			return new List<Vector2>(pts);
		}
		int num = 0;
		int num2 = 0;
		float num3 = -1f;
		for (int i = 0; i < pts.Count; i += Math.Max(1, pts.Count / 64))
		{
			for (int j = i + 1; j < pts.Count; j += Math.Max(1, pts.Count / 64))
			{
				float num4 = (pts[i] - pts[j]).LengthSquared();
				if (num4 > num3)
				{
					num3 = num4;
					num = i;
					num2 = j;
				}
			}
		}
		List<Vector2> pts2 = Slice(pts, num, num2);
		List<Vector2> pts3 = Slice(pts, num2, num);
		List<Vector2> list = Rdp(pts2, eps);
		list.RemoveAt(list.Count - 1);
		list.AddRange(Rdp(pts3, eps));
		list.RemoveAt(list.Count - 1);
		return list;
	}

	private static List<Vector2> Slice(List<Vector2> pts, int from, int to)
	{
		List<Vector2> list = new List<Vector2>();
		int num = from;
		while (true)
		{
			list.Add(pts[num]);
			if (num == to)
			{
				break;
			}
			num = (num + 1) % pts.Count;
		}
		return list;
	}

	private static List<Vector2> Rdp(List<Vector2> pts, float eps)
	{
		if (pts.Count < 3)
		{
			return new List<Vector2>(pts);
		}
		int num = -1;
		float num2 = 0f;
		Vector2 vector = pts[0];
		Vector2 vector2 = pts[pts.Count - 1];
		for (int i = 1; i < pts.Count - 1; i++)
		{
			float num3 = PerpDist(pts[i], vector, vector2);
			if (num3 > num2)
			{
				num2 = num3;
				num = i;
			}
		}
		if (num2 <= eps)
		{
			return new List<Vector2> { vector, vector2 };
		}
		List<Vector2> list = Rdp(pts.GetRange(0, num + 1), eps);
		List<Vector2> collection = Rdp(pts.GetRange(num, pts.Count - num), eps);
		list.RemoveAt(list.Count - 1);
		list.AddRange(collection);
		return list;
	}

	private static float PerpDist(Vector2 p, Vector2 a, Vector2 b)
	{
		Vector2 vector = b - a;
		float num = vector.Length();
		if (num < 1E-06f)
		{
			return (p - a).Length();
		}
		return Math.Abs((p.X - a.X) * vector.Y - (p.Y - a.Y) * vector.X) / num;
	}

	private static float SignedArea(List<Vector2> p)
	{
		float num = 0f;
		for (int i = 0; i < p.Count; i++)
		{
			Vector2 vector = p[i];
			Vector2 vector2 = p[(i + 1) % p.Count];
			num += vector.X * vector2.Y - vector2.X * vector.Y;
		}
		return num / 2f;
	}

	private static List<(int a, int b, int c)> EarClip(List<Vector2> poly)
	{
		List<int> list = Enumerable.Range(0, poly.Count).ToList();
		List<(int, int, int)> list2 = new List<(int, int, int)>();
		int num = 0;
		while (list.Count > 3 && num++ < 10000)
		{
			bool flag = false;
			for (int i = 0; i < list.Count; i++)
			{
				int num2 = list[(i + list.Count - 1) % list.Count];
				int num3 = list[i];
				int num4 = list[(i + 1) % list.Count];
				Vector2 a = poly[num2];
				Vector2 b = poly[num3];
				Vector2 c = poly[num4];
				if ((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X) <= 0f)
				{
					continue;
				}
				bool flag2 = false;
				foreach (int item in list)
				{
					if (item != num2 && item != num3 && item != num4 && PointInTri(poly[item], a, b, c))
					{
						flag2 = true;
						break;
					}
				}
				if (!flag2)
				{
					list2.Add((num2, num3, num4));
					list.RemoveAt(i);
					flag = true;
					break;
				}
			}
			if (!flag)
			{
				break;
			}
		}
		if (list.Count == 3)
		{
			list2.Add((list[0], list[1], list[2]));
		}
		return list2;
	}

	private static bool PointInTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
	{
		float num = Sign(p, a, b);
		float num2 = Sign(p, b, c);
		float num3 = Sign(p, c, a);
		bool flag = num < 0f || num2 < 0f || num3 < 0f;
		bool flag2 = num > 0f || num2 > 0f || num3 > 0f;
		return !(flag & flag2);
	}

	private static float Sign(Vector2 p, Vector2 a, Vector2 b)
	{
		return (p.X - b.X) * (a.Y - b.Y) - (a.X - b.X) * (p.Y - b.Y);
	}
}
