using System;
using System.Collections.Generic;
using System.Linq;
using CodeWalker.GameFiles;
using ImageMagick;
using SharpDX;

namespace MiamiGraphics.Core.Services.Clothing;

public static class ClothingTorsoFit
{
	public sealed class ArmSkinLayout
	{
		public int TopW { get; set; }

		public int TopH { get; set; }

		public int AtlasW { get; set; }

		public int CellX { get; set; }

		public int CellW { get; set; }

		public int CellH { get; set; }
	}

	public sealed record ArmsResult(byte[] Ydd, ArmSkinLayout Layout, byte[] SkinCell, string Note);

	private enum SkinPlace : byte
	{
		None,
		Seen,
		Hidden,
		Deep
	}

	public sealed record Result(byte[] Ydd, string Note);

	private sealed class Surface
	{
		public readonly List<Vector3> Pos = new List<Vector3>();

		public readonly List<Vector3> Nrm = new List<Vector3>();

		private readonly List<(VertexData Vd, int V, int Place)> refs = new List<(VertexData, int, int)>();

		public int Count => Pos.Count;

		public IReadOnlyList<(VertexData Vd, int V, int Place)> Refs => refs;

		public Surface(DrawableModel m, bool onlyUsed = false)
		{
			Dictionary<(int, int, int), int> dictionary = new Dictionary<(int, int, int), int>();
			HashSet<VertexData> hashSet = new HashSet<VertexData>();
			HashSet<(VertexData, int)> hashSet2 = new HashSet<(VertexData, int)>();
			DrawableGeometry[] array = m.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array)
			{
				ushort[] array2 = drawableGeometry.IndexBuffer?.Indices ?? Array.Empty<ushort>();
				foreach (ushort item in array2)
				{
					hashSet2.Add((drawableGeometry.VertexData, item));
				}
			}
			Dictionary<VertexData, int[]> dictionary2 = new Dictionary<VertexData, int[]>();
			array = m.Geometries ?? Array.Empty<DrawableGeometry>();
			for (int i = 0; i < array.Length; i++)
			{
				VertexData vertexData = array[i].VertexData;
				if (vertexData == null || !hashSet.Add(vertexData))
				{
					continue;
				}
				int[] array3 = new int[vertexData.VertexCount];
				for (int k = 0; k < vertexData.VertexCount; k++)
				{
					array3[k] = -1;
					if (!onlyUsed || hashSet2.Contains((vertexData, k)))
					{
						Vector3 vector = vertexData.GetVector3(k, 0);
						(int, int, int) key = ((int)MathF.Round(vector.X * 10000f), (int)MathF.Round(vector.Y * 10000f), (int)MathF.Round(vector.Z * 10000f));
						if (!dictionary.TryGetValue(key, out var value))
						{
							value = (dictionary[key] = Pos.Count);
							Pos.Add(vector);
							Nrm.Add(Vector3.Zero);
						}
						array3[k] = value;
						refs.Add((vertexData, k, value));
					}
				}
				dictionary2[vertexData] = array3;
			}
			array = m.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry2 in array)
			{
				if (drawableGeometry2.VertexData == null || !dictionary2.TryGetValue(drawableGeometry2.VertexData, out var value2))
				{
					continue;
				}
				ushort[] array4 = drawableGeometry2.IndexBuffer?.Indices ?? Array.Empty<ushort>();
				for (int l = 0; l + 2 < array4.Length; l += 3)
				{
					int num = value2[array4[l]];
					int num2 = value2[array4[l + 1]];
					int num3 = value2[array4[l + 2]];
					if (num >= 0 && num2 >= 0 && num3 >= 0)
					{
						Vector3 vector2 = Vector3.Cross(Pos[num2] - Pos[num], Pos[num3] - Pos[num]);
						Nrm[num] += vector2;
						Nrm[num2] += vector2;
						Nrm[num3] += vector2;
					}
				}
			}
			for (int n = 0; n < Nrm.Count; n++)
			{
				Nrm[n] = ((Nrm[n].LengthSquared() > 0f) ? Vector3.Normalize(Nrm[n]) : Vector3.Zero);
			}
		}

		public void Move(float[] disp)
		{
			for (int i = 0; i < Pos.Count; i++)
			{
				Pos[i] += Nrm[i] * disp[i];
			}
			foreach (var (vertexData, v, num) in refs)
			{
				if (disp[num] != 0f)
				{
					vertexData.SetVector3(v, 0, Pos[num]);
				}
			}
		}
	}

	private sealed class TriGrid
	{
		private const float Cell = 0.02f;

		private readonly List<Vector3> pts = new List<Vector3>();

		private readonly List<Vector3> nrm = new List<Vector3>();

		private readonly Dictionary<(int, int, int), List<int>> cells = new Dictionary<(int, int, int), List<int>>();

		public static TriGrid Of(DrawableModel[] models)
		{
			TriGrid triGrid = new TriGrid();
			foreach (DrawableGeometry item in (models ?? Array.Empty<DrawableModel>()).SelectMany((DrawableModel m) => m.Geometries ?? Array.Empty<DrawableGeometry>()))
			{
				ushort[] array = item.IndexBuffer?.Indices;
				VertexData vertexData = item.VertexData;
				if (array == null || vertexData == null)
				{
					continue;
				}
				for (int num = 0; num + 2 < array.Length; num += 3)
				{
					int count = triGrid.pts.Count;
					Vector3 vector = vertexData.GetVector3(array[num], 0);
					Vector3 vector2 = vertexData.GetVector3(array[num + 1], 0);
					Vector3 vector3 = vertexData.GetVector3(array[num + 2], 0);
					triGrid.pts.Add(vector);
					triGrid.pts.Add(vector2);
					triGrid.pts.Add(vector3);
					Vector3 value = Vector3.Cross(vector2 - vector, vector3 - vector);
					triGrid.nrm.Add((value.LengthSquared() > 0f) ? Vector3.Normalize(value) : Vector3.Zero);
					(int, int, int) tuple = Key(Vector3.Min(vector, Vector3.Min(vector2, vector3)));
					(int, int, int) tuple2 = Key(Vector3.Max(vector, Vector3.Max(vector2, vector3)));
					var (num2, _, _) = tuple;
					for (; num2 <= tuple2.Item1; num2++)
					{
						for (int num3 = tuple.Item2; num3 <= tuple2.Item2; num3++)
						{
							for (int num4 = tuple.Item3; num4 <= tuple2.Item3; num4++)
							{
								if (!triGrid.cells.TryGetValue((num2, num3, num4), out List<int> value2))
								{
									value2 = (triGrid.cells[(num2, num3, num4)] = new List<int>());
								}
								value2.Add(count);
							}
						}
					}
				}
			}
			if (triGrid.pts.Count <= 0)
			{
				return null;
			}
			return triGrid;
		}

		private static (int, int, int) Key(Vector3 p)
		{
			return ((int)MathF.Floor(p.X / 0.02f), (int)MathF.Floor(p.Y / 0.02f), (int)MathF.Floor(p.Z / 0.02f));
		}

		public bool Near(Vector3 p, float r)
		{
			(int, int, int) tuple = Key(p - new Vector3(r));
			(int, int, int) tuple2 = Key(p + new Vector3(r));
			var (i, _, _) = tuple;
			for (; i <= tuple2.Item1; i++)
			{
				for (int j = tuple.Item2; j <= tuple2.Item2; j++)
				{
					for (int k = tuple.Item3; k <= tuple2.Item3; k++)
					{
						if (!cells.TryGetValue((i, j, k), out List<int> value))
						{
							continue;
						}
						foreach (int item in value)
						{
							if (DistSq(p, pts[item], pts[item + 1], pts[item + 2]) <= r * r)
							{
								return true;
							}
						}
					}
				}
			}
			return false;
		}

		public bool Ray(Vector3 o, Vector3 d, float max, out float hit, Vector3 facing = default(Vector3), float minDot = -2f, bool deepest = false)
		{
			hit = -1f;
			(int, int, int) tuple = Key(o);
			int num = tuple.Item1;
			int num2 = tuple.Item2;
			int num3 = tuple.Item3;
			int num4 = Math.Sign(d.X);
			int num5 = Math.Sign(d.Y);
			int num6 = Math.Sign(d.Z);
			float num7 = Next(o.X, num, num4, d.X);
			float num8 = Next(o.Y, num2, num5, d.Y);
			float num9 = Next(o.Z, num3, num6, d.Z);
			float num10 = ((num4 == 0) ? float.MaxValue : (0.02f / Math.Abs(d.X)));
			float num11 = ((num5 == 0) ? float.MaxValue : (0.02f / Math.Abs(d.Y)));
			float num12 = ((num6 == 0) ? float.MaxValue : (0.02f / Math.Abs(d.Z)));
			float num13 = 0f;
			while (num13 <= max)
			{
				if (cells.TryGetValue((num, num2, num3), out List<int> value))
				{
					foreach (int item in value)
					{
						if ((!(minDot > -2f) || !(Vector3.Dot(nrm[item / 3], facing) <= minDot)) && Cross(o, d, pts[item], pts[item + 1], pts[item + 2], out var t) && !(t <= 0f) && !(t > max))
						{
							if (!deepest)
							{
								hit = t;
								return true;
							}
							hit = Math.Max(hit, t);
						}
					}
				}
				if (num7 < num8 && num7 < num9)
				{
					num13 = num7;
					num += num4;
					num7 += num10;
				}
				else if (num8 < num9)
				{
					num13 = num8;
					num2 += num5;
					num8 += num11;
				}
				else
				{
					num13 = num9;
					num3 += num6;
					num9 += num12;
				}
			}
			return hit > 0f;
			static float Next(float p, int c, int s, float dd)
			{
				if (s != 0)
				{
					return ((float)(c + ((s > 0) ? 1 : 0)) * 0.02f - p) / dd;
				}
				return float.MaxValue;
			}
		}

		private static bool Cross(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
		{
			t = 0f;
			Vector3 vector = b - a;
			Vector3 vector2 = c - a;
			Vector3 right = Vector3.Cross(d, vector2);
			float num = Vector3.Dot(vector, right);
			if (MathF.Abs(num) < 1E-12f)
			{
				return false;
			}
			float num2 = 1f / num;
			Vector3 left = o - a;
			float num3 = Vector3.Dot(left, right) * num2;
			if (num3 < 0f || num3 > 1f)
			{
				return false;
			}
			Vector3 right2 = Vector3.Cross(left, vector);
			float num4 = Vector3.Dot(d, right2) * num2;
			if (num4 < 0f || num3 + num4 > 1f)
			{
				return false;
			}
			t = Vector3.Dot(vector2, right2) * num2;
			return true;
		}

		private static float DistSq(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
		{
			Vector3 vector = b - a;
			Vector3 vector2 = c - a;
			Vector3 right = p - a;
			float num = Vector3.Dot(vector, right);
			float num2 = Vector3.Dot(vector2, right);
			if (num <= 0f && num2 <= 0f)
			{
				return right.LengthSquared();
			}
			Vector3 right2 = p - b;
			float num3 = Vector3.Dot(vector, right2);
			float num4 = Vector3.Dot(vector2, right2);
			if (num3 >= 0f && num4 <= num3)
			{
				return right2.LengthSquared();
			}
			float num5 = num * num4 - num3 * num2;
			if (num5 <= 0f && num >= 0f && num3 <= 0f)
			{
				return (p - (a + num / (num - num3) * vector)).LengthSquared();
			}
			Vector3 right3 = p - c;
			float num6 = Vector3.Dot(vector, right3);
			float num7 = Vector3.Dot(vector2, right3);
			if (num7 >= 0f && num6 <= num7)
			{
				return right3.LengthSquared();
			}
			float num8 = num6 * num2 - num * num7;
			if (num8 <= 0f && num2 >= 0f && num7 <= 0f)
			{
				return (p - (a + num2 / (num2 - num7) * vector2)).LengthSquared();
			}
			float num9 = num3 * num7 - num6 * num4;
			if (num9 <= 0f && num4 - num3 >= 0f && num6 - num7 >= 0f)
			{
				return (p - (b + (num4 - num3) / (num4 - num3 + (num6 - num7)) * (c - b))).LengthSquared();
			}
			float num10 = 1f / (num9 + num8 + num5);
			return (p - (a + vector * (num8 * num10) + vector2 * (num5 * num10))).LengthSquared();
		}
	}

	private sealed class PointGrid
	{
		private readonly List<Vector3> pts;

		private readonly float cell;

		private readonly Dictionary<(int, int, int), List<int>> cells = new Dictionary<(int, int, int), List<int>>();

		public PointGrid(List<Vector3> pts, float cell)
		{
			this.pts = pts;
			this.cell = cell;
			for (int i = 0; i < pts.Count; i++)
			{
				(int, int, int) key = Key(pts[i]);
				if (!cells.TryGetValue(key, out List<int> value))
				{
					value = (cells[key] = new List<int>());
				}
				value.Add(i);
			}
		}

		private (int, int, int) Key(Vector3 p)
		{
			return ((int)MathF.Floor(p.X / cell), (int)MathF.Floor(p.Y / cell), (int)MathF.Floor(p.Z / cell));
		}

		public IEnumerable<int> Within(Vector3 p, float r)
		{
			int n = (int)MathF.Ceiling(r / cell);
			(int, int, int) tuple = Key(p);
			int x = tuple.Item1;
			int y = tuple.Item2;
			int z = tuple.Item3;
			float r2 = r * r;
			for (int i = -n; i <= n; i++)
			{
				for (int j = -n; j <= n; j++)
				{
					for (int k = -n; k <= n; k++)
					{
						if (!cells.TryGetValue((x + i, y + j, z + k), out List<int> value))
						{
							continue;
						}
						foreach (int item in value)
						{
							if ((pts[item] - p).LengthSquared() <= r2)
							{
								yield return item;
							}
						}
					}
				}
			}
		}

		public bool Any(Vector3 p, float r)
		{
			return Within(p, r).Any();
		}

		public int Nearest(Vector3 p, float r)
		{
			int result = -1;
			float num = float.MaxValue;
			foreach (int item in Within(p, r))
			{
				float num2 = (pts[item] - p).LengthSquared();
				if (num2 < num)
				{
					num = num2;
					result = item;
				}
			}
			return result;
		}
	}

	private sealed class FollowState
	{
		public readonly HashSet<VertexData> Done = new HashSet<VertexData>();

		public readonly HashSet<(int, int, int)> Places = new HashSet<(int, int, int)>();
	}

	private sealed class SkinWeights
	{
		private const float Cell = 0.04f;

		private readonly List<Vector3> pos = new List<Vector3>();

		private readonly List<(int B, float W)[]> wts = new List<(int, float)[]>();

		private readonly List<float> arm = new List<float>();

		private readonly List<int> tri = new List<int>();

		private readonly Dictionary<(int, int, int), List<int>> cells = new Dictionary<(int, int, int), List<int>>();

		private int[] stamp = Array.Empty<int>();

		private int cur;

		public static SkinWeights Of(DrawableModel[] models)
		{
			SkinWeights skinWeights = new SkinWeights();
			foreach (DrawableGeometry item2 in (models ?? Array.Empty<DrawableModel>()).SelectMany((DrawableModel m) => m.Geometries ?? Array.Empty<DrawableGeometry>()))
			{
				VertexData vertexData = item2.VertexData;
				ushort[] array = item2.IndexBuffer?.Indices;
				if (!Skinned(vertexData) || array == null)
				{
					continue;
				}
				int count = skinWeights.pos.Count;
				for (int num = 0; num < vertexData.VertexCount; num++)
				{
					(int, float)[] array2 = Weights(item2, num);
					skinWeights.pos.Add(vertexData.GetVector3(num, 0));
					skinWeights.wts.Add(array2);
					skinWeights.arm.Add(array2.Where(((int B, float W) x) => IsArmBone(x.B)).Sum(((int B, float W) x) => x.W));
				}
				for (int num2 = 0; num2 + 2 < array.Length; num2 += 3)
				{
					int num3 = count + array[num2];
					int num4 = count + array[num2 + 1];
					int num5 = count + array[num2 + 2];
					Vector3 vector = skinWeights.pos[num3];
					Vector3 vector2 = skinWeights.pos[num4];
					Vector3 vector3 = skinWeights.pos[num5];
					if (Vector3.Cross(vector2 - vector, vector3 - vector).LengthSquared() < 1E-14f)
					{
						continue;
					}
					int item = skinWeights.tri.Count / 3;
					skinWeights.tri.Add(num3);
					skinWeights.tri.Add(num4);
					skinWeights.tri.Add(num5);
					(int, int, int) tuple = Key(Vector3.Min(vector, Vector3.Min(vector2, vector3)));
					(int, int, int) tuple2 = Key(Vector3.Max(vector, Vector3.Max(vector2, vector3)));
					var (num6, _, _) = tuple;
					for (; num6 <= tuple2.Item1; num6++)
					{
						for (int num7 = tuple.Item2; num7 <= tuple2.Item2; num7++)
						{
							for (int num8 = tuple.Item3; num8 <= tuple2.Item3; num8++)
							{
								if (!skinWeights.cells.TryGetValue((num6, num7, num8), out List<int> value))
								{
									value = (skinWeights.cells[(num6, num7, num8)] = new List<int>());
								}
								value.Add(item);
							}
						}
					}
				}
			}
			skinWeights.stamp = new int[skinWeights.tri.Count / 3];
			if (!skinWeights.arm.Any((float x) => x >= 0.5f))
			{
				return null;
			}
			return skinWeights;
		}

		private static (int, int, int) Key(Vector3 p)
		{
			return ((int)MathF.Floor(p.X / 0.04f), (int)MathF.Floor(p.Y / 0.04f), (int)MathF.Floor(p.Z / 0.04f));
		}

		public bool Nearest(Vector3 p, float r, out float dist, out (int B, float W)[] w, out float armShare)
		{
			dist = 0f;
			w = Array.Empty<(int, float)>();
			armShare = 0f;
			cur++;
			float num = r * r;
			int num2 = -1;
			Vector3 vector = default;
			(int, int, int) tuple = Key(p - new Vector3(r));
			(int, int, int) tuple2 = Key(p + new Vector3(r));
			var (i, _, _) = tuple;
			for (; i <= tuple2.Item1; i++)
			{
				for (int j = tuple.Item2; j <= tuple2.Item2; j++)
				{
					for (int k = tuple.Item3; k <= tuple2.Item3; k++)
					{
						if (!cells.TryGetValue((i, j, k), out List<int> value))
						{
							continue;
						}
						foreach (int item3 in value)
						{
							if (stamp[item3] != cur)
							{
								stamp[item3] = cur;
								Vector3 vector2 = pos[tri[3 * item3]];
								Vector3 vector3 = pos[tri[3 * item3 + 1]];
								Vector3 vector4 = pos[tri[3 * item3 + 2]];
								Vector3 vector5 = Bary(p, vector2, vector3, vector4);
								float num3 = (p - (vector2 * vector5.X + vector3 * vector5.Y + vector4 * vector5.Z)).LengthSquared();
								if (num3 <= num)
								{
									num = num3;
									num2 = item3;
									vector = vector5;
								}
							}
						}
					}
				}
			}
			if (num2 < 0)
			{
				return false;
			}
			dist = MathF.Sqrt(num);
			Dictionary<int, float> dictionary = new Dictionary<int, float>();
			for (int l = 0; l < 3; l++)
			{
				int index = tri[3 * num2 + l];
				float num4 = l switch
				{
					1 => vector.Y, 
					0 => vector.X, 
					_ => vector.Z, 
				};
				if (!(num4 <= 0f))
				{
					armShare += arm[index] * num4;
					(int, float)[] array = wts[index];
					for (int m = 0; m < array.Length; m++)
					{
						(int, float) tuple4 = array[m];
						int item = tuple4.Item1;
						float item2 = tuple4.Item2;
						dictionary[item] = dictionary.GetValueOrDefault(item) + item2 * num4;
					}
				}
			}
			w = dictionary.Select((KeyValuePair<int, float> kv) => (Key: kv.Key, Value: kv.Value)).ToArray();
			return w.Length != 0;
		}

		private static Vector3 Bary(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
		{
			Vector3 left = b - a;
			Vector3 left2 = c - a;
			Vector3 right = p - a;
			float num = Vector3.Dot(left, right);
			float num2 = Vector3.Dot(left2, right);
			if (num <= 0f && num2 <= 0f)
			{
				return new Vector3(1f, 0f, 0f);
			}
			Vector3 right2 = p - b;
			float num3 = Vector3.Dot(left, right2);
			float num4 = Vector3.Dot(left2, right2);
			if (num3 >= 0f && num4 <= num3)
			{
				return new Vector3(0f, 1f, 0f);
			}
			float num5 = num * num4 - num3 * num2;
			if (num5 <= 0f && num >= 0f && num3 <= 0f)
			{
				float num6 = num / (num - num3);
				return new Vector3(1f - num6, num6, 0f);
			}
			Vector3 right3 = p - c;
			float num7 = Vector3.Dot(left, right3);
			float num8 = Vector3.Dot(left2, right3);
			if (num8 >= 0f && num7 <= num8)
			{
				return new Vector3(0f, 0f, 1f);
			}
			float num9 = num7 * num2 - num * num8;
			if (num9 <= 0f && num2 >= 0f && num8 <= 0f)
			{
				float num10 = num2 / (num2 - num8);
				return new Vector3(1f - num10, 0f, num10);
			}
			float num11 = num3 * num8 - num7 * num4;
			if (num11 <= 0f && num4 - num3 >= 0f && num7 - num8 >= 0f)
			{
				float num12 = (num4 - num3) / (num4 - num3 + (num7 - num8));
				return new Vector3(0f, 1f - num12, num12);
			}
			float num13 = 1f / (num11 + num9 + num5);
			float num14 = num9 * num13;
			float num15 = num5 * num13;
			return new Vector3(1f - num14 - num15, num14, num15);
		}
	}

	private const int AtlasPad = 8;

	private const float ArmsSkipHigh = 0.002f;

	private const float ArmsSkipLow = 0.008f;

	private const float ArmsUnderReach = 0.02f;

	private const float HandCoverShare = 0.8f;

	private const float HandCoverReach = 0.01f;

	private const float SkinPokeReach = 0.03f;

	private const float SkinMaxSink = 0.02f;

	private const float SkinSeeReach = 0.25f;

	private const float SkinBelowZ = 0.85f;

	private static readonly Vector3[] SeeDirs = new (float, int)[5]
	{
		(0f, 1),
		(30f, 6),
		(55f, 10),
		(72f, 14),
		(84f, 18)
	}.SelectMany(((float, int) r) => Enumerable.Range(0, r.Item2).Select((int k) =>
	{
		float x = r.Item1 * (float)Math.PI / 180f;
		float x2 = (float)Math.PI * 2f * ((float)k + 0.5f * (float)((r.Item2 % 2 == 0) ? 1 : 0)) / (float)r.Item2;
		return new Vector3(MathF.Sin(x) * MathF.Cos(x2), MathF.Sin(x) * MathF.Sin(x2), MathF.Cos(x));
	})).ToArray();

	private static readonly Vector3[] InnerPts = new Vector3[7]
	{
		new Vector3(1f / 3f, 1f / 3f, 1f / 3f),
		new Vector3(0.5f, 0.5f, 0f),
		new Vector3(0f, 0.5f, 0.5f),
		new Vector3(0.5f, 0f, 0.5f),
		new Vector3(2f / 3f, 1f / 6f, 1f / 6f),
		new Vector3(1f / 6f, 2f / 3f, 1f / 6f),
		new Vector3(1f / 6f, 1f / 6f, 2f / 3f)
	};

	private const int Tc = 6;

	public const string ArmsMark = "miami_arms_";

	public const float GloveLift = 0.002f;

	public const float TopGloveLift = 0.004f;

	public const float SleeveGap = 0.005f;

	private const float CoverReach = 0.025f;

	private const float CoverSide = 0.012f;

	private const float CoverMaxPush = 0.04f;

	private const float CoverRadius = 0.03f;

	private const float SkinSample = 0.01f;

	private const float EdgeGap = 0.5f;

	private const float EdgeFree = 0.02f;

	private const float ShapeSlack = 0.01f;

	private const float ShapeBack = 0.03f;

	private const float ShapeAhead = 0.04f;

	private const int P = 0;

	private const int W = 1;

	private const int I = 2;

	private const float TextureGloveShare = 0.2f;

	private const float FollowNear = 0.04f;

	private const float FollowFar = 0.08f;

	private static SkinPlace PlaceUnder(TriGrid fabric, TriGrid body, Vector3 p, Vector3 n, out float sink)
	{
		sink = 0f;
		if (fabric == null || n == Vector3.Zero)
		{
			return SkinPlace.Seen;
		}
		sink = SinkUnder(fabric, p, n);
		if (sink > 0.02f)
		{
			sink = 0.02f;
			return SkinPlace.Deep;
		}
		Vector3 o = p - n * sink;
		Vector3 vector = Vector3.Normalize(Vector3.Cross(n, (Math.Abs(n.X) < 0.9f) ? Vector3.UnitX : Vector3.UnitY));
		Vector3 vector2 = Vector3.Cross(n, vector);
		Vector3[] seeDirs = SeeDirs;
		for (int i = 0; i < seeDirs.Length; i++)
		{
			Vector3 vector3 = seeDirs[i];
			Vector3 vector4 = vector * vector3.X + vector2 * vector3.Y + n * vector3.Z;
			if (!(vector4.Z < -0.85f) && !fabric.Ray(o, vector4, 0.25f, out var hit, vector4, 0f) && (body == null || !body.Ray(o, vector4, 0.25f, out hit, vector4, 0f)))
			{
				return SkinPlace.Seen;
			}
		}
		return SkinPlace.Hidden;
	}

	private static float SinkUnder(TriGrid fabric, Vector3 p, Vector3 n)
	{
		if (!(n != Vector3.Zero) || !fabric.Ray(p + n * 0.005f, -n, 0.035f, out var hit, n, 0.2f, deepest: true))
		{
			return 0f;
		}
		return hit;
	}

	private static List<(DrawableGeometry G, ushort[] Keep)> SkinUnderFabric(DrawableModel m, TriGrid fabric, TriGrid body, bool strict, Func<DrawableGeometry, int, Vector3, bool> want, out int hidden, out int sunk)
	{
		Surface surf = new Surface(m);
		Dictionary<VertexData, int[]> dictionary = new Dictionary<VertexData, int[]>();
		foreach (var (vertexData, num, num2) in surf.Refs)
		{
			if (!dictionary.TryGetValue(vertexData, out var value))
			{
				value = (dictionary[vertexData] = new int[vertexData.VertexCount]);
			}
			value[num] = num2;
		}
		SkinPlace[] state = new SkinPlace[surf.Count];
		float[] sink = new float[surf.Count];
		List<(DrawableGeometry, ushort[])> list = new List<(DrawableGeometry, ushort[])>();
		hidden = 0;
		DrawableGeometry[] array2 = m.Geometries ?? Array.Empty<DrawableGeometry>();
		foreach (DrawableGeometry drawableGeometry in array2)
		{
			VertexData vertexData2 = drawableGeometry.VertexData;
			ushort[] array3 = drawableGeometry.IndexBuffer?.Indices;
			if (vertexData2 == null || array3 == null || !dictionary.TryGetValue(vertexData2, out var value2))
			{
				continue;
			}
			bool[] array4 = new bool[vertexData2.VertexCount];
			for (int j = 0; j < vertexData2.VertexCount; j++)
			{
				array4[j] = want(drawableGeometry, j, surf.Nrm[value2[j]]);
			}
			List<ushort> list2 = new List<ushort>();
			for (int k = 0; k + 2 < array3.Length; k += 3)
			{
				if (!array4[array3[k]] && !array4[array3[k + 1]] && !array4[array3[k + 2]])
				{
					continue;
				}
				int num3 = value2[array3[k]];
				int num4 = value2[array3[k + 1]];
				int num5 = value2[array3[k + 2]];
				SkinPlace skinPlace = Place(num3);
				SkinPlace skinPlace2 = Place(num4);
				SkinPlace skinPlace3 = Place(num5);
				if ((skinPlace != SkinPlace.Seen && skinPlace2 != SkinPlace.Seen && skinPlace3 != SkinPlace.Seen) || (strict && (skinPlace == SkinPlace.Deep || skinPlace2 == SkinPlace.Deep || skinPlace3 == SkinPlace.Deep)))
				{
					hidden++;
					continue;
				}
				float num6 = 0f;
				if (fabric != null)
				{
					Vector3[] innerPts = InnerPts;
					for (int l = 0; l < innerPts.Length; l++)
					{
						Vector3 vector = innerPts[l];
						Vector3 value3 = surf.Nrm[num3] * vector.X + surf.Nrm[num4] * vector.Y + surf.Nrm[num5] * vector.Z;
						if (value3.LengthSquared() > 0f)
						{
							num6 = Math.Max(num6, SinkUnder(fabric, At(num3) * vector.X + At(num4) * vector.Y + At(num5) * vector.Z, Vector3.Normalize(value3)));
						}
					}
				}
				if (num6 > 0f)
				{
					float num7 = 0.02f - Math.Max(sink[num3], Math.Max(sink[num4], sink[num5]));
					if (strict && num6 > num7)
					{
						hidden++;
						continue;
					}
					num6 = Math.Min(num6, num7);
					if (num6 > 0f)
					{
						sink[num3] += num6;
						sink[num4] += num6;
						sink[num5] += num6;
					}
				}
				list2.Add(array3[k]);
				list2.Add(array3[k + 1]);
				list2.Add(array3[k + 2]);
			}
			if (list2.Count > 0)
			{
				list.Add((drawableGeometry, list2.ToArray()));
			}
		}
		sunk = sink.Count((float x) => x > 0f);
		surf.Move(sink.Select((float x) => 0f - x).ToArray());
		return list;
		Vector3 At(int pl)
		{
			return surf.Pos[pl] - surf.Nrm[pl] * sink[pl];
		}
		SkinPlace Place(int pl)
		{
			if (state[pl] == SkinPlace.None)
			{
				state[pl] = PlaceUnder(fabric, body, surf.Pos[pl], surf.Nrm[pl], out sink[pl]);
			}
			return state[pl];
		}
	}

	public static ArmsResult AddArms(byte[] topYdd, int topW, int topH, byte[] srcTorsoYdd, byte[] srcSkinYtd, byte[] tgtTorsoYdd)
	{
		YddFile yddFile = new YddFile();
		yddFile.Load(tgtTorsoYdd);
		YddFile yddFile2 = new YddFile();
		yddFile2.Load(srcTorsoYdd);
		YddFile yddFile3 = new YddFile();
		yddFile3.Load(topYdd);
		if (HasArms(yddFile3))
		{
			return null;
		}
		Drawable drawable = yddFile.Drawables?.FirstOrDefault();
		Drawable drawable2 = yddFile2.Drawables?.FirstOrDefault();
		Drawable drawable3 = yddFile3.Drawables?.FirstOrDefault();
		if (drawable == null || drawable2 == null || drawable3?.DrawableModels?.High == null)
		{
			return null;
		}
		bool[] ownHands = MissingHands(drawable2, drawable);
		DrawableModel[][] array = new DrawableModel[4][]
		{
			drawable3.DrawableModels.High,
			drawable3.DrawableModels.Med,
			drawable3.DrawableModels.Low,
			drawable3.DrawableModels.VLow
		};
		List<(DrawableModel, DrawableGeometry, ushort[])> list = new List<(DrawableModel, DrawableGeometry, ushort[])>();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		for (int i = 0; i < array.Length; i++)
		{
			DrawableModel[] array2 = array[i];
			if (array2 == null || array2.Length <= 0)
			{
				continue;
			}
			DrawableModel[] array3 = TorsoLod(drawable2.DrawableModels, i);
			TriGrid tgtSurf = TriGrid.Of(TorsoLod(drawable.DrawableModels, i));
			if (array3 == null)
			{
				continue;
			}
			float skip = ((i == 0) ? 0.002f : 0.008f);
			TriGrid fabric = TriGrid.Of(array2);
			YddFile yddFile4 = new YddFile();
			yddFile4.Load(srcTorsoYdd);
			DrawableModel[] array4 = TorsoLod(yddFile4.Drawables[0].DrawableModels, i);
			for (int j = 0; j < array4.Length; j++)
			{
				int hidden;
				int sunk;
				foreach (var (item, array5) in SkinUnderFabric(array4[j], fabric, tgtSurf, i == 0, (DrawableGeometry g, int v3, Vector3 n) =>
				{
					Vector3 vector3 = g.VertexData.GetVector3(v3, 0);
					float hit;
					return (HandShare(g, v3) < 0.5f || ownHands[Side(vector3)]) && (tgtSurf == null || (!tgtSurf.Near(vector3, skip) && (!(n != Vector3.Zero) || !tgtSurf.Ray(vector3, n, 0.02f, out hit, n, 0.2f))));
				}, out hidden, out sunk))
				{
					if (i == 0)
					{
						num += array5.Length / 3;
					}
					list.Add((array2.FirstOrDefault((DrawableModel m) => m.HasSkin != 0) ?? array2[0], item, array5));
				}
				if (i == 0)
				{
					num2 += hidden;
					num3 += sunk;
				}
			}
		}
		if (num == 0)
		{
			return null;
		}
		((byte[], int, int), (byte[], int, int)?, (byte[], int, int)?) tuple2 = SkinMaps(drawable2, srcSkinYtd);
		float num4 = float.MaxValue;
		float num5 = float.MaxValue;
		float num6 = float.MinValue;
		float num7 = float.MinValue;
		Dictionary<VertexData, (float, float)> dictionary = new Dictionary<VertexData, (float, float)>();
		foreach (var item6 in list)
		{
			DrawableGeometry item2 = item6.Item2;
			ushort[] item3 = item6.Item3;
			VertexData vertexData = item2.VertexData;
			ushort[] array6;
			if (!dictionary.TryGetValue(vertexData, out var value))
			{
				float num8 = float.MaxValue;
				float num9 = float.MaxValue;
				array6 = item3;
				foreach (ushort v in array6)
				{
					Vector2 uv = GetUv(vertexData, v);
					num8 = Math.Min(num8, uv.X);
					num9 = Math.Min(num9, uv.Y);
				}
				value = (dictionary[vertexData] = (MathF.Floor(num8), MathF.Floor(num9)));
			}
			array6 = item3;
			foreach (ushort v2 in array6)
			{
				Vector2 vector = GetUv(vertexData, v2) - new Vector2(value.Item1, value.Item2);
				num4 = Math.Min(num4, vector.X);
				num5 = Math.Min(num5, vector.Y);
				num6 = Math.Max(num6, vector.X);
				num7 = Math.Max(num7, vector.Y);
			}
		}
		float num10 = 2f / (float)tuple2.Item1.Item2;
		float num11 = 2f / (float)tuple2.Item1.Item3;
		RectangleF rect = new RectangleF(Math.Max(0f, num4 - num10), Math.Max(0f, num5 - num11), 0f, 0f);
		rect.Width = Math.Min(1f, num6 + num10) - rect.X;
		rect.Height = Math.Min(1f, num7 + num11) - rect.Y;
		if (rect.Width <= 0f || rect.Height <= 0f)
		{
			return null;
		}
		int num12 = Math.Max(4, (int)MathF.Ceiling(rect.Width * (float)tuple2.Item1.Item2));
		int num13 = Math.Max(4, (int)MathF.Ceiling(rect.Height * (float)tuple2.Item1.Item3));
		float num14 = Math.Min(1f, (float)topH / (float)num13);
		ArmSkinLayout armSkinLayout = new ArmSkinLayout
		{
			TopW = topW,
			TopH = topH,
			CellW = Math.Max(4, (int)((float)num12 * num14)),
			CellH = Math.Max(4, (int)((float)num13 * num14))
		};
		armSkinLayout.CellX = topW + 24;
		armSkinLayout.AtlasW = (armSkinLayout.CellX + armSkinLayout.CellW + 8 + 3) / 4 * 4;
		List<VertexData> list2 = (from g in ClothingRebind.Lods(drawable3).SelectMany((DrawableModel m) => m.Geometries ?? Array.Empty<DrawableGeometry>())
			select g.VertexData into vertexData4
			where vertexData4 != null
			select vertexData4).Distinct().ToList();
		Dictionary<VertexData, float> dictionary2 = new Dictionary<VertexData, float>();
		foreach (VertexData item7 in list2)
		{
			if (((item7.Info.Flags >> 6) & 1) != 0)
			{
				float num15 = float.MaxValue;
				float num16 = float.MinValue;
				for (int num17 = 0; num17 < item7.VertexCount; num17++)
				{
					float x = GetUv(item7, num17).X;
					num15 = Math.Min(num15, x);
					num16 = Math.Max(num16, x);
				}
				float num18 = MathF.Floor(num15);
				if (num16 - num18 > 1.001f)
				{
					return null;
				}
				dictionary2[item7] = num18;
			}
		}
		VertexData key;
		foreach (KeyValuePair<VertexData, float> item8 in dictionary2)
		{
			item8.Deconstruct(out key, out var value2);
			VertexData vertexData2 = key;
			float num19 = value2;
			for (int num20 = 0; num20 < vertexData2.VertexCount; num20++)
			{
				Vector2 uv2 = GetUv(vertexData2, num20);
				SetUv(vertexData2, num20, new Vector2((8f + (uv2.X - num19) * (float)topW) / (float)armSkinLayout.AtlasW, uv2.Y));
			}
		}
		foreach (KeyValuePair<VertexData, (float, float)> item9 in dictionary)
		{
			item9.Deconstruct(out key, out var value3);
			VertexData vertexData3 = key;
			(float, float) tuple4 = value3;
			for (int num21 = 0; num21 < vertexData3.VertexCount; num21++)
			{
				Vector2 vector2 = GetUv(vertexData3, num21) - new Vector2(tuple4.Item1, tuple4.Item2);
				float num22 = (vector2.X - rect.X) / rect.Width;
				float num23 = (vector2.Y - rect.Y) / rect.Height;
				SetUv(vertexData3, num21, new Vector2(((float)armSkinLayout.CellX + num22 * (float)armSkinLayout.CellW) / (float)armSkinLayout.AtlasW, num23 * (float)armSkinLayout.CellH / (float)topH));
			}
		}
		foreach (IGrouping<DrawableModel, (DrawableModel, DrawableGeometry, ushort[])> item10 in list.GroupBy(((DrawableModel Top, DrawableGeometry G, ushort[] Keep) tuple5) => tuple5.Top))
		{
			DrawableModel key2 = item10.Key;
			List<DrawableGeometry> list3 = (key2.Geometries ?? Array.Empty<DrawableGeometry>()).ToList();
			List<ushort> list4 = (key2.ShaderMapping ?? Array.Empty<ushort>()).ToList();
			DrawableGeometry drawableGeometry = list3.FirstOrDefault();
			foreach (var item11 in item10)
			{
				DrawableGeometry item4 = item11.Item2;
				ushort[] item5 = item11.Item3;
				item4.IndexBuffer.Indices = item5;
				item4.Shader = drawableGeometry?.Shader;
				item4.ShaderID = drawableGeometry?.ShaderID ?? 0;
				list3.Add(item4);
				list4.Add(item4.ShaderID);
			}
			key2.Geometries = list3.ToArray();
			ushort num24 = (key2.GeometriesCount3 = (ushort)list3.Count);
			ushort geometriesCount = (key2.GeometriesCount2 = num24);
			key2.GeometriesCount1 = geometriesCount;
			key2.ShaderMapping = list4.ToArray();
		}
		Dictionary<Texture, Texture> made = new Dictionary<Texture, Texture>();
		ShaderFX[] array7 = drawable3.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		for (int j = 0; j < array7.Length; j++)
		{
			ShaderParametersBlock parametersList = array7[j].ParametersList;
			for (int num27 = 0; num27 < (parametersList?.Count ?? 0); num27++)
			{
				string a = parametersList.Hashes[num27].ToString();
				bool flag = string.Equals(a, "bumpsampler", StringComparison.OrdinalIgnoreCase);
				bool flag2 = string.Equals(a, "specsampler", StringComparison.OrdinalIgnoreCase);
				if ((flag || flag2) && parametersList.Parameters[num27].Data is Texture { Width: not 0 } texture)
				{
					if (!made.TryGetValue(texture, out Texture value4))
					{
						(byte[], int, int)? cell = (flag ? tuple2.Item2 : tuple2.Item3);
						(int, int, int) fill = (flag ? (128, 128, 255) : (0, 0, 0));
						byte[] top = ClothingCombo.Pixels(texture);
						int num28 = Math.Max(4, (int)Math.Round((double)(int)texture.Width * (double)armSkinLayout.AtlasW / (double)topW) / 4 * 4);
						int height = texture.Height;
						byte[] bgra = Compose(armSkinLayout, num28, height, top, texture.Width, texture.Height, cell, rect, fill);
						value4 = ClothingCombo.MakeTexture("miami_arms_" + texture.Name, bgra, num28, height, drawable3);
						made[texture] = value4;
					}
					parametersList.Parameters[num27].Data = value4;
				}
			}
		}
		List<Texture> list5 = (drawable3.ShaderGroup.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>()).Select((Texture texture2) => (!made.TryGetValue(texture2, out Texture value5)) ? texture2 : value5).ToList();
		foreach (Texture value6 in made.Values)
		{
			if (!list5.Contains(value6))
			{
				list5.Add(value6);
			}
		}
		if (made.Count == 0)
		{
			list5.Add(ClothingCombo.MakeTexture("miami_arms_mark", new byte[64], 4, 4, drawable3));
		}
		TextureDictionary textureDictionary = new TextureDictionary();
		textureDictionary.BuildFromTextureList(list5);
		drawable3.ShaderGroup.TextureDictionary = textureDictionary;
		ClothingRebind.Finish(drawable3);
		byte[] skinCell = Crop(tuple2.Item1, rect, armSkinLayout.CellW, armSkinLayout.CellH);
		return new ArmsResult(yddFile3.Save(), armSkinLayout, skinCell, $"добавлена кожа рук торса верха ({num} треугольников, под тканью убрано {num2}, утоплено вершин {num3}), атлас {armSkinLayout.AtlasW}×{topH}");
	}

	private static bool[] MissingHands(Drawable src, Drawable tgt)
	{
		TriGrid triGrid = TriGrid.Of(tgt.DrawableModels?.High);
		int[] array = new int[2];
		int[] array2 = new int[2];
		foreach (DrawableGeometry item in (src.DrawableModels?.High ?? Array.Empty<DrawableModel>()).SelectMany((DrawableModel m) => m.Geometries ?? Array.Empty<DrawableGeometry>()))
		{
			VertexData vertexData = item.VertexData;
			ushort[] array3 = item.IndexBuffer?.Indices;
			if (vertexData == null || array3 == null)
			{
				continue;
			}
			foreach (ushort item2 in array3.Distinct())
			{
				if (!(HandShare(item, item2) < 0.5f))
				{
					Vector3 vector = vertexData.GetVector3(item2, 0);
					array[Side(vector)]++;
					if (triGrid != null && triGrid.Near(vector, 0.01f))
					{
						array2[Side(vector)]++;
					}
				}
			}
		}
		return new bool[2]
		{
			array[0] > 0 && (float)array2[0] < (float)array[0] * 0.8f,
			array[1] > 0 && (float)array2[1] < (float)array[1] * 0.8f
		};
	}

	private static int Side(Vector3 p)
	{
		return (!(p.X < 0f)) ? 1 : 0;
	}

	public static bool AddsHands(byte[] srcTorsoYdd, byte[] tgtTorsoYdd)
	{
		YddFile yddFile = new YddFile();
		yddFile.Load(srcTorsoYdd);
		YddFile yddFile2 = new YddFile();
		yddFile2.Load(tgtTorsoYdd);
		Drawable drawable = yddFile.Drawables?.FirstOrDefault();
		Drawable drawable2 = yddFile2.Drawables?.FirstOrDefault();
		if (drawable != null && drawable2 != null)
		{
			return MissingHands(drawable, drawable2).Any((bool x) => x);
		}
		return false;
	}

	public static bool HasArms(byte[] ydd)
	{
		YddFile yddFile = new YddFile();
		yddFile.Load(ydd);
		return HasArms(yddFile);
	}

	private static bool HasArms(YddFile y)
	{
		return (y.Drawables ?? Array.Empty<Drawable>()).Any((Drawable d) => (d.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>()).Any((Texture t) => t != null && t.Name?.StartsWith("miami_arms_", StringComparison.OrdinalIgnoreCase) == true));
	}

	public static byte[] WidenDiffuse(byte[] ytdBytes, ArmSkinLayout l, byte[] skinCell)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(ytdBytes);
		Texture[] source = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
		Texture texture = source.FirstOrDefault((Texture t) => t != null && t.Name?.Contains("diff", StringComparison.OrdinalIgnoreCase) == true) ?? source.OrderByDescending((Texture t) => t.Width * t.Height).FirstOrDefault();
		if (texture == null)
		{
			return ytdBytes;
		}
		if (IsWidened(texture.Width, texture.Height, l))
		{
			return ytdBytes;
		}
		byte[] top = ClothingCombo.Pixels(texture);
		int num = Math.Max(4, (int)Math.Round((double)(int)texture.Width * (double)l.AtlasW / (double)l.TopW) / 4 * 4);
		int height = texture.Height;
		using MagickImage magickImage = new MagickImage(Compose(cell: (skinCell, l.CellW, l.CellH), l: l, ow: num, oh: height, top: top, tw: texture.Width, th: texture.Height, rect: new RectangleF(0f, 0f, 1f, 1f), fill: (R: 0, G: 0, B: 0)), new MagickReadSettings
		{
			Width = (uint)num,
			Height = (uint)height,
			Format = MagickFormat.Bgra,
			Depth = 8u
		});
		return ClothingWorks.ReplaceTexture(ytdBytes, magickImage.ToByteArray(MagickFormat.Png32));
	}

	public static byte[] NarrowDiffuse(byte[] ytdBytes, ArmSkinLayout l)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(ytdBytes);
		Texture[] source = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
		Texture texture = source.FirstOrDefault((Texture t) => t != null && t.Name?.Contains("diff", StringComparison.OrdinalIgnoreCase) == true) ?? source.OrderByDescending((Texture t) => t.Width * t.Height).FirstOrDefault();
		if (texture == null || !IsWidened(texture.Width, texture.Height, l))
		{
			return ytdBytes;
		}
		byte[] item = ClothingCombo.Pixels(texture);
		int num = Math.Max(4, (int)Math.Round((double)(int)texture.Width * (double)l.TopW / (double)l.AtlasW) / 4 * 4);
		int height = texture.Height;
		using MagickImage magickImage = new MagickImage(Crop(rect: new RectangleF(8f / (float)l.AtlasW, 0f, (float)l.TopW / (float)l.AtlasW, 1f), src: (Px: item, W: texture.Width, H: texture.Height), w: num, h: height), new MagickReadSettings
		{
			Width = (uint)num,
			Height = (uint)height,
			Format = MagickFormat.Bgra,
			Depth = 8u
		});
		return ClothingWorks.ReplaceTexture(ytdBytes, magickImage.ToByteArray(MagickFormat.Png32));
	}

	public static byte[] CellToPng(byte[] cell, ArmSkinLayout l)
	{
		using MagickImage magickImage = new MagickImage(cell, new MagickReadSettings
		{
			Width = (uint)l.CellW,
			Height = (uint)l.CellH,
			Format = MagickFormat.Bgra,
			Depth = 8u
		});
		return magickImage.ToByteArray(MagickFormat.Png32);
	}

	public static byte[] WidenDiffusePng(byte[] ytdBytes, ArmSkinLayout l, byte[] cellPng)
	{
		using MagickImage magickImage = new MagickImage(cellPng);
		if (magickImage.Width != l.CellW || magickImage.Height != l.CellH)
		{
			magickImage.Resize(new MagickGeometry((uint)l.CellW, (uint)l.CellH)
			{
				IgnoreAspectRatio = true
			});
		}
		magickImage.Depth = 8u;
		return WidenDiffuse(ytdBytes, l, magickImage.ToByteArray(MagickFormat.Bgra));
	}

	public static bool IsWidened(int w, int h, ArmSkinLayout l)
	{
		if (h > 0)
		{
			return Math.Abs((double)w / (double)h - (double)l.AtlasW / (double)l.TopH) < Math.Abs((double)w / (double)h - (double)l.TopW / (double)l.TopH);
		}
		return false;
	}

	private static ((byte[] Px, int W, int H) Diffuse, (byte[] Px, int W, int H)? Normal, (byte[] Px, int W, int H)? Spec) SkinMaps(Drawable torso, byte[] skinYtd)
	{
		return (Diffuse: ClothingCombo.DecodeDiffuse(skinYtd, "кожа торса"), Normal: Emb("bumpsampler"), Spec: Emb("specsampler"));
		(byte[], int, int)? Emb(string param)
		{
			ShaderFX[] array = torso.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
			for (int i = 0; i < array.Length; i++)
			{
				ShaderParametersBlock parametersList = array[i].ParametersList;
				for (int j = 0; j < (parametersList?.Count ?? 0); j++)
				{
					if (string.Equals(parametersList.Hashes[j].ToString(), param, StringComparison.OrdinalIgnoreCase) && parametersList.Parameters[j].Data is Texture { Width: >0 } texture)
					{
						try
						{
							return (ClothingCombo.Pixels(texture), texture.Width, texture.Height);
						}
						catch
						{
							return null;
						}
					}
				}
			}
			return null;
		}
	}

	private static byte[] Compose(ArmSkinLayout l, int ow, int oh, byte[] top, int tw, int th, (byte[] Px, int W, int H)? cell, RectangleF rect, (int R, int G, int B) fill)
	{
		byte[] array = new byte[ow * oh * 4];
		float num = l.TopW + 16;
		for (int i = 0; i < oh; i++)
		{
			float num2 = ((float)i + 0.5f) / (float)oh * (float)l.TopH;
			for (int j = 0; j < ow; j++)
			{
				float num3 = ((float)j + 0.5f) / (float)ow * (float)l.AtlasW;
				int num4 = (i * ow + j) * 4;
				if (num3 < num)
				{
					Sample(top, tw, th, (num3 - 8f) / (float)l.TopW, num2 / (float)l.TopH, array, num4);
					continue;
				}
				float num5 = Math.Clamp((num3 - (float)l.CellX) / (float)l.CellW, 0f, 1f);
				float num6 = Math.Clamp(num2 / (float)l.CellH, 0f, 1f);
				if (cell.HasValue)
				{
					(byte[], int, int) valueOrDefault = cell.GetValueOrDefault();
					Sample(valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3, rect.X + num5 * rect.Width, rect.Y + num6 * rect.Height, array, num4);
					continue;
				}
				array[num4] = (byte)fill.B;
				array[num4 + 1] = (byte)fill.G;
				array[num4 + 2] = (byte)fill.R;
				array[num4 + 3] = byte.MaxValue;
			}
		}
		return array;
	}

	private static byte[] Crop((byte[] Px, int W, int H) src, RectangleF rect, int w, int h)
	{
		byte[] array = new byte[w * h * 4];
		for (int i = 0; i < h; i++)
		{
			for (int j = 0; j < w; j++)
			{
				Sample(src.Px, src.W, src.H, rect.X + ((float)j + 0.5f) / (float)w * rect.Width, rect.Y + ((float)i + 0.5f) / (float)h * rect.Height, array, (i * w + j) * 4);
			}
		}
		return array;
	}

	private static void Sample(byte[] px, int w, int h, float u, float v, byte[] o, int at)
	{
		float num = Math.Clamp(u, 0f, 1f) * (float)w - 0.5f;
		float num2 = Math.Clamp(v, 0f, 1f) * (float)h - 0.5f;
		int num3 = Math.Clamp((int)MathF.Floor(num), 0, w - 1);
		int num4 = Math.Clamp((int)MathF.Floor(num2), 0, h - 1);
		int num5 = Math.Min(num3 + 1, w - 1);
		int num6 = Math.Min(num4 + 1, h - 1);
		float num7 = Math.Clamp(num - (float)num3, 0f, 1f);
		float num8 = Math.Clamp(num2 - (float)num4, 0f, 1f);
		for (int i = 0; i < 4; i++)
		{
			float num9 = (float)(int)px[(num4 * w + num3) * 4 + i] * (1f - num7) + (float)(int)px[(num4 * w + num5) * 4 + i] * num7;
			float num10 = (float)(int)px[(num6 * w + num3) * 4 + i] * (1f - num7) + (float)(int)px[(num6 * w + num5) * 4 + i] * num7;
			o[at + i] = (byte)Math.Round(num9 * (1f - num8) + num10 * num8);
		}
	}

	private static Vector2 GetUv(VertexData vd, int v)
	{
		if (vd.Info.GetComponentType(6) != VertexComponentType.Half2)
		{
			return vd.GetVector2(v, 6);
		}
		return new Vector2(vd.GetHalf2(v, 6).X, vd.GetHalf2(v, 6).Y);
	}

	private static void SetUv(VertexData vd, int v, Vector2 uv)
	{
		if (vd.Info.GetComponentType(6) == VertexComponentType.Half2)
		{
			vd.SetHalf2(v, 6, new Half2(uv.X, uv.Y));
		}
		else
		{
			vd.SetVector2(v, 6, uv);
		}
	}

	private static float LodScale(int lod)
	{
		return Math.Min(lod, 2) + 1;
	}

	private static float ShapeRoom(Surface s, int place, TriGrid shape, int lod, SkinWeights weights)
	{
		Vector3 vector = s.Pos[place];
		Vector3 vector2 = s.Nrm[place];
		float num = 0.01f * LodScale(lod) + ((lod == 1 && weights != null && weights.Nearest(vector, 0.08f, out float _, out (int, float)[] w, out float _)) ? (Elbow(w) * 0.04f) : 0f);
		if (vector2 == Vector3.Zero)
		{
			return num;
		}
		if (!shape.Ray(vector - vector2 * 0.03f, vector2, 0.07f, out var hit, vector2, 0.3f, deepest: true))
		{
			return num;
		}
		return Math.Max(0f, hit - 0.03f + num);
	}

	private static float Elbow((int B, float W)[] w)
	{
		float num = 0f;
		float num2 = 0f;
		float num3 = 0f;
		for (int i = 0; i < w.Length; i++)
		{
			var (num4, num5) = w[i];
			bool flag;
			switch (num4)
			{
			case 40:
			case 66:
			case 69:
			case 95:
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				num += num5;
				continue;
			}
			switch (num4)
			{
			case 41:
			case 65:
			case 70:
			case 94:
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				num2 += num5;
			}
			else if ((num4 == 67 || num4 == 96) ? true : false)
			{
				num3 += num5;
			}
		}
		return Math.Clamp(Math.Max(num3 * 2f, 2f * Math.Min(num, num2)), 0f, 1f);
	}

	public static Result GlovesOnly(byte[] glovesYdd, byte[] bareYdd)
	{
		YddFile yddFile = new YddFile();
		yddFile.Load(bareYdd);
		TriGrid triGrid = TriGrid.Of(yddFile.Drawables?.FirstOrDefault()?.DrawableModels?.High);
		if (triGrid == null)
		{
			return null;
		}
		YddFile yddFile2 = new YddFile();
		yddFile2.Load(glovesYdd);
		int num = 0;
		int num2 = 0;
		bool flag = false;
		Drawable[] array = yddFile2.Drawables ?? Array.Empty<Drawable>();
		foreach (Drawable drawable in array)
		{
			DrawableModel[] source = drawable.DrawableModels?.High ?? Array.Empty<DrawableModel>();
			List<Vector3> list = new List<Vector3>();
			List<bool> list2 = new List<bool>();
			List<bool> list3 = new List<bool>();
			foreach (DrawableGeometry item in source.SelectMany((DrawableModel m) => m.Geometries ?? Array.Empty<DrawableGeometry>()))
			{
				for (int num3 = 0; num3 < (item.VertexData?.VertexCount ?? 0); num3++)
				{
					Vector3 vector = item.VertexData.GetVector3(num3, 0);
					list.Add(vector);
					list2.Add(!triGrid.Near(vector, 0.001f));
					list3.Add(HandShare(item, num3) >= 0.5f);
				}
			}
			int num4 = Enumerable.Count(list2, (bool x) => x);
			int num5 = Enumerable.Count(list3, (bool x) => x);
			if (list.Count == 0 || (double)num4 > (double)list.Count * 0.95)
			{
				return null;
			}
			if ((float)num4 < (float)num5 * 0.2f)
			{
				if (num5 == 0)
				{
					return null;
				}
				flag = true;
				for (int num6 = 0; num6 < list2.Count; num6++)
				{
					list2[num6] |= list3[num6];
				}
			}
			PointGrid pointGrid = new PointGrid(list, 0.01f);
			foreach (DrawableModel item2 in ClothingRebind.Lods(drawable))
			{
				bool flag2 = Enumerable.Contains(source, item2);
				List<(DrawableGeometry, int[])> list4 = new List<(DrawableGeometry, int[])>();
				DrawableGeometry[] array2 = item2.Geometries ?? Array.Empty<DrawableGeometry>();
				foreach (DrawableGeometry drawableGeometry in array2)
				{
					VertexData vertexData = drawableGeometry.VertexData;
					ushort[] array3 = drawableGeometry.IndexBuffer?.Indices;
					if (vertexData == null || array3 == null)
					{
						continue;
					}
					bool[] array4 = new bool[vertexData.VertexCount];
					for (int num8 = 0; num8 < vertexData.VertexCount; num8++)
					{
						Vector3 vector2 = vertexData.GetVector3(num8, 0);
						if (flag2)
						{
							array4[num8] = !triGrid.Near(vector2, 0.001f) || (flag && HandShare(drawableGeometry, num8) >= 0.5f);
							continue;
						}
						int num9 = pointGrid.Nearest(vector2, 0.05f);
						array4[num8] = num9 >= 0 && list2[num9];
					}
					List<int> list5 = new List<int>();
					for (int num10 = 0; num10 + 2 < array3.Length; num10 += 3)
					{
						int num11 = array3[num10];
						int num12 = array3[num10 + 1];
						int num13 = array3[num10 + 2];
						int num14 = (array4[num11] ? 1 : 0) + (array4[num12] ? 1 : 0) + (array4[num13] ? 1 : 0);
						if (num14 == 3 || (num14 == 2 && MaxEdge(vertexData, num11, num12, num13) < 0.03f))
						{
							list5.AddRange(new int[3] { num11, num12, num13 });
						}
					}
					if (flag2)
					{
						num += list5.Count / 3;
						num2 += array3.Length / 3;
					}
					list4.Add((drawableGeometry, list5.ToArray()));
				}
				foreach (var (drawableGeometry2, array5) in list4)
				{
					drawableGeometry2.IndexBuffer.Indices = ((array5.Length != 0) ? array5.Select((int num15) => (ushort)num15).ToArray() : new ushort[3]);
				}
				Inflate(item2, 0.002f, onlyUsed: true);
			}
			ClothingRebind.Finish(drawable);
		}
		return new Result(yddFile2.Save(), $"от торса остались только перчатки{(flag ? " - кисти, перчатка текстурой" : "")} ({num} из {num2} треугольников)");
	}

	public static byte[] LiftGloves(byte[] glovesYdd)
	{
		YddFile yddFile = new YddFile();
		yddFile.Load(glovesYdd);
		Drawable[] array = yddFile.Drawables ?? Array.Empty<Drawable>();
		foreach (Drawable d in array)
		{
			foreach (DrawableModel item in ClothingRebind.Lods(d))
			{
				Inflate(item, 0.004f, onlyUsed: true);
			}
			ClothingRebind.Finish(d);
		}
		return yddFile.Save();
	}

	public static Result CoverTorso(byte[] topYdd, byte[] torsoYdd)
	{
		YddFile yddFile = new YddFile();
		yddFile.Load(torsoYdd);
		Drawable td = yddFile.Drawables?.FirstOrDefault();
		Dictionary<DrawableModel[], (List<(Vector3 P, Vector3 N, float E)> Skin, SkinWeights Weights)> levels = new Dictionary<DrawableModel[], (List<(Vector3, Vector3, float)>, SkinWeights)>();
		if (Level(0).Skin.Count == 0)
		{
			return null;
		}
		YddFile yddFile2 = new YddFile();
		yddFile2.Load(topYdd);
		Dictionary<DrawableModel, DrawableModel> dictionary = LowFromMed(yddFile2, topYdd);
		float num = 0f;
		int num2 = 0;
		int num3 = 0;
		Drawable[] array = yddFile2.Drawables ?? Array.Empty<Drawable>();
		foreach (Drawable drawable in array)
		{
			DrawableModel[][] source = new DrawableModel[4][]
			{
				drawable.DrawableModels?.High,
				drawable.DrawableModels?.Med,
				drawable.DrawableModels?.Low,
				drawable.DrawableModels?.VLow
			};
			HashSet<DrawableModel> hashSet = new HashSet<DrawableModel>();
			FollowState followState = new FollowState();
			TriGrid triGrid = null;
			foreach (var (drawableModel, num4) in source.SelectMany((DrawableModel[] ms, int lod) => (ms ?? Array.Empty<DrawableModel>()).Select((DrawableModel m) => (m: m, lod: lod))))
			{
				if (!hashSet.Add(drawableModel))
				{
					continue;
				}
				bool flag = dictionary.TryGetValue(drawableModel, out var value);
				if (flag)
				{
					for (int num5 = 0; num5 < Math.Min(drawableModel.Geometries?.Length ?? 0, value.Geometries?.Length ?? 0); num5++)
					{
						VertexData vertexData = drawableModel.Geometries[num5].VertexData;
						if (vertexData != null)
						{
							VertexData vertexData2 = value.Geometries[num5].VertexData;
							if (vertexData2 != null && vertexData.VertexBytes?.Length == vertexData2.VertexBytes?.Length)
							{
								vertexData.VertexBytes = (byte[])vertexData2.VertexBytes.Clone();
							}
						}
					}
				}
				var (list, skinWeights) = Level(num4);
				if (list.Count == 0)
				{
					continue;
				}
				float num6 = LodScale(num4);
				float r = 0.025f * num6;
				float num7 = 0.012f * num6;
				float num8 = 0.03f * num6;
				float val = (flag ? 0.04f : (0.04f * (1f + (num6 - 1f) / 2f)));
				if (num4 > 0 && triGrid == null)
				{
					triGrid = TriGrid.Of(drawable.DrawableModels?.High);
				}
				Dictionary<(VertexData, int), float> dictionary2 = ((num4 > 0 && triGrid != null) ? new Dictionary<(VertexData, int), float>() : null);
				for (int num9 = 0; num9 < 2; num9++)
				{
					Surface surface = new Surface(drawableModel);
					if (surface.Count == 0)
					{
						break;
					}
					PointGrid pointGrid = new PointGrid(surface.Pos, 0.02f);
					float[] array2 = new float[surface.Count];
					foreach (var item14 in list)
					{
						Vector3 item = item14.Item1;
						Vector3 item2 = item14.Item2;
						float item3 = item14.Item3;
						int num10 = -1;
						float num11 = float.MaxValue;
						foreach (int item15 in pointGrid.Within(item, r))
						{
							if (!(Vector3.Dot(surface.Nrm[item15], item2) < 0.5f))
							{
								float num12 = (surface.Pos[item15] - item).LengthSquared();
								if (num12 < num11)
								{
									num11 = num12;
									num10 = item15;
								}
							}
						}
						if (num10 < 0)
						{
							continue;
						}
						Vector3 vector = item - surface.Pos[num10];
						float num13 = Vector3.Dot(vector, surface.Nrm[num10]);
						float num14 = 0.005f + 0.5f * Math.Max(0f, item3 - 0.02f);
						if (num13 <= 0f - num14 || (vector - num13 * surface.Nrm[num10]).Length() > num7)
						{
							continue;
						}
						float num15 = Math.Min(num13 + num14, val);
						float num16 = vector.Length();
						foreach (int item16 in pointGrid.Within(item, num16 + num8))
						{
							if (!(Vector3.Dot(surface.Nrm[item16], surface.Nrm[num10]) < 0.3f))
							{
								float num17 = Math.Clamp(((item - surface.Pos[item16]).Length() - num16) / num8, 0f, 1f);
								float num18 = (1f - num17 * num17) * (1f - num17 * num17);
								array2[item16] = Math.Max(array2[item16], num15 * num18);
							}
						}
					}
					if (dictionary2 != null)
					{
						if (num9 == 0)
						{
							float[] array3 = new float[surface.Count];
							for (int num19 = 0; num19 < surface.Count; num19++)
							{
								array3[num19] = ShapeRoom(surface, num19, triGrid, num4, skinWeights);
							}
							foreach (var (item4, item5, num20) in surface.Refs)
							{
								dictionary2[(item4, item5)] = array3[num20];
							}
						}
						float[] array4 = Enumerable.Repeat(float.MaxValue, surface.Count).ToArray();
						foreach (var (item6, item7, num21) in surface.Refs)
						{
							array4[num21] = Math.Min(array4[num21], dictionary2.TryGetValue((item6, item7), out var value2) ? value2 : 0f);
						}
						for (int num22 = 0; num22 < surface.Count; num22++)
						{
							array2[num22] = Math.Clamp(array2[num22], 0f, array4[num22]);
						}
					}
					int num23 = 0;
					for (int num24 = 0; num24 < surface.Count; num24++)
					{
						if (array2[num24] > 0.0005f)
						{
							num23++;
							num = Math.Max(num, array2[num24]);
						}
					}
					if (num23 == 0)
					{
						break;
					}
					if (num9 == 0 && drawableModel == drawable.DrawableModels?.High?.FirstOrDefault())
					{
						num2 += num23;
					}
					surface.Move(array2);
					if (dictionary2 == null)
					{
						continue;
					}
					foreach (var (item8, item9, num25) in surface.Refs)
					{
						if (dictionary2.ContainsKey((item8, item9)))
						{
							dictionary2[(item8, item9)] -= array2[num25];
						}
					}
				}
				if (skinWeights != null && !flag)
				{
					FollowSkin(drawableModel, skinWeights, num4 == 0, followState);
				}
			}
			num3 += followState.Places.Count;
			ClothingRebind.Finish(drawable);
		}
		if (num2 == 0 && num3 == 0)
		{
			return null;
		}
		List<string> list2 = new List<string>();
		if (num2 > 0)
		{
			list2.Add($"рукава и края раздвинуты над руками торса (мест {num2}, до {num * 1000f:0} мм)");
		}
		if (num3 > 0)
		{
			list2.Add($"рукав на весах кожи рук (мест {num3})");
		}
		return new Result(yddFile2.Save(), string.Join(", ", list2));
		(List<(Vector3 P, Vector3 N, float E)> Skin, SkinWeights Weights) Level(int lod)
		{
			DrawableModel[] array5 = TorsoLod(td?.DrawableModels, lod) ?? Array.Empty<DrawableModel>();
			if (levels.TryGetValue(array5, out (List<(Vector3, Vector3, float)>, SkinWeights) value3))
			{
				return value3;
			}
			List<(Vector3, Vector3, float)> list3 = new List<(Vector3, Vector3, float)>();
			float num26 = 0.01f * LodScale(lod);
			DrawableModel[] array6 = array5;
			foreach (DrawableModel drawableModel2 in array6)
			{
				Surface surface2 = new Surface(drawableModel2);
				bool[] array7 = new bool[surface2.Count];
				bool[] body = new bool[surface2.Count];
				float[] array8 = new float[surface2.Count];
				Dictionary<(VertexData, int), int> dictionary3 = new Dictionary<(VertexData, int), int>();
				foreach (var @ref in surface2.Refs)
				{
					var (vd, num27, num28) = @ref;
					dictionary3[(vd, num27)] = num28;
					DrawableGeometry g = drawableModel2.Geometries.First((DrawableGeometry x) => x.VertexData == vd);
					if (HandShare(g, num27) < 0.5f)
					{
						array7[num28] = true;
					}
					if ((from x in Weights(g, num27)
						where IsArmBone(x.B)
						select x).Sum(((int B, float W) x) => x.W) < 0.5f)
					{
						body[num28] = true;
					}
				}
				List<(int, int, int, float)> list4 = new List<(int, int, int, float)>();
				DrawableGeometry[] array9 = drawableModel2.Geometries ?? Array.Empty<DrawableGeometry>();
				foreach (DrawableGeometry drawableGeometry in array9)
				{
					ushort[] array10 = drawableGeometry.IndexBuffer?.Indices;
					if (array10 != null && drawableGeometry.VertexData != null)
					{
						for (int num30 = 0; num30 + 2 < array10.Length; num30 += 3)
						{
							if (dictionary3.TryGetValue((drawableGeometry.VertexData, array10[num30]), out var value4) && dictionary3.TryGetValue((drawableGeometry.VertexData, array10[num30 + 1]), out var value5) && dictionary3.TryGetValue((drawableGeometry.VertexData, array10[num30 + 2]), out var value6))
							{
								float num31 = Math.Max((surface2.Pos[value4] - surface2.Pos[value5]).Length(), Math.Max((surface2.Pos[value5] - surface2.Pos[value6]).Length(), (surface2.Pos[value6] - surface2.Pos[value4]).Length()));
								array8[value4] = Math.Max(array8[value4], num31);
								array8[value5] = Math.Max(array8[value5], num31);
								array8[value6] = Math.Max(array8[value6], num31);
								if (array7[value4] && array7[value5] && array7[value6])
								{
									list4.Add((value4, value5, value6, num31));
								}
							}
						}
					}
				}
				for (int num32 = 0; num32 < surface2.Count; num32++)
				{
					if (array7[num32] && surface2.Nrm[num32] != Vector3.Zero)
					{
						list3.Add((surface2.Pos[num32], surface2.Nrm[num32], bodyFlat(num32) ? 0f : array8[num32]));
					}
				}
				foreach (var item17 in list4)
				{
					int item10 = item17.Item1;
					int item11 = item17.Item2;
					int item12 = item17.Item3;
					float item13 = item17.Item4;
					bool flag2 = bodyFlat(item10) && bodyFlat(item11) && bodyFlat(item12);
					if (lod != 0 || flag2)
					{
						int num33 = (int)MathF.Ceiling(item13 / num26);
						for (int num34 = 0; num34 <= num33; num34++)
						{
							for (int num35 = 0; num34 + num35 <= num33; num35++)
							{
								if (num34 != num33 && num35 != num33 && num34 + num35 != 0)
								{
									float num36 = (float)num34 / (float)num33;
									float num37 = (float)num35 / (float)num33;
									float num38 = 1f - num36 - num37;
									Vector3 value7 = surface2.Nrm[item10] * num38 + surface2.Nrm[item11] * num36 + surface2.Nrm[item12] * num37;
									if (value7.LengthSquared() > 0f)
									{
										list3.Add((surface2.Pos[item10] * num38 + surface2.Pos[item11] * num36 + surface2.Pos[item12] * num37, Vector3.Normalize(value7), flag2 ? 0f : item13));
									}
								}
							}
						}
					}
				}
				bool bodyFlat(int num39)
				{
					if (lod == 0)
					{
						return body[num39];
					}
					return false;
				}
			}
			return levels[array5] = (list3, SkinWeights.Of(array5));
		}
	}

	private static Dictionary<DrawableModel, DrawableModel> LowFromMed(YddFile ydd, byte[] topYdd)
	{
		Dictionary<DrawableModel, DrawableModel> medOf = new Dictionary<DrawableModel, DrawableModel>();
		Drawable[] array = ydd.Drawables ?? Array.Empty<Drawable>();
		int i;
		for (i = 0; i < array.Length; i++)
		{
			DrawableModelsBlock drawableModels = array[i].DrawableModels;
			DrawableModel[] med = drawableModels?.Med;
			if (med != null && med.Length > 0)
			{
				DrawableModel[] low = drawableModels.Low;
				if (low != null && low.Length > 0)
				{
					drawableModels.Low = Copy();
				}
				low = drawableModels.VLow;
				if (low != null && low.Length > 0)
				{
					drawableModels.VLow = Copy();
				}
			}
			DrawableModel[] Copy()
			{
				YddFile yddFile = new YddFile();
				yddFile.Load(topYdd);
				DrawableModel[] med2 = yddFile.Drawables[i].DrawableModels.Med;
				for (int j = 0; j < med2.Length && j < med.Length; j++)
				{
					medOf[med2[j]] = med[j];
				}
				return med2;
			}
		}
		return medOf;
	}

	private static DrawableModel[] TorsoLod(DrawableModelsBlock b, int lod)
	{
		return new DrawableModel[4][]
		{
			b?.High,
			b?.Med,
			b?.Low,
			b?.VLow
		}.Take(lod + 1).Reverse().FirstOrDefault((DrawableModel[] x) => x != null && x.Length > 0);
	}

	private static bool IsHandBone(int b)
	{
		switch (b)
		{
		case 42:
		case 43:
		case 44:
		case 45:
		case 46:
		case 47:
		case 48:
		case 49:
		case 50:
		case 51:
		case 52:
		case 53:
		case 54:
		case 55:
		case 56:
		case 57:
		case 58:
		case 59:
		case 60:
		case 61:
		case 62:
		case 63:
		case 64:
		case 71:
		case 72:
		case 73:
		case 74:
		case 75:
		case 76:
		case 77:
		case 78:
		case 79:
		case 80:
		case 81:
		case 82:
		case 83:
		case 84:
		case 85:
		case 86:
		case 87:
		case 88:
		case 89:
		case 90:
		case 91:
		case 92:
		case 93:
			return true;
		default:
			return false;
		}
	}

	private static float HandShare(DrawableGeometry g, int v)
	{
		VertexData vertexData = g.VertexData;
		if (((vertexData.Info.Flags >> 1) & 1) == 0 || ((vertexData.Info.Flags >> 2) & 1) == 0)
		{
			return 0f;
		}
		Color colour = vertexData.GetColour(v, 1);
		Color colour2 = vertexData.GetColour(v, 2);
		float num = 0f;
		float num2 = 0f;
		(byte, byte)[] array = new (byte, byte)[4]
		{
			(colour.R, colour2.R),
			(colour.G, colour2.G),
			(colour.B, colour2.B),
			(colour.A, colour2.A)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (b, b2) = array[i];
			if (b != 0)
			{
				ushort b3 = ((g.BoneIds != null && b2 < g.BoneIds.Length) ? g.BoneIds[b2] : b2);
				num2 += (float)(int)b;
				if (IsHandBone(b3))
				{
					num += (float)(int)b;
				}
			}
		}
		if (!(num2 > 0f))
		{
			return 0f;
		}
		return num / num2;
	}

	private static float MaxEdge(VertexData vd, int a, int b, int c)
	{
		Vector3 vector = vd.GetVector3(a, 0);
		Vector3 vector2 = vd.GetVector3(b, 0);
		Vector3 vector3 = vd.GetVector3(c, 0);
		return Math.Max((vector - vector2).Length(), Math.Max((vector2 - vector3).Length(), (vector3 - vector).Length()));
	}

	private static IEnumerable<Vector3> Positions(VertexData vd)
	{
		if (vd != null)
		{
			for (int v = 0; v < vd.VertexCount; v++)
			{
				yield return vd.GetVector3(v, 0);
			}
		}
	}

	private static void Inflate(DrawableModel m, float by, bool onlyUsed)
	{
		Surface surface = new Surface(m, onlyUsed);
		surface.Move(Enumerable.Repeat(by, surface.Count).ToArray());
	}

	private static bool IsArmBone(int b)
	{
		switch (b)
		{
		case 40:
		case 41:
		case 65:
		case 66:
		case 67:
		case 69:
		case 70:
		case 94:
		case 95:
		case 96:
			return true;
		default:
			return false;
		}
	}

	private static bool Skinned(VertexData vd)
	{
		if (vd != null && ((vd.Info.Flags >> 1) & 1) != 0)
		{
			return ((vd.Info.Flags >> 2) & 1) != 0;
		}
		return false;
	}

	private static (int B, float W)[] Weights(DrawableGeometry g, int v)
	{
		VertexData vertexData = g.VertexData;
		Color colour = vertexData.GetColour(v, 1);
		Color colour2 = vertexData.GetColour(v, 2);
		List<(int, float)> list = new List<(int, float)>(4);
		float all = 0f;
		(byte, byte)[] array = new (byte, byte)[4]
		{
			(colour.R, colour2.R),
			(colour.G, colour2.G),
			(colour.B, colour2.B),
			(colour.A, colour2.A)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (b, b2) = array[i];
			if (b != 0)
			{
				list.Add(((g.BoneIds != null && b2 < g.BoneIds.Length) ? g.BoneIds[b2] : b2, (int)b));
				all += (int)b;
			}
		}
		if (!(all > 0f))
		{
			return Array.Empty<(int, float)>();
		}
		return list.Select(((int, float) x) => (x.Item1, x.Item2 / all)).ToArray();
	}

	private static bool SetWeights(DrawableGeometry g, int v, Dictionary<int, float> acc)
	{
		ushort[] ids = g.BoneIds;
		(int Ix, float W)[] top = (from kv in acc
			where kv.Value > 0f
			select (Ix: Palette(kv.Key), W: kv.Value) into x
			where x.Ix >= 0
			orderby x.W descending
			select x).Take(4).ToArray();
		float sum = top.Sum(((int Ix, float W) x) => x.W);
		if (top.Length == 0 || sum <= 0f)
		{
			return false;
		}
		float[] raw = top.Select(((int Ix, float W) x) => x.W / sum * 255f).ToArray();
		int[] q = raw.Select((float x) => (int)MathF.Floor(x)).ToArray();
		int[] array = (from k in Enumerable.Range(0, top.Length)
			orderby raw[k] - (float)q[k] descending
			select k).ToArray();
		int num = 0;
		for (int num2 = 255 - q.Sum(); num < num2; num++)
		{
			q[array[num % array.Length]]++;
		}
		VertexData vertexData = g.VertexData;
		vertexData.SetColour(v, 1, new Color(Wb(0), Wb(1), Wb(2), Wb(3)));
		vertexData.SetColour(v, 2, new Color(Ib(0), Ib(1), Ib(2), Ib(3)));
		return true;
		byte Ib(int k)
		{
			if (k >= top.Length || q[k] <= 0)
			{
				return 0;
			}
			return (byte)top[k].Ix;
		}
		int Palette(int b)
		{
			if (ids == null || ids.Length == 0)
			{
				if (b > 255)
				{
					return -1;
				}
				return b;
			}
			if (b < ids.Length && ids[b] == b)
			{
				return b;
			}
			int num3 = Array.IndexOf(ids, (ushort)b);
			if (num3 > 255)
			{
				return -1;
			}
			return num3;
		}
		byte Wb(int k)
		{
			if (k >= top.Length)
			{
				return 0;
			}
			return (byte)q[k];
		}
	}

	private static void FollowSkin(DrawableModel m, SkinWeights skin, bool high, FollowState state)
	{
		Dictionary<int, float> dictionary = new Dictionary<int, float>();
		DrawableGeometry[] array = m.Geometries ?? Array.Empty<DrawableGeometry>();
		foreach (DrawableGeometry drawableGeometry in array)
		{
			VertexData vertexData = drawableGeometry.VertexData;
			if (!Skinned(vertexData) || !state.Done.Add(vertexData))
			{
				continue;
			}
			for (int j = 0; j < vertexData.VertexCount; j++)
			{
				(int, float)[] array2 = Weights(drawableGeometry, j);
				float num = array2.Where(((int B, float W) x) => IsArmBone(x.B) || IsHandBone(x.B)).Sum(((int B, float W) x) => x.W);
				if (num <= 0f)
				{
					continue;
				}
				Vector3 vector = vertexData.GetVector3(j, 0);
				if (!skin.Nearest(vector, 0.08f, out float dist, out (int, float)[] w, out float armShare))
				{
					continue;
				}
				float num2 = Math.Clamp((dist - 0.04f) / 0.04f, 0f, 1f);
				float num3 = (1f - num2 * num2) * (1f - num2 * num2) * armShare * num;
				if (!(num3 < 0.01f))
				{
					dictionary.Clear();
					(int, float)[] array3 = array2;
					for (int num4 = 0; num4 < array3.Length; num4++)
					{
						(int, float) tuple = array3[num4];
						int item = tuple.Item1;
						float item2 = tuple.Item2;
						dictionary[item] = dictionary.GetValueOrDefault(item) + item2 * (1f - num3);
					}
					array3 = w;
					for (int num4 = 0; num4 < array3.Length; num4++)
					{
						(int, float) tuple2 = array3[num4];
						int item3 = tuple2.Item1;
						float item4 = tuple2.Item2;
						dictionary[item3] = dictionary.GetValueOrDefault(item3) + item4 * num3;
					}
					if (SetWeights(drawableGeometry, j, dictionary) & high)
					{
						state.Places.Add(((int)MathF.Round(vector.X * 10000f), (int)MathF.Round(vector.Y * 10000f), (int)MathF.Round(vector.Z * 10000f)));
					}
				}
			}
		}
	}
}
