using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public static class PedMeshParts
{
	public const float DefaultWeld = 0.0001f;

	public const float UvIslands = 0f;

	public static IReadOnlyList<MeshPart> Components(DrawableGeometry g, int geometryIndex, float weld = 0.0001f)
	{
		VertexData vertexData = g.VertexData ?? throw new InvalidDataException("У геометрии нет вершин.");
		ushort[] array = PedVertexData.Indices(g);
		int vertexCount = vertexData.VertexCount;
		if (vertexCount == 0 || array.Length < 3)
		{
			return Array.Empty<MeshPart>();
		}
		Vector3[] array2 = new Vector3[vertexCount];
		for (int i = 0; i < vertexCount; i++)
		{
			array2[i] = PedVertexData.Position(vertexData, i);
		}
		int[] array3 = ((weld > 0f) ? Weld(array2, weld) : Enumerable.Range(0, vertexCount).ToArray());
		int[] parent = Enumerable.Range(0, array3.Max() + 1).ToArray();
		for (int j = 0; j + 2 < array.Length; j += 3)
		{
			Union(array3[array[j]], array3[array[j + 1]]);
			Union(array3[array[j]], array3[array[j + 2]]);
		}
		Dictionary<int, List<int>> dictionary = new Dictionary<int, List<int>>();
		for (int k = 0; k + 2 < array.Length; k += 3)
		{
			int key = Find(array3[array[k]]);
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = (dictionary[key] = new List<int>());
			}
			value.Add(k / 3);
		}
		List<MeshPart> list2 = new List<MeshPart>(dictionary.Count);
		foreach (List<int> item in from l in dictionary.Values
			orderby l.Count descending, l[0]
			select l)
		{
			Vector3 vector = new Vector3(float.MaxValue);
			Vector3 vector2 = new Vector3(float.MinValue);
			HashSet<int> hashSet = new HashSet<int>();
			foreach (int item2 in item)
			{
				for (int num = 0; num < 3; num++)
				{
					int num2 = array[item2 * 3 + num];
					hashSet.Add(num2);
					vector = Vector3.Min(vector, array2[num2]);
					vector2 = Vector3.Max(vector2, array2[num2]);
				}
			}
			list2.Add(new MeshPart(geometryIndex, list2.Count, item.ToArray(), vector, vector2, hashSet.Count));
		}
		return list2;
		int Find(int num3)
		{
			while (parent[num3] != num3)
			{
				parent[num3] = parent[parent[num3]];
				num3 = parent[num3];
			}
			return num3;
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

	internal static int[] Weld(IReadOnlyList<Vector3> pos, float weld)
	{
		if (weld <= 0f)
		{
			throw new ArgumentOutOfRangeException("weld");
		}
		Dictionary<(long, long, long), int> dictionary = new Dictionary<(long, long, long), int>();
		int[] array = new int[pos.Count];
		for (int i = 0; i < pos.Count; i++)
		{
			Vector3 vector = pos[i];
			(long, long, long) key = ((long)Math.Round(vector.X / weld), (long)Math.Round(vector.Y / weld), (long)Math.Round(vector.Z / weld));
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = (dictionary[key] = dictionary.Count);
			}
			array[i] = value;
		}
		return array;
	}
}
