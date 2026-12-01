using System;
using System.Collections.Generic;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public static class PedUvReport
{
	public const float Tolerance = 0.001f;

	public static UvReport Report(Drawable d)
	{
		List<UvLodReport> list = new List<UvLodReport>();
		foreach (var item4 in PedGeometryWriter.Lods(d))
		{
			string item = item4.Name;
			DrawableModel[] item2 = item4.Models;
			int num = 0;
			int num2 = 0;
			int num3 = 0;
			float num4 = float.MaxValue;
			float num5 = float.MinValue;
			float num6 = float.MaxValue;
			float num7 = float.MinValue;
			foreach (var item5 in PedGeometryWriter.VestGeometries(d, item2))
			{
				DrawableGeometry item3 = item5.Geom;
				num++;
				VertexData vertexData = item3.VertexData;
				for (int i = 0; i < vertexData.VertexCount; i++)
				{
					Vector2 vector = PedVertexData.Uv0(vertexData, i);
					num2++;
					num4 = Math.Min(num4, vector.X);
					num5 = Math.Max(num5, vector.X);
					num6 = Math.Min(num6, vector.Y);
					num7 = Math.Max(num7, vector.Y);
					if (vector.X < -0.001f || vector.X > 1.001f || vector.Y < -0.001f || vector.Y > 1.001f)
					{
						num3++;
					}
				}
			}
			if (num == 0)
			{
				num4 = (num5 = (num6 = (num7 = 0f)));
			}
			list.Add(new UvLodReport(item, num, num2, num4, num5, num6, num7, num3));
		}
		return new UvReport(list);
	}

	public static bool[] IslandMask(Drawable d, int w, int h, int dilate)
	{
		if (w < 1 || h < 1)
		{
			throw new ArgumentOutOfRangeException("w");
		}
		bool[] array = new bool[w * h];
		foreach (var (value, models) in PedGeometryWriter.Lods(d))
		{
			foreach (var item2 in PedGeometryWriter.VestGeometries(d, models))
			{
				DrawableGeometry item = item2.Geom;
				VertexData vertexData = item.VertexData;
				ushort[] array2 = PedVertexData.Indices(item);
				for (int i = 0; i + 2 < array2.Length; i += 3)
				{
					Vector2 vector = PedVertexData.Uv0(vertexData, array2[i]);
					Vector2 vector2 = PedVertexData.Uv0(vertexData, array2[i + 1]);
					Vector2 vector3 = PedVertexData.Uv0(vertexData, array2[i + 2]);
					Vector2[] array3 = new Vector2[3] { vector, vector2, vector3 };
					for (int j = 0; j < array3.Length; j++)
					{
						Vector2 vector4 = array3[j];
						if (vector4.X < -0.001f || vector4.X > 1.001f || vector4.Y < -0.001f || vector4.Y > 1.001f)
						{
							throw new InvalidOperationException($"LOD {value}: UV ({vector4.X:0.###}, {vector4.Y:0.###}) вне [0,1], маску островов не построить.");
						}
					}
					FillTriangle(array, w, h, vector * new Vector2(w, h), vector2 * new Vector2(w, h), vector3 * new Vector2(w, h));
				}
			}
		}
		if (dilate <= 0)
		{
			return array;
		}
		return Dilate(array, w, h, dilate);
	}

	public static (int X, int Y, int Size) LargestFreeSquare(bool[] mask, int w, int h)
	{
		int[] array = new int[w * h];
		int num = 0;
		int item = 0;
		int item2 = 0;
		for (int i = 0; i < h; i++)
		{
			for (int j = 0; j < w; j++)
			{
				int num2 = i * w + j;
				if (!mask[num2])
				{
					int num3 = (array[num2] = ((j == 0 || i == 0) ? 1 : (1 + Math.Min(array[num2 - 1], Math.Min(array[num2 - w], array[num2 - w - 1])))));
					if (num3 > num)
					{
						num = num3;
						item = j - num3 + 1;
						item2 = i - num3 + 1;
					}
				}
			}
		}
		return (X: item, Y: item2, Size: num);
	}

	private static void FillTriangle(bool[] mask, int w, int h, Vector2 a, Vector2 b, Vector2 c)
	{
		Vector2[] array = new Vector2[3] { a, b, c };
		for (int i = 0; i < array.Length; i++)
		{
			Vector2 vector = array[i];
			int num = Math.Clamp((int)Math.Floor(vector.X), 0, w - 1);
			int num2 = Math.Clamp((int)Math.Floor(vector.Y), 0, h - 1);
			mask[num2 * w + num] = true;
		}
		int num3 = Math.Clamp((int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X))), 0, w - 1);
		int num4 = Math.Clamp((int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))), 0, w - 1);
		int num5 = Math.Clamp((int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))), 0, h - 1);
		int num6 = Math.Clamp((int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))), 0, h - 1);
		float num7 = Edge(a, b, c);
		if (Math.Abs(num7) < 1E-12f)
		{
			return;
		}
		for (int j = num5; j <= num6; j++)
		{
			for (int k = num3; k <= num4; k++)
			{
				Vector2 p = new Vector2((float)k + 0.5f, (float)j + 0.5f);
				float num8 = Edge(b, c, p);
				float num9 = Edge(c, a, p);
				float num10 = Edge(a, b, p);
				bool num11;
				if (!(num7 > 0f))
				{
					if (!(num8 <= 0f) || !(num9 <= 0f))
					{
						continue;
					}
					num11 = num10 <= 0f;
				}
				else
				{
					if (!(num8 >= 0f) || !(num9 >= 0f))
					{
						continue;
					}
					num11 = num10 >= 0f;
				}
				if (num11)
				{
					mask[j * w + k] = true;
				}
			}
		}
	}

	private static float Edge(Vector2 a, Vector2 b, Vector2 p)
	{
		return (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
	}

	private static bool[] Dilate(bool[] mask, int w, int h, int r)
	{
		bool[] array = new bool[mask.Length];
		for (int i = 0; i < h; i++)
		{
			int num = -r - 1;
			for (int j = 0; j < w; j++)
			{
				if (mask[i * w + j])
				{
					num = j;
				}
				else if (j - num <= r)
				{
					array[i * w + j] = true;
				}
			}
			num = int.MaxValue;
			for (int num2 = w - 1; num2 >= 0; num2--)
			{
				if (mask[i * w + num2])
				{
					num = num2;
					array[i * w + num2] = true;
				}
				else if (num - num2 <= r)
				{
					array[i * w + num2] = true;
				}
			}
		}
		bool[] array2 = new bool[mask.Length];
		for (int k = 0; k < w; k++)
		{
			int num3 = -r - 1;
			for (int l = 0; l < h; l++)
			{
				if (array[l * w + k])
				{
					num3 = l;
				}
				else if (l - num3 <= r)
				{
					array2[l * w + k] = true;
				}
			}
			num3 = int.MaxValue;
			for (int num4 = h - 1; num4 >= 0; num4--)
			{
				if (array[num4 * w + k])
				{
					num3 = num4;
					array2[num4 * w + k] = true;
				}
				else if (num3 - num4 <= r)
				{
					array2[num4 * w + k] = true;
				}
			}
		}
		return array2;
	}
}
