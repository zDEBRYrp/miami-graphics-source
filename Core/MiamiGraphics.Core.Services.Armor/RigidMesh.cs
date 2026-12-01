using System;
using System.Collections.Generic;
using System.IO;
using MiamiGraphics.Core.Gunsmith;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class RigidMesh
{
	public List<Vector3> Positions { get; } = new List<Vector3>();

	public List<Vector3> Normals { get; } = new List<Vector3>();

	public List<Vector2> Uvs { get; } = new List<Vector2>();

	public List<int> Indices { get; } = new List<int>();

	public int VertexCount => Positions.Count;

	public int TriangleCount => Indices.Count / 3;

	public void Validate()
	{
		int count = Positions.Count;
		if (count == 0)
		{
			throw new InvalidDataException("Пустая сетка.");
		}
		if (Normals.Count != count || Uvs.Count != count)
		{
			throw new InvalidDataException($"Атрибутов не поровну: позиций {count}, нормалей {Normals.Count}, UV {Uvs.Count}.");
		}
		if (Indices.Count == 0 || Indices.Count % 3 != 0)
		{
			throw new InvalidDataException($"Индексов {Indices.Count}: нужно кратно трём и не ноль.");
		}
		foreach (int index in Indices)
		{
			if ((uint)index >= (uint)count)
			{
				throw new InvalidDataException($"Индекс {index} вне сетки из {count} вершин.");
			}
		}
		for (int i = 0; i < count; i++)
		{
			Vector3 vector = Positions[i];
			Vector3 vector2 = Normals[i];
			Vector2 vector3 = Uvs[i];
			if (!float.IsFinite(vector.X) || !float.IsFinite(vector.Y) || !float.IsFinite(vector.Z) || !float.IsFinite(vector2.X) || !float.IsFinite(vector2.Y) || !float.IsFinite(vector2.Z) || !float.IsFinite(vector3.X) || !float.IsFinite(vector3.Y))
			{
				throw new InvalidDataException($"Вершина {i}: не число в координатах.");
			}
		}
	}

	public (Vector3 Min, Vector3 Max) Bounds()
	{
		Vector3 vector = new Vector3(float.MaxValue);
		Vector3 vector2 = new Vector3(float.MinValue);
		foreach (Vector3 position in Positions)
		{
			vector = Vector3.Min(vector, position);
			vector2 = Vector3.Max(vector2, position);
		}
		return (Min: vector, Max: vector2);
	}

	public static RigidMesh FromArrays(float[] pos, float[] nrm, float[] uv, int[] idx)
	{
		if (pos.Length % 3 != 0)
		{
			throw new InvalidDataException("Позиции: длина не кратна трём.");
		}
		int num = pos.Length / 3;
		if (nrm.Length != num * 3 || uv.Length != num * 2)
		{
			throw new InvalidDataException($"Позиций {num}: нормалей {(double)nrm.Length / 3.0}, UV {(double)uv.Length / 2.0}.");
		}
		RigidMesh rigidMesh = new RigidMesh();
		for (int i = 0; i < num; i++)
		{
			rigidMesh.Positions.Add(new Vector3(pos[i * 3], pos[i * 3 + 1], pos[i * 3 + 2]));
			Vector3 value = new Vector3(nrm[i * 3], nrm[i * 3 + 1], nrm[i * 3 + 2]);
			rigidMesh.Normals.Add((value.LengthSquared() > 1E-12f) ? Vector3.Normalize(value) : Vector3.UnitZ);
			rigidMesh.Uvs.Add(new Vector2(uv[i * 2], uv[i * 2 + 1]));
		}
		rigidMesh.Indices.AddRange(idx);
		rigidMesh.Validate();
		return rigidMesh;
	}

	public static RigidMesh FromExtrude(ExtrudeService.Mesh src, Vector3 center, Vector3 forward, Vector3 up)
	{
		if (src == null || src.Positions.Count == 0)
		{
			throw new InvalidDataException("Пустая сетка экструзии.");
		}
		Vector3 vector = Vector3.Normalize(forward);
		Vector3 value = up - vector * Vector3.Dot(up, vector);
		if (value.LengthSquared() < 1E-08f)
		{
			throw new ArgumentException("Вверх и вперёд параллельны.", "up");
		}
		value = Vector3.Normalize(value);
		Vector3 vector2 = Vector3.Cross(value, vector);
		Vector3 vector3 = new Vector3(float.MaxValue);
		Vector3 vector4 = new Vector3(float.MinValue);
		foreach (Vector3 position in src.Positions)
		{
			vector3 = Vector3.Min(vector3, position);
			vector4 = Vector3.Max(vector4, position);
		}
		Vector3 vector5 = (vector3 + vector4) * 0.5f;
		RigidMesh rigidMesh = new RigidMesh();
		for (int i = 0; i < src.Positions.Count; i++)
		{
			Vector3 vector6 = src.Positions[i] - vector5;
			Vector3 vector7 = src.Normals[i];
			rigidMesh.Positions.Add(center + vector2 * vector6.X + value * vector6.Y + vector * vector6.Z);
			rigidMesh.Normals.Add(Vector3.Normalize(vector2 * vector7.X + value * vector7.Y + vector * vector7.Z));
			rigidMesh.Uvs.Add(src.UVs[i]);
		}
		foreach (ushort index in src.Indices)
		{
			rigidMesh.Indices.Add(index);
		}
		rigidMesh.Validate();
		return rigidMesh;
	}

	public RigidMesh WithUvRect(float u0, float v0, float u1, float v1)
	{
		RigidMesh rigidMesh = Clone();
		for (int i = 0; i < rigidMesh.Uvs.Count; i++)
		{
			Vector2 vector = rigidMesh.Uvs[i];
			rigidMesh.Uvs[i] = new Vector2(u0 + Math.Clamp(vector.X, 0f, 1f) * (u1 - u0), v0 + Math.Clamp(vector.Y, 0f, 1f) * (v1 - v0));
		}
		return rigidMesh;
	}

	public RigidMesh Clone()
	{
		RigidMesh rigidMesh = new RigidMesh();
		rigidMesh.Positions.AddRange(Positions);
		rigidMesh.Normals.AddRange(Normals);
		rigidMesh.Uvs.AddRange(Uvs);
		rigidMesh.Indices.AddRange(Indices);
		return rigidMesh;
	}
}
