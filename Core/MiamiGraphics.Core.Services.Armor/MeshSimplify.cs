using System;
using System.Collections.Generic;
using System.Linq;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public static class MeshSimplify
{
	private const double SliverHeight = 2E-05;

	private const int QS = 22;

	public static SimplifyResult Simplify(float[] verts, int stride, int[] tris, float maxError, float maxAngleDeg = 60f, bool[]? lockIn = null, float maxNormalDeg = 0f, bool hardBound = false)
	{
		Check(verts, stride, tris);
		long boundRejects = 0L;
		float[] verts2;
		int[] tris2;
		int[] source;
		if (maxError > 0f)
		{
			(verts2, tris2, source) = SimplifyCore(verts, stride, tris, maxError, maxAngleDeg, lockIn, maxNormalDeg, hardBound, ref boundRejects);
		}
		else
		{
			(verts2, tris2, source) = Compact(verts, stride, tris);
		}
		return new SimplifyResult(verts2, tris2, source);
	}

	public static SimplifyResult ToTriangleBudget(float[] verts, int stride, int[] tris, int targetTris, float maxAngleDeg = 60f, float maxNormalDeg = 0f)
	{
		Check(verts, stride, tris);
		if (targetTris < 1)
		{
			throw new ArgumentOutOfRangeException("targetTris");
		}
		SimplifyResult simplifyResult = Simplify(verts, stride, tris, 0f);
		if (simplifyResult.TriangleCount <= targetTris)
		{
			return simplifyResult;
		}
		double[] array = new double[3]
		{
			double.MaxValue,
			double.MaxValue,
			double.MaxValue
		};
		double[] array2 = new double[3]
		{
			double.MinValue,
			double.MinValue,
			double.MinValue
		};
		for (int i = 0; i < verts.Length / stride; i++)
		{
			for (int j = 0; j < 3; j++)
			{
				array[j] = Math.Min(array[j], verts[i * stride + j]);
				array2[j] = Math.Max(array2[j], verts[i * stride + j]);
			}
		}
		double num = Math.Sqrt((array2[0] - array[0]) * (array2[0] - array[0]) + (array2[1] - array[1]) * (array2[1] - array[1]) + (array2[2] - array[2]) * (array2[2] - array[2]));
		if (num <= 0.0)
		{
			return simplifyResult;
		}
		for (double num2 = num * 0.001; num2 <= num * 0.5; num2 *= 1.6)
		{
			SimplifyResult simplifyResult2 = Simplify(verts, stride, tris, (float)num2, maxAngleDeg, null, maxNormalDeg);
			if (simplifyResult2.TriangleCount < simplifyResult.TriangleCount)
			{
				simplifyResult = simplifyResult2;
			}
			if (simplifyResult2.TriangleCount <= targetTris)
			{
				return simplifyResult2;
			}
		}
		return simplifyResult;
	}

	public static RigidMesh SimplifyRigid(RigidMesh mesh, double keepFraction)
	{
		mesh.Validate();
		if (keepFraction <= 0.0 || keepFraction > 1.0)
		{
			throw new ArgumentOutOfRangeException("keepFraction", keepFraction, "доля 0..1");
		}
		float[] array = new float[mesh.VertexCount * 8];
		for (int i = 0; i < mesh.VertexCount; i++)
		{
			Vector3 vector = mesh.Positions[i];
			Vector3 vector2 = mesh.Normals[i];
			Vector2 vector3 = mesh.Uvs[i];
			array[i * 8] = vector.X;
			array[i * 8 + 1] = vector.Y;
			array[i * 8 + 2] = vector.Z;
			array[i * 8 + 3] = vector2.X;
			array[i * 8 + 4] = vector2.Y;
			array[i * 8 + 5] = vector2.Z;
			array[i * 8 + 6] = vector3.X;
			array[i * 8 + 7] = vector3.Y;
		}
		int targetTris = Math.Max(1, (int)Math.Round((double)mesh.TriangleCount * keepFraction));
		SimplifyResult simplifyResult = ToTriangleBudget(array, 8, mesh.Indices.ToArray(), targetTris);
		RigidMesh rigidMesh = new RigidMesh();
		for (int j = 0; j < simplifyResult.Verts.Length / 8; j++)
		{
			rigidMesh.Positions.Add(new Vector3(simplifyResult.Verts[j * 8], simplifyResult.Verts[j * 8 + 1], simplifyResult.Verts[j * 8 + 2]));
			rigidMesh.Normals.Add(new Vector3(simplifyResult.Verts[j * 8 + 3], simplifyResult.Verts[j * 8 + 4], simplifyResult.Verts[j * 8 + 5]));
			rigidMesh.Uvs.Add(new Vector2(simplifyResult.Verts[j * 8 + 6], simplifyResult.Verts[j * 8 + 7]));
		}
		rigidMesh.Indices.AddRange(simplifyResult.Tris);
		return rigidMesh;
	}

	internal static double PointTriDist2(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
	{
		return PointTriDist2((X: p.X, Y: p.Y, Z: p.Z), (X: a.X, Y: a.Y, Z: a.Z), (X: b.X, Y: b.Y, Z: b.Z), (X: c.X, Y: c.Y, Z: c.Z));
	}

	private static void Check(float[] verts, int stride, int[] tris)
	{
		if (stride < 3)
		{
			throw new ArgumentOutOfRangeException("stride", stride, "минимум позиция (3)");
		}
		if (verts.Length % stride != 0)
		{
			throw new ArgumentException($"Вершин не целое число: {verts.Length} float при stride {stride}.", "verts");
		}
		if (tris.Length % 3 != 0)
		{
			throw new ArgumentException("Индексов не кратно трём.", "tris");
		}
		int num = verts.Length / stride;
		foreach (int num2 in tris)
		{
			if ((uint)num2 >= (uint)num)
			{
				throw new ArgumentException($"Индекс {num2} вне сетки из {num} вершин.", "tris");
			}
		}
	}

	private static (float[], int[], int[]) Compact(float[] verts, int stride, int[] tris)
	{
		int[] array = new int[verts.Length / stride];
		Array.Fill(array, -1);
		List<float> list = new List<float>();
		List<int> list2 = new List<int>();
		int[] array2 = new int[tris.Length];
		int num = 0;
		for (int i = 0; i < tris.Length; i++)
		{
			int num2 = tris[i];
			if (array[num2] < 0)
			{
				array[num2] = num++;
				list2.Add(num2);
				for (int j = 0; j < stride; j++)
				{
					list.Add(verts[num2 * stride + j]);
				}
			}
			array2[i] = array[num2];
		}
		return (list.ToArray(), array2, list2.ToArray());
	}

	private static int[] DropSmall(float[] verts, int stride, int[] tris, float minSize, bool[]? lockIn)
	{
		int num = verts.Length / stride;
		Dictionary<(float, float, float), int> dictionary = new Dictionary<(float, float, float), int>();
		int[] array = new int[num];
		for (int i = 0; i < num; i++)
		{
			(float, float, float) key = (verts[i * stride], verts[i * stride + 1], verts[i * stride + 2]);
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = (dictionary[key] = dictionary.Count);
			}
			array[i] = value;
		}
		int[] parent = new int[dictionary.Count];
		for (int j = 0; j < parent.Length; j++)
		{
			parent[j] = j;
		}
		for (int k = 0; k + 2 < tris.Length; k += 3)
		{
			Union(array[tris[k]], array[tris[k + 1]]);
			Union(array[tris[k]], array[tris[k + 2]]);
		}
		Dictionary<int, (float, float, float)> dictionary2 = new Dictionary<int, (float, float, float)>();
		Dictionary<int, (float, float, float)> dictionary3 = new Dictionary<int, (float, float, float)>();
		HashSet<int> hashSet = new HashSet<int>();
		foreach (int num2 in tris)
		{
			int num3 = Find(array[num2]);
			float num4 = verts[num2 * stride];
			float num5 = verts[num2 * stride + 1];
			float num6 = verts[num2 * stride + 2];
			if (!dictionary2.TryGetValue(num3, out var value2))
			{
				dictionary2[num3] = (num4, num5, num6);
				dictionary3[num3] = (num4, num5, num6);
			}
			else
			{
				(float, float, float) tuple = dictionary3[num3];
				dictionary2[num3] = (Math.Min(value2.Item1, num4), Math.Min(value2.Item2, num5), Math.Min(value2.Item3, num6));
				dictionary3[num3] = (Math.Max(tuple.Item1, num4), Math.Max(tuple.Item2, num5), Math.Max(tuple.Item3, num6));
			}
			if (lockIn != null && lockIn[num2])
			{
				hashSet.Add(num3);
			}
		}
		List<int> list = new List<int>(tris.Length);
		for (int m = 0; m + 2 < tris.Length; m += 3)
		{
			int num7 = Find(array[tris[m]]);
			(float, float, float) tuple2 = dictionary2[num7];
			(float, float, float) tuple3 = dictionary3[num7];
			double num8 = tuple3.Item1 - tuple2.Item1;
			double num9 = tuple3.Item2 - tuple2.Item2;
			double num10 = tuple3.Item3 - tuple2.Item3;
			if (hashSet.Contains(num7) || !(Math.Sqrt(num8 * num8 + num9 * num9 + num10 * num10) < (double)minSize))
			{
				list.Add(tris[m]);
				list.Add(tris[m + 1]);
				list.Add(tris[m + 2]);
			}
		}
		return list.ToArray();
		int Find(int num11)
		{
			while (parent[num11] != num11)
			{
				parent[num11] = parent[parent[num11]];
				num11 = parent[num11];
			}
			return num11;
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

	private static (float[], int[], int[]) SimplifyCore(float[] verts, int stride, int[] tris, float maxErr, float maxAngleDeg, bool[]? lockIn = null, float maxNormalDeg = 0f)
	{
		long boundRejects = 0L;
		return SimplifyCore(verts, stride, tris, maxErr, maxAngleDeg, lockIn, maxNormalDeg, hardBound: false, ref boundRejects);
	}

	private static (float[], int[], int[]) SimplifyCore(float[] verts, int stride, int[] tris, float maxErr, float maxAngleDeg, bool[]? lockIn, float maxNormalDeg, bool hardBound, ref long boundRejects)
	{
		double num = ((maxNormalDeg > 0f && stride >= 6) ? Math.Cos((double)maxNormalDeg * Math.PI / 180.0) : (-2.0));
		int num2 = verts.Length / stride;
		int num3 = tris.Length / 3;
		int[] array = new int[num2];
		Dictionary<(float, float, float), int> dictionary = new Dictionary<(float, float, float), int>();
		List<(double, double, double)> list = new List<(double, double, double)>();
		List<List<int>> list2 = new List<List<int>>();
		int[] array2 = new int[num2];
		for (int i = 0; i < num2; i++)
		{
			(float, float, float) key = (verts[i * stride], verts[i * stride + 1], verts[i * stride + 2]);
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = (dictionary[key] = list.Count);
				list.Add((key.Item1, key.Item2, key.Item3));
				list2.Add(new List<int>(1));
			}
			array[i] = value;
			List<int> list3 = list2[value];
			int num4 = -1;
			foreach (int item5 in list3)
			{
				if (SameAttr(verts, stride, item5, i))
				{
					num4 = item5;
					break;
				}
			}
			if (num4 < 0)
			{
				list3.Add(i);
				num4 = i;
			}
			array2[i] = num4;
		}
		int count2 = list.Count;
		(double X, double Y, double Z)[] P = list.ToArray();
		int[] T = new int[num3 * 3];
		int[] W = new int[num3 * 3];
		bool[] array3 = new bool[num3];
		for (int j = 0; j < num3; j++)
		{
			for (int k = 0; k < 3; k++)
			{
				int num5 = tris[j * 3 + k];
				T[j * 3 + k] = array[num5];
				W[j * 3 + k] = array2[num5];
			}
			array3[j] = T[j * 3] != T[j * 3 + 1] && T[j * 3 + 1] != T[j * 3 + 2] && T[j * 3] != T[j * 3 + 2];
			if (array3[j] && IsSliver(P[T[j * 3]], P[T[j * 3 + 1]], P[T[j * 3 + 2]]))
			{
				array3[j] = false;
			}
		}
		bool[] locked = LockDuplicates(T, array3, num3, count2);
		if (lockIn != null)
		{
			for (int l = 0; l < num2; l++)
			{
				if (lockIn[l])
				{
					locked[array[l]] = true;
				}
			}
		}
		List<int>[] adj = new List<int>[count2];
		for (int m = 0; m < count2; m++)
		{
			adj[m] = new List<int>(6);
		}
		for (int n = 0; n < num3; n++)
		{
			if (array3[n])
			{
				adj[T[n * 3]].Add(n);
				adj[T[n * 3 + 1]].Add(n);
				adj[T[n * 3 + 2]].Add(n);
			}
		}
		double[] Q = new double[count2 * 22];
		(double, double, double)[] array4 = new (double, double, double)[num3];
		int key2;
		for (int num6 = 0; num6 < num3; num6++)
		{
			if (!array3[num6])
			{
				continue;
			}
			int num7 = T[num6 * 3];
			int num8 = T[num6 * 3 + 1];
			int num9 = T[num6 * 3 + 2];
			var (num10, num11, num12, num13) = FaceNormal(P[num7], P[num8], P[num9]);
			array4[num6] = (num10, num11, num12);
			if (!(num13 <= 1E-14))
			{
				double d = 0.0 - (num10 * P[num7].X + num11 * P[num7].Y + num12 * P[num7].Z);
				int[] array5 = new int[3] { num7, num8, num9 };
				for (key2 = 0; key2 < array5.Length; key2++)
				{
					int num14 = array5[key2];
					AddPlane(num14, num10, num11, num12, d, num13, 0);
					Q[num14 * 22 + 10] += num13;
				}
			}
		}
		Dictionary<long, (int, int, int)> dictionary2 = new Dictionary<long, (int, int, int)>();
		for (int num15 = 0; num15 < num3; num15++)
		{
			if (array3[num15])
			{
				for (int num16 = 0; num16 < 3; num16++)
				{
					long key3 = EdgeKey(T[num15 * 3 + num16], T[num15 * 3 + (num16 + 1) % 3]);
					dictionary2.TryGetValue(key3, out var value2);
					dictionary2[key3] = ((value2.Item1 == 0) ? (1, num15, -1) : (value2.Item1 + 1, value2.Item2, (value2.Item1 == 1) ? num15 : value2.Item3));
				}
			}
		}
		foreach (var (num18, tuple3) in dictionary2)
		{
			int num19 = (int)(num18 >> 32);
			int num20 = (int)(num18 & 0xFFFFFFFFu);
			if (tuple3.Item1 != 1 && (tuple3.Item1 != 2 || SameWedges(T, W, tuple3.Item2, tuple3.Item3, num19, num20)))
			{
				continue;
			}
			int[] array5 = ((tuple3.Item1 != 1) ? new int[2] { tuple3.Item2, tuple3.Item3 } : new int[1] { tuple3.Item2 });
			for (key2 = 0; key2 < array5.Length; key2++)
			{
				int num21 = array5[key2];
				(double, double, double) tuple4 = array4[num21];
				double num22 = P[num20].X - P[num19].X;
				double num23 = P[num20].Y - P[num19].Y;
				double num24 = P[num20].Z - P[num19].Z;
				double num25 = num23 * tuple4.Item3 - num24 * tuple4.Item2;
				double num26 = num24 * tuple4.Item1 - num22 * tuple4.Item3;
				double num27 = num22 * tuple4.Item2 - num23 * tuple4.Item1;
				double num28 = Math.Sqrt(num25 * num25 + num26 * num26 + num27 * num27);
				if (!(num28 < 1E-12))
				{
					num25 /= num28;
					num26 /= num28;
					num27 /= num28;
					double d2 = 0.0 - (num25 * P[num19].X + num26 * P[num19].Y + num27 * P[num19].Z);
					double num29 = num22 * num22 + num23 * num23 + num24 * num24;
					AddPlane(num19, num25, num26, num27, d2, num29, 11);
					AddPlane(num20, num25, num26, num27, d2, num29, 11);
					Q[num19 * 22 + 21] += num29;
					Q[num20 * 22 + 21] += num29;
				}
			}
		}
		dictionary2 = null;
		double num30 = Math.Cos((double)maxAngleDeg * Math.PI / 180.0);
		double maxErr2 = (double)maxErr * (double)maxErr;
		int[] version = new int[count2];
		PriorityQueue<(int u, int v, int ver), double> heap = new PriorityQueue<(int, int, int), double>();
		Dictionary<int, (int n, int t1, int t2)> nbT = new Dictionary<int, (int, int, int)>();
		for (int num31 = 0; num31 < count2; num31++)
		{
			Evaluate(num31);
		}
		bool[] array6 = new bool[count2];
		int[] array7 = new int[count2];
		int num32 = 0;
		int[] array8 = new int[count2];
		int num33 = 0;
		Dictionary<int, int> dictionary3 = new Dictionary<int, int>();
		List<int>[] array9 = (hardBound ? new List<int>[num3] : null);
		bool[] array10 = (hardBound ? adj.Select((List<int> list8) => list8.Count > 0).ToArray() : null);
		List<int> list4 = new List<int>();
		List<int> list5 = new List<int>();
		List<int> list6 = new List<int>();
		(int, int, int) element;
		double priority;
		while (heap.TryDequeue(out element, out priority))
		{
			var (num34, num35, num36) = element;
			if (num36 != version[num34] || array6[num34] || array6[num35])
			{
				continue;
			}
			double num37 = Cost(Q, num34, num35, P[num35]);
			if (num37 > maxErr2)
			{
				continue;
			}
			if (num37 > priority * 1.0001 + 1E-18)
			{
				heap.Enqueue((num34, num35, num36), num37);
			}
			else
			{
				if (!Targets(num34).Contains(num35))
				{
					continue;
				}
				int num38 = 0;
				dictionary3.Clear();
				bool flag = true;
				num32++;
				foreach (int item6 in adj[num34])
				{
					int num39 = -1;
					int num40 = -1;
					for (int num41 = 0; num41 < 3; num41++)
					{
						if (T[item6 * 3 + num41] == num34)
						{
							num39 = num41;
						}
						else if (T[item6 * 3 + num41] == num35)
						{
							num40 = num41;
						}
					}
					if (num40 < 0)
					{
						continue;
					}
					num38++;
					int key4 = W[item6 * 3 + num39];
					int num42 = W[item6 * 3 + num40];
					if (dictionary3.TryGetValue(key4, out var value3) && value3 != num42)
					{
						flag = false;
					}
					dictionary3[key4] = num42;
					for (int num43 = 0; num43 < 3; num43++)
					{
						int num44 = T[item6 * 3 + num43];
						if (num44 != num34 && num44 != num35)
						{
							array7[num44] = -num32;
						}
					}
				}
				if (!flag || num38 < 1 || num38 > 2)
				{
					continue;
				}
				if (lockIn != null)
				{
					foreach (int item7 in adj[num34])
					{
						int num45 = T[item7 * 3];
						int num46 = T[item7 * 3 + 1];
						int num47 = T[item7 * 3 + 2];
						if (num45 != num35 && num46 != num35 && num47 != num35)
						{
							continue;
						}
						int num48;
						if (num45 != num34 && num45 != num35)
						{
							num48 = num45;
						}
						else
						{
							num48 = ((num46 != num34 && num46 != num35) ? num46 : num47);
						}
						if (!locked[num48])
						{
							continue;
						}
						int num49 = 0;
						foreach (int item8 in adj[num48])
						{
							bool flag2 = false;
							bool flag3 = false;
							for (int num50 = 0; num50 < 3; num50++)
							{
								flag2 |= T[item8 * 3 + num50] == num34;
								flag3 |= T[item8 * 3 + num50] == num35;
							}
							if (flag2 & flag3)
							{
								num49++;
							}
						}
						if (num49 >= adj[num48].Count)
						{
							flag = false;
							break;
						}
					}
					if (!flag)
					{
						continue;
					}
				}
				foreach (int item9 in adj[num35])
				{
					for (int num51 = 0; num51 < 3; num51++)
					{
						int num52 = T[item9 * 3 + num51];
						if (num52 != num35 && array7[num52] != -num32)
						{
							array7[num52] = num32;
						}
					}
				}
				foreach (int item10 in adj[num34])
				{
					for (int num53 = 0; (num53 < 3) & flag; num53++)
					{
						int num54 = T[item10 * 3 + num53];
						if (num54 != num34 && num54 != num35 && array7[num54] == num32)
						{
							flag = false;
						}
					}
					if (!flag)
					{
						break;
					}
				}
				if (!flag)
				{
					continue;
				}
				foreach (int item11 in adj[num34])
				{
					int num55 = T[item11 * 3];
					int num56 = T[item11 * 3 + 1];
					int num57 = T[item11 * 3 + 2];
					if (num55 != num35 && num56 != num35 && num57 != num35)
					{
						int num58 = ((num55 != num34) ? ((num56 == num34) ? 1 : 2) : 0);
						if (!dictionary3.ContainsKey(W[item11 * 3 + num58]))
						{
							flag = false;
							break;
						}
						(double, double, double, double) tuple6 = FaceNormal(P[num55], P[num56], P[num57]);
						double item = tuple6.Item1;
						double item2 = tuple6.Item2;
						double item3 = tuple6.Item3;
						double item4 = tuple6.Item4;
						(double X, double Y, double Z) a = ((num55 == num34) ? P[num35] : P[num55]);
						(double, double, double) b = ((num56 == num34) ? P[num35] : P[num56]);
						(double, double, double) c = ((num57 == num34) ? P[num35] : P[num57]);
						var (num59, num60, num61, num62) = FaceNormal(a, b, c);
						if (num62 <= item4 * 0.001 || num62 <= 1E-14)
						{
							flag = false;
							break;
						}
						if (item * num59 + item2 * num60 + item3 * num61 < num30)
						{
							flag = false;
							break;
						}
					}
				}
				if (!flag)
				{
					continue;
				}
				int value4;
				if (num > -1.5)
				{
					foreach (KeyValuePair<int, int> item12 in dictionary3)
					{
						item12.Deconstruct(out key2, out value4);
						int num63 = key2;
						int num64 = value4;
						if ((double)(verts[num63 * stride + 3] * verts[num64 * stride + 3] + verts[num63 * stride + 4] * verts[num64 * stride + 4] + verts[num63 * stride + 5] * verts[num64 * stride + 5]) < num)
						{
							flag = false;
							break;
						}
					}
					if (!flag)
					{
						continue;
					}
				}
				if (array9 != null)
				{
					list4.Clear();
					list5.Clear();
					list6.Clear();
					foreach (int item13 in adj[num34])
					{
						if (T[item13 * 3] != num35 && T[item13 * 3 + 1] != num35 && T[item13 * 3 + 2] != num35)
						{
							list4.Add(item13);
						}
						if (array9[item13] != null)
						{
							list5.AddRange(array9[item13]);
						}
					}
					foreach (int item14 in adj[num35])
					{
						if (T[item14 * 3] != num34 && T[item14 * 3 + 1] != num34 && T[item14 * 3 + 2] != num34)
						{
							list4.Add(item14);
						}
					}
					list5.Add(num34);
					foreach (int item15 in adj[num34])
					{
						int num65 = T[item15 * 3];
						int num66 = T[item15 * 3 + 1];
						int num67 = T[item15 * 3 + 2];
						if (num65 != num35 && num66 != num35 && num67 != num35)
						{
							continue;
						}
						int num68;
						if (num65 != num34 && num65 != num35)
						{
							num68 = num65;
						}
						else
						{
							num68 = ((num66 != num34 && num66 != num35) ? num66 : num67);
						}
						int num69 = 0;
						foreach (int item16 in adj[num68])
						{
							bool flag4 = false;
							bool flag5 = false;
							for (int num70 = 0; num70 < 3; num70++)
							{
								flag4 |= T[item16 * 3 + num70] == num34;
								flag5 |= T[item16 * 3 + num70] == num35;
							}
							if (flag4 & flag5)
							{
								num69++;
							}
						}
						if (num69 >= adj[num68].Count && !list5.Contains(num68))
						{
							list5.Add(num68);
						}
					}
					foreach (int item17 in list5)
					{
						double num71 = double.MaxValue;
						int num72 = -1;
						foreach (int item18 in list4)
						{
							int num73 = T[item18 * 3];
							int num74 = T[item18 * 3 + 1];
							int num75 = T[item18 * 3 + 2];
							double num76 = PointTriDist2(P[item17], P[(num73 == num34) ? num35 : num73], P[(num74 == num34) ? num35 : num74], P[(num75 == num34) ? num35 : num75]);
							if (num76 < num71)
							{
								num71 = num76;
								num72 = item18;
							}
						}
						if (num72 < 0 || num71 > maxErr2)
						{
							flag = false;
							break;
						}
						list6.Add(num72);
					}
					if (!flag)
					{
						boundRejects++;
						continue;
					}
					foreach (int item19 in adj[num34])
					{
						array9[item19] = null;
					}
				}
				foreach (int item20 in adj[num34])
				{
					if (T[item20 * 3] == num35 || T[item20 * 3 + 1] == num35 || T[item20 * 3 + 2] == num35)
					{
						array3[item20] = false;
						for (int num77 = 0; num77 < 3; num77++)
						{
							int num78 = T[item20 * 3 + num77];
							if (num78 != num34)
							{
								adj[num78].Remove(item20);
							}
						}
						continue;
					}
					for (int num79 = 0; num79 < 3; num79++)
					{
						if (T[item20 * 3 + num79] == num34)
						{
							T[item20 * 3 + num79] = num35;
							W[item20 * 3 + num79] = dictionary3[W[item20 * 3 + num79]];
						}
					}
					adj[num35].Add(item20);
				}
				adj[num34].Clear();
				array6[num34] = true;
				if (array9 != null)
				{
					for (int num80 = 0; num80 < list5.Count; num80++)
					{
						List<int>[] array11 = array9;
						value4 = list6[num80];
						(array11[value4] ?? (array11[value4] = new List<int>())).Add(list5[num80]);
					}
				}
				for (int num81 = 0; num81 < 22; num81++)
				{
					Q[num35 * 22 + num81] += Q[num34 * 22 + num81];
				}
				Evaluate(num35);
				num33++;
				foreach (int item21 in adj[num35])
				{
					for (int num82 = 0; num82 < 3; num82++)
					{
						int num83 = T[item21 * 3 + num82];
						if (num83 != num35 && array8[num83] != num33)
						{
							array8[num83] = num33;
							Evaluate(num83);
						}
					}
				}
			}
		}
		if (array9 != null)
		{
			int[] array12 = new int[count2];
			for (int num84 = 0; num84 < num3; num84++)
			{
				if (array9[num84] == null)
				{
					continue;
				}
				if (!array3[num84])
				{
					throw new InvalidOperationException("meshsimplify: жёсткий предел - точки у мёртвого треугольника");
				}
				foreach (int item22 in array9[num84])
				{
					array12[item22]++;
					if (PointTriDist2(P[item22], P[T[num84 * 3]], P[T[num84 * 3 + 1]], P[T[num84 * 3 + 2]]) > maxErr2 * 1.000001)
					{
						throw new InvalidOperationException($"meshsimplify: жёсткий предел нарушен у позиции {item22}");
					}
				}
			}
			for (int num85 = 0; num85 < count2; num85++)
			{
				if (array12[num85] != ((array10[num85] && adj[num85].Count == 0) ? 1 : 0))
				{
					throw new InvalidOperationException($"meshsimplify: жёсткий предел - позиция {num85} без носителя или с двумя");
				}
			}
		}
		List<int> list7 = new List<int>();
		for (int num86 = 0; num86 < num3; num86++)
		{
			if (array3[num86])
			{
				list7.Add(W[num86 * 3]);
				list7.Add(W[num86 * 3 + 1]);
				list7.Add(W[num86 * 3 + 2]);
			}
		}
		return Compact(verts, stride, list7.ToArray());
		void AddPlane(int p, double nx, double ny, double nz, double num88, double w, int part)
		{
			int num87 = p * 22 + part;
			Q[num87] += nx * nx * w;
			Q[num87 + 1] += nx * ny * w;
			Q[num87 + 2] += nx * nz * w;
			Q[num87 + 3] += nx * num88 * w;
			Q[num87 + 4] += ny * ny * w;
			Q[num87 + 5] += ny * nz * w;
			Q[num87 + 6] += ny * num88 * w;
			Q[num87 + 7] += nz * nz * w;
			Q[num87 + 8] += nz * num88 * w;
			Q[num87 + 9] += num88 * num88 * w;
		}
		void Evaluate(int u)
		{
			version[u]++;
			if (adj[u].Count != 0 && !locked[u])
			{
				double num87 = double.MaxValue;
				int num88 = -1;
				foreach (int item23 in Targets(u))
				{
					double num89 = Cost(Q, u, item23, P[item23]);
					if (num89 < num87)
					{
						num87 = num89;
						num88 = item23;
					}
				}
				if (num88 >= 0 && num87 <= maxErr2)
				{
					heap.Enqueue((u, num88, version[u]), num87);
				}
			}
		}
		List<int> Targets(int u)
		{
			nbT.Clear();
			foreach (int item24 in adj[u])
			{
				for (int num87 = 0; num87 < 3; num87++)
				{
					int num88 = T[item24 * 3 + num87];
					if (num88 != u)
					{
						nbT.TryGetValue(num88, out (int, int, int) value5);
						nbT[num88] = ((value5.Item1 == 0) ? (1, item24, -1) : (value5.Item1 + 1, value5.Item2, (value5.Item1 == 1) ? item24 : value5.Item3));
					}
				}
			}
			List<int> list8 = new List<int>(2);
			List<int> list9 = new List<int>(nbT.Count);
			foreach (var (num90, tuple9) in nbT)
			{
				if (tuple9.Item1 > 2)
				{
					return new List<int>();
				}
				list9.Add(num90);
				if (tuple9.Item1 == 1 || !SameWedges(T, W, tuple9.Item2, tuple9.Item3, u, num90))
				{
					list8.Add(num90);
				}
			}
			if (list8.Count == 0)
			{
				return list9;
			}
			if (list8.Count == 2)
			{
				if (!(SegDist(P[u], P[list8[0]], P[list8[1]]) <= (double)maxErr))
				{
					return new List<int>();
				}
				return list8;
			}
			return new List<int>();
		}
	}

	private static bool SameWedges(int[] T, int[] W, int t1, int t2, int a, int b)
	{
		if (Wa(t1, a) == Wa(t2, a))
		{
			return Wa(t1, b) == Wa(t2, b);
		}
		return false;
		int Wa(int num, int p)
		{
			for (int i = 0; i < 3; i++)
			{
				if (T[num * 3 + i] == p)
				{
					return W[num * 3 + i];
				}
			}
			return -1;
		}
	}

	private static bool SameAttr(float[] verts, int stride, int a, int b)
	{
		if (stride <= 3)
		{
			return true;
		}
		if ((double)(verts[a * stride + 3] * verts[b * stride + 3] + verts[a * stride + 4] * verts[b * stride + 4] + verts[a * stride + 5] * verts[b * stride + 5]) < 0.9998)
		{
			return false;
		}
		if (stride >= 8 && ((double)Math.Abs(verts[a * stride + 6] - verts[b * stride + 6]) > 1E-05 || (double)Math.Abs(verts[a * stride + 7] - verts[b * stride + 7]) > 1E-05))
		{
			return false;
		}
		if (stride >= 12 && ((double)(verts[a * stride + 8] * verts[b * stride + 8] + verts[a * stride + 9] * verts[b * stride + 9] + verts[a * stride + 10] * verts[b * stride + 10]) < 0.996 || Math.Sign(verts[a * stride + 11]) != Math.Sign(verts[b * stride + 11])))
		{
			return false;
		}
		return true;
	}

	private static bool IsSliver((double X, double Y, double Z) a, (double X, double Y, double Z) b, (double X, double Y, double Z) c)
	{
		double item = FaceNormal(a, b, c).Item4;
		double num = Math.Max(Len(a, b), Math.Max(Len(b, c), Len(c, a)));
		if (!(num <= 0.0))
		{
			return 2.0 * item / num < 2E-05;
		}
		return true;
		static double Len((double X, double Y, double Z) p, (double X, double Y, double Z) q)
		{
			return Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y) + (p.Z - q.Z) * (p.Z - q.Z));
		}
	}

	private static bool[] LockDuplicates(int[] T, bool[] alive, int nt, int np)
	{
		bool[] array = new bool[np];
		HashSet<(int, int, int)> hashSet = new HashSet<(int, int, int)>();
		for (int i = 0; i < nt; i++)
		{
			if (alive[i])
			{
				int num = T[i * 3];
				int num2 = T[i * 3 + 1];
				int num3 = T[i * 3 + 2];
				if (num > num2)
				{
					int num4 = num2;
					num2 = num;
					num = num4;
				}
				if (num2 > num3)
				{
					int num5 = num3;
					num3 = num2;
					num2 = num5;
				}
				if (num > num2)
				{
					int num6 = num2;
					num2 = num;
					num = num6;
				}
				if (!hashSet.Add((num, num2, num3)))
				{
					int num7 = num;
					bool flag;
					array[num2] = (flag = (array[num3] = true));
					array[num7] = flag;
				}
			}
		}
		return array;
	}

	private static double SegDist((double X, double Y, double Z) p, (double X, double Y, double Z) a, (double X, double Y, double Z) b)
	{
		double num = b.X - a.X;
		double num2 = b.Y - a.Y;
		double num3 = b.Z - a.Z;
		double num4 = p.X - a.X;
		double num5 = p.Y - a.Y;
		double num6 = p.Z - a.Z;
		double num7 = num * num + num2 * num2 + num3 * num3;
		double num8 = ((num7 > 0.0) ? Math.Clamp((num4 * num + num5 * num2 + num6 * num3) / num7, 0.0, 1.0) : 0.0);
		double num9 = num4 - num * num8;
		double num10 = num5 - num2 * num8;
		double num11 = num6 - num3 * num8;
		return Math.Sqrt(num9 * num9 + num10 * num10 + num11 * num11);
	}

	internal static double PointTriDist2((double X, double Y, double Z) p, (double X, double Y, double Z) a, (double X, double Y, double Z) b, (double X, double Y, double Z) c)
	{
		double num = b.X - a.X;
		double num2 = b.Y - a.Y;
		double num3 = b.Z - a.Z;
		double num4 = c.X - a.X;
		double num5 = c.Y - a.Y;
		double num6 = c.Z - a.Z;
		double num7 = p.X - a.X;
		double num8 = p.Y - a.Y;
		double num9 = p.Z - a.Z;
		double num10 = num * num7 + num2 * num8 + num3 * num9;
		double num11 = num4 * num7 + num5 * num8 + num6 * num9;
		(double, double, double) tuple;
		if (num10 <= 0.0 && num11 <= 0.0)
		{
			tuple = a;
		}
		else
		{
			double num12 = p.X - b.X;
			double num13 = p.Y - b.Y;
			double num14 = p.Z - b.Z;
			double num15 = num * num12 + num2 * num13 + num3 * num14;
			double num16 = num4 * num12 + num5 * num13 + num6 * num14;
			double num17 = p.X - c.X;
			double num18 = p.Y - c.Y;
			double num19 = p.Z - c.Z;
			double num20 = num * num17 + num2 * num18 + num3 * num19;
			double num21 = num4 * num17 + num5 * num18 + num6 * num19;
			double num22 = num10 * num16 - num15 * num11;
			double num23 = num20 * num11 - num10 * num21;
			double num24 = num15 * num21 - num20 * num16;
			if (num15 >= 0.0 && num16 <= num15)
			{
				tuple = b;
			}
			else if (num22 <= 0.0 && num10 >= 0.0 && num15 <= 0.0)
			{
				double num25 = num10 / (num10 - num15);
				tuple = (a.X + num25 * num, a.Y + num25 * num2, a.Z + num25 * num3);
			}
			else if (num21 >= 0.0 && num20 <= num21)
			{
				tuple = c;
			}
			else if (num23 <= 0.0 && num11 >= 0.0 && num21 <= 0.0)
			{
				double num26 = num11 / (num11 - num21);
				tuple = (a.X + num26 * num4, a.Y + num26 * num5, a.Z + num26 * num6);
			}
			else if (num24 <= 0.0 && num16 - num15 >= 0.0 && num20 - num21 >= 0.0)
			{
				double num27 = (num16 - num15) / (num16 - num15 + (num20 - num21));
				tuple = (b.X + num27 * (c.X - b.X), b.Y + num27 * (c.Y - b.Y), b.Z + num27 * (c.Z - b.Z));
			}
			else
			{
				double num28 = num24 + num23 + num22;
				if (Math.Abs(num28) < 1E-300)
				{
					double num29 = Math.Min(SegDist(p, a, b), Math.Min(SegDist(p, b, c), SegDist(p, a, c)));
					return num29 * num29;
				}
				double num30 = num23 / num28;
				double num31 = num22 / num28;
				tuple = (a.X + num * num30 + num4 * num31, a.Y + num2 * num30 + num5 * num31, a.Z + num3 * num30 + num6 * num31);
			}
		}
		double num32 = p.X - tuple.Item1;
		double num33 = p.Y - tuple.Item2;
		double num34 = p.Z - tuple.Item3;
		return num32 * num32 + num33 * num33 + num34 * num34;
	}

	private static long EdgeKey(int a, int b)
	{
		if (a >= b)
		{
			return ((long)b << 32) | (uint)a;
		}
		return ((long)a << 32) | (uint)b;
	}

	private static (double, double, double, double) FaceNormal((double X, double Y, double Z) a, (double X, double Y, double Z) b, (double X, double Y, double Z) c)
	{
		double num = b.X - a.X;
		double num2 = b.Y - a.Y;
		double num3 = b.Z - a.Z;
		double num4 = c.X - a.X;
		double num5 = c.Y - a.Y;
		double num6 = c.Z - a.Z;
		double num7 = num2 * num6 - num3 * num5;
		double num8 = num3 * num4 - num * num6;
		double num9 = num * num5 - num2 * num4;
		double num10 = Math.Sqrt(num7 * num7 + num8 * num8 + num9 * num9);
		if (num10 < 1E-20)
		{
			return (0.0, 0.0, 0.0, 0.0);
		}
		return (num7 / num10, num8 / num10, num9 / num10, num10 * 0.5);
	}

	private static double Cost(double[] Q, int u, int v, (double X, double Y, double Z) p)
	{
		return Math.Max(Part(Q, u, v, p, 0, 10), Part(Q, u, v, p, 11, 21));
	}

	private static double Part(double[] Q, int u, int v, (double X, double Y, double Z) p, int o, int wi)
	{
		int num = u * 22 + o;
		int num2 = v * 22 + o;
		double item = p.X;
		double item2 = p.Y;
		double item3 = p.Z;
		double num3 = Q[num] + Q[num2];
		double num4 = Q[num + 1] + Q[num2 + 1];
		double num5 = Q[num + 2] + Q[num2 + 2];
		double num6 = Q[num + 3] + Q[num2 + 3];
		double num7 = Q[num + 4] + Q[num2 + 4];
		double num8 = Q[num + 5] + Q[num2 + 5];
		double num9 = Q[num + 6] + Q[num2 + 6];
		double num10 = Q[num + 7] + Q[num2 + 7];
		double num11 = Q[num + 8] + Q[num2 + 8];
		double num12 = Q[num + 9] + Q[num2 + 9];
		double num13 = Q[u * 22 + wi] + Q[v * 22 + wi];
		double val = num3 * item * item + 2.0 * num4 * item * item2 + 2.0 * num5 * item * item3 + 2.0 * num6 * item + num7 * item2 * item2 + 2.0 * num8 * item2 * item3 + 2.0 * num9 * item2 + num10 * item3 * item3 + 2.0 * num11 * item3 + num12;
		if (!(num13 > 0.0))
		{
			return 0.0;
		}
		return Math.Max(0.0, val) / num13;
	}
}
