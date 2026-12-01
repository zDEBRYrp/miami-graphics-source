using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Arena;
using SharpDX;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingStudioModels
{
	public sealed class Prop
	{
		public string Arch { get; init; } = "";

		public global::System.Numerics.Vector3 Position { get; init; }

		public global::System.Numerics.Quaternion Orientation { get; init; } = global::System.Numerics.Quaternion.Identity;

		public global::System.Numerics.Vector3 Scale { get; init; } = global::System.Numerics.Vector3.One;

		public global::System.Numerics.Vector3 Min { get; init; }

		public global::System.Numerics.Vector3 Max { get; init; }
	}

	public const float RowGap = 2.5f;

	public const float MaxHostGap = 1.5f;

	public static bool IsRow(string locId)
	{
		switch (locId)
		{
		case "stops":
		case "booths":
		case "atms":
			return true;
		default:
			return false;
		}
	}

	public static List<Prop> Layout(ArenaBase b, bool row, float gap = 2.5f)
	{
		Dictionary<string, List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3)>> dictionary = new Dictionary<string, List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3)>>(StringComparer.OrdinalIgnoreCase);
		List<(ArenaEntity, global::System.Numerics.Vector3, global::System.Numerics.Quaternion, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> list = new List<(ArenaEntity, global::System.Numerics.Vector3, global::System.Numerics.Quaternion, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
		foreach (ArenaEntity item3 in b.Outside.Where((ArenaEntity e) => (e.Flags & 0x2A800000) == 0))
		{
			if (!dictionary.TryGetValue(item3.Archetype, out var value))
			{
				value = (dictionary[item3.Archetype] = MeshBoxes(b.LoadDrawable(item3.Archetype)));
			}
			if (value == null || value.Count == 0)
			{
				continue;
			}
			global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(R(item3.Position.X), R(item3.Position.Y), R(item3.Position.Z));
			global::System.Numerics.Quaternion quaternion = new global::System.Numerics.Quaternion(R6(item3.Orientation.X), R6(item3.Orientation.Y), R6(item3.Orientation.Z), R6(item3.Orientation.W));
			global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3((item3.Scale.X == 0f) ? 1f : R(item3.Scale.X), (item3.Scale.X == 0f) ? 1f : R(item3.Scale.X), (item3.Scale.Z == 0f) ? 1f : R(item3.Scale.Z));
			Matrix4x4 matrix = Matrix4x4.CreateScale(vector2) * Matrix4x4.CreateFromQuaternion(quaternion) * Matrix4x4.CreateTranslation(vector);
			global::System.Numerics.Vector3 vector3 = new global::System.Numerics.Vector3(float.MaxValue);
			global::System.Numerics.Vector3 vector4 = new global::System.Numerics.Vector3(float.MinValue);
			foreach (var item4 in value)
			{
				global::System.Numerics.Vector3 item = item4.Item1;
				global::System.Numerics.Vector3 item2 = item4.Item2;
				for (int num = 0; num < 8; num++)
				{
					global::System.Numerics.Vector3 value2 = global::System.Numerics.Vector3.Transform(new global::System.Numerics.Vector3(((num & 1) != 0) ? item2.X : item.X, ((num & 2) != 0) ? item2.Y : item.Y, ((num & 4) != 0) ? item2.Z : item.Z), matrix);
					vector3 = global::System.Numerics.Vector3.Min(vector3, value2);
					vector4 = global::System.Numerics.Vector3.Max(vector4, value2);
				}
			}
			global::System.Numerics.Vector3 vector5 = new global::System.Numerics.Vector3(0f, 0f, 0f - vector3.Z);
			list.Add((item3, vector + vector5, quaternion, vector2, vector3 + vector5, vector4 + vector5));
		}
		if (row && list.Count > 0)
		{
			list = list.OrderBy(((ArenaEntity e, global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q, global::System.Numerics.Vector3 s, global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi) it) => (it.lo.X + it.hi.X) / 2f).ToList();
			float num2 = (0f - (list.Sum(((ArenaEntity e, global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q, global::System.Numerics.Vector3 s, global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi) it) => it.hi.X - it.lo.X) + gap * (float)(list.Count - 1))) / 2f;
			for (int num3 = 0; num3 < list.Count; num3++)
			{
				(ArenaEntity, global::System.Numerics.Vector3, global::System.Numerics.Quaternion, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3) tuple = list[num3];
				global::System.Numerics.Vector3 vector6 = new global::System.Numerics.Vector3(num2 - tuple.Item5.X, (0f - (tuple.Item5.Y + tuple.Item6.Y)) / 2f, 0f);
				num2 += tuple.Item6.X - tuple.Item5.X + gap;
				list[num3] = (tuple.Item1, tuple.Item2 + vector6, tuple.Item3, tuple.Item4, tuple.Item5 + vector6, tuple.Item6 + vector6);
			}
		}
		return list.Select(((ArenaEntity e, global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q, global::System.Numerics.Vector3 s, global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi) it) => new Prop
		{
			Arch = it.e.Archetype,
			Position = it.p,
			Orientation = it.q,
			Scale = it.s,
			Min = it.lo,
			Max = it.hi
		}).ToList();
		static float R(float x)
		{
			return MathF.Round(x, 4);
		}
		static float R6(float x)
		{
			return MathF.Round(x, 6);
		}
	}

	private static List<(global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi)>? MeshBoxes(DrawableBase? dr)
	{
		if (dr == null)
		{
			return null;
		}
		List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3)> list = new List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
		Bone[] array = dr.Skeleton?.Bones?.Items;
		DrawableModel[] array2 = ArenaSceneExporter.HighestModels(dr);
		foreach (DrawableModel drawableModel in array2)
		{
			Matrix4x4? matrix4x = null;
			if (drawableModel.HasSkin == 0 && array != null && drawableModel.BoneIndex > 0 && drawableModel.BoneIndex < array.Length)
			{
				Matrix absTransform = array[drawableModel.BoneIndex].AbsTransform;
				Matrix4x4 value = new Matrix4x4(absTransform.M11, absTransform.M12, absTransform.M13, 0f, absTransform.M21, absTransform.M22, absTransform.M23, 0f, absTransform.M31, absTransform.M32, absTransform.M33, 0f, absTransform.M41, absTransform.M42, absTransform.M43, 1f);
				if (!value.IsIdentity)
				{
					matrix4x = value;
				}
			}
			DrawableGeometry[] array3 = drawableModel.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry obj in array3)
			{
				VertexData vertexData = obj?.VertexData;
				VertexDeclaration vertexDeclaration = vertexData?.Info;
				ushort[] array4 = obj?.IndexBuffer?.Indices;
				if (vertexData?.VertexBytes == null || vertexDeclaration == null || array4 == null)
				{
					continue;
				}
				int vertexStride = vertexData.VertexStride;
				int vertexCount = vertexData.VertexCount;
				if (vertexStride <= 0 || (long)vertexCount * (long)vertexStride > vertexData.VertexBytes.Length || (vertexDeclaration.Flags & 1) == 0)
				{
					continue;
				}
				int componentOffset = vertexDeclaration.GetComponentOffset(0);
				VertexComponentType componentType = vertexDeclaration.GetComponentType(0);
				int sizeInBytes = VertexComponentTypes.GetSizeInBytes(componentType);
				if (componentOffset < 0 || sizeInBytes <= 0 || componentOffset + sizeInBytes > vertexStride)
				{
					continue;
				}
				global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(float.MaxValue);
				global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(float.MinValue);
				bool flag = false;
				bool[] array5 = new bool[vertexCount];
				for (int k = 0; k + 2 < array4.Length; k += 3)
				{
					int num = array4[k];
					int num2 = array4[k + 1];
					int num3 = array4[k + 2];
					if (num < vertexCount && num2 < vertexCount && num3 < vertexCount && num != num2 && num2 != num3 && num != num3)
					{
						bool flag2;
						array5[num2] = (flag2 = (array5[num3] = true));
						array5[num] = flag2;
					}
				}
				for (int l = 0; l < vertexCount; l++)
				{
					if (array5[l])
					{
						global::System.Numerics.Vector3 vector3 = ArenaSceneExporter.Read3(vertexData.VertexBytes, l * vertexStride + componentOffset, componentType);
						if (matrix4x.HasValue)
						{
							Matrix4x4 valueOrDefault = matrix4x.GetValueOrDefault();
							vector3 = global::System.Numerics.Vector3.Transform(vector3, valueOrDefault);
						}
						vector = global::System.Numerics.Vector3.Min(vector, vector3);
						vector2 = global::System.Numerics.Vector3.Max(vector2, vector3);
						flag = true;
					}
				}
				if (flag)
				{
					list.Add((vector, vector2));
				}
			}
		}
		return list;
	}

	public static int Graft(MappingLocation loc, ArenaBase b, string coreDir, IEnumerable<ArenaAdd>? adds, Func<string, byte[]?> image, string outDir, List<string> files, List<string> warnings)
	{
		List<ArenaAdd> list = (adds ?? Enumerable.Empty<ArenaAdd>()).Take(40).ToList();
		if (list.Count == 0)
		{
			return 0;
		}
		List<Prop> props = Layout(b, IsRow(loc.Id));
		Dictionary<string, List<(ArenaBuilder.ModelMesh, IReadOnlyList<byte[]>, string)>> dictionary = new Dictionary<string, List<(ArenaBuilder.ModelMesh, IReadOnlyList<byte[]>, string)>>(StringComparer.OrdinalIgnoreCase);
		foreach (ArenaAdd item9 in list)
		{
			string text = (string.IsNullOrWhiteSpace(item9.Label) ? item9.Name : item9.Label);
			try
			{
				if (string.IsNullOrWhiteSpace(item9.Name) || item9.Name.Any((char ch) => !char.IsAsciiLetterOrDigit(ch) && ch != '_'))
				{
					continue;
				}
				double[] at = item9.At;
				if (at == null || at.Length != 3)
				{
					continue;
				}
				byte[] array = image(item9.Mesh);
				if (array == null)
				{
					warnings.Add(text + ": нет сетки своей модели");
					continue;
				}
				ArenaBuilder.ModelMesh modelMesh = ArenaBuilder.ReadModelMesh(array);
				(global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion q, global::System.Numerics.Vector3 s) tuple = ArenaBuilder.ReadOffset(item9.Offset);
				global::System.Numerics.Vector3 item = tuple.p;
				global::System.Numerics.Quaternion item2 = tuple.q;
				global::System.Numerics.Vector3 item3 = tuple.s;
				global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3((float)item9.At[0], (float)item9.At[1], (float)item9.At[2]) + item;
				ArenaBuilder.ModelMesh modelMesh2 = new ArenaBuilder.ModelMesh();
				global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(float.MaxValue);
				global::System.Numerics.Vector3 vector3 = new global::System.Numerics.Vector3(float.MinValue);
				bool flag = item3.X * item3.Y * item3.Z < 0f;
				foreach (var group in modelMesh.Groups)
				{
					float[] item4 = group.Verts;
					uint[] item5 = group.Idx;
					float[] array2 = new float[item4.Length];
					for (int num = 0; num + 7 < item4.Length; num += 8)
					{
						global::System.Numerics.Vector3 value = vector + global::System.Numerics.Vector3.Transform(new global::System.Numerics.Vector3(item4[num], item4[num + 1], item4[num + 2]) * item3, item2);
						global::System.Numerics.Vector3 value2 = global::System.Numerics.Vector3.Transform(new global::System.Numerics.Vector3(item4[num + 3] / item3.X, item4[num + 4] / item3.Y, item4[num + 5] / item3.Z), item2);
						value2 = ((value2.LengthSquared() > 1E-12f) ? global::System.Numerics.Vector3.Normalize(value2) : global::System.Numerics.Vector3.UnitZ);
						array2[num] = value.X;
						array2[num + 1] = value.Y;
						array2[num + 2] = value.Z;
						array2[num + 3] = value2.X;
						array2[num + 4] = value2.Y;
						array2[num + 5] = value2.Z;
						array2[num + 6] = item4[num + 6];
						array2[num + 7] = item4[num + 7];
						vector2 = global::System.Numerics.Vector3.Min(vector2, value);
						vector3 = global::System.Numerics.Vector3.Max(vector3, value);
					}
					uint[] array3 = (uint[])item5.Clone();
					if (flag)
					{
						for (int num2 = 0; num2 + 2 < array3.Length; num2 += 3)
						{
							ref uint reference = ref array3[num2 + 1];
							ref uint reference2 = ref array3[num2 + 2];
							uint num3 = array3[num2 + 2];
							uint num4 = array3[num2 + 1];
							reference = num3;
							reference2 = num4;
						}
					}
					modelMesh2.Groups.Add((array2, array3));
				}
				Prop prop = HostOf(props, vector2, vector3, out var gap);
				if (prop == null || gap > 1.5f)
				{
					warnings.Add(text + ": своя модель не стоит ни на одной модели " + loc.Id + " - в игре её ставить не на что");
					continue;
				}
				Matrix4x4 matrix = Matrix4x4.CreateTranslation(-prop.Position) * Matrix4x4.CreateFromQuaternion(global::System.Numerics.Quaternion.Conjugate(prop.Orientation)) * Matrix4x4.CreateScale(new global::System.Numerics.Vector3(1f / prop.Scale.X, 1f / prop.Scale.Y, 1f / prop.Scale.Z));
				ArenaBuilder.ModelMesh modelMesh3 = new ArenaBuilder.ModelMesh();
				foreach (var group2 in modelMesh2.Groups)
				{
					float[] item6 = group2.Verts;
					uint[] item7 = group2.Idx;
					float[] array4 = (float[])item6.Clone();
					for (int num5 = 0; num5 + 7 < array4.Length; num5 += 8)
					{
						global::System.Numerics.Vector3 vector4 = global::System.Numerics.Vector3.Transform(new global::System.Numerics.Vector3(array4[num5], array4[num5 + 1], array4[num5 + 2]), matrix);
						global::System.Numerics.Vector3 value3 = global::System.Numerics.Vector3.Transform(new global::System.Numerics.Vector3(array4[num5 + 3], array4[num5 + 4], array4[num5 + 5]), global::System.Numerics.Quaternion.Conjugate(prop.Orientation)) * prop.Scale;
						value3 = ((value3.LengthSquared() > 1E-12f) ? global::System.Numerics.Vector3.Normalize(value3) : global::System.Numerics.Vector3.UnitZ);
						array4[num5] = vector4.X;
						array4[num5 + 1] = vector4.Y;
						array4[num5 + 2] = vector4.Z;
						array4[num5 + 3] = value3.X;
						array4[num5 + 4] = value3.Y;
						array4[num5 + 5] = value3.Z;
					}
					modelMesh3.Groups.Add((array4, item7));
				}
				List<byte[]> item8 = item9.Textures.Select((string t) => (!string.IsNullOrEmpty(t)) ? image(t) : null).ToList();
				if (!dictionary.TryGetValue(prop.Arch, out var value4))
				{
					value4 = (dictionary[prop.Arch] = new List<(ArenaBuilder.ModelMesh, IReadOnlyList<byte[]>, string)>());
				}
				value4.Add((modelMesh3, item8, item9.Name));
			}
			catch (Exception ex)
			{
				warnings.Add(text + ": своя модель - " + ex.Message);
			}
		}
		int num6 = 0;
		foreach (var (text3, list4) in dictionary)
		{
			if (text3.Any((char ch) => !char.IsAsciiLetterOrDigit(ch) && ch != '_'))
			{
				warnings.Add("свои модели: кривое имя модели " + text3);
				continue;
			}
			string text4 = null;
			string[] array5 = new string[4]
			{
				Path.Combine(outDir, text3 + ".ydr"),
				Path.Combine(outDir, text3 + ".yft"),
				Path.Combine(coreDir, text3 + ".yft"),
				Path.Combine(coreDir, text3 + ".ydr")
			};
			foreach (string text5 in array5)
			{
				if (File.Exists(text5))
				{
					text4 = text5;
					break;
				}
			}
			if (text4 == null)
			{
				warnings.Add("свои модели: нет модели " + text3);
				continue;
			}
			try
			{
				bool flag2 = text4.EndsWith(".yft", StringComparison.OrdinalIgnoreCase);
				byte[] bytes = ArenaBuilder.GraftModels(File.ReadAllBytes(text4), flag2, list4);
				string text6 = text3 + (flag2 ? ".yft" : ".ydr");
				File.WriteAllBytes(Path.Combine(outDir, text6), bytes);
				if (!files.Contains(text6, StringComparer.OrdinalIgnoreCase))
				{
					files.Add(text6);
				}
				num6 += list4.Count;
			}
			catch (Exception ex2)
			{
				warnings.Add("свои модели на " + text3 + ": " + ex2.Message);
			}
		}
		return num6;
	}

	public static Prop? HostOf(IReadOnlyList<Prop> props, global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi, out float gap)
	{
		Prop result = null;
		gap = float.MaxValue;
		float num = -1f;
		foreach (Prop prop in props)
		{
			float num2 = global::System.Numerics.Vector3.Max(global::System.Numerics.Vector3.Zero, global::System.Numerics.Vector3.Max(prop.Min - hi, lo - prop.Max)).Length();
			global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Max(global::System.Numerics.Vector3.Zero, global::System.Numerics.Vector3.Min(hi, prop.Max) - global::System.Numerics.Vector3.Max(lo, prop.Min));
			float num3 = ((num2 > 0f) ? 0f : (vector.X * vector.Y * vector.Z));
			if (num2 < gap - 1E-06f || (Math.Abs(num2 - gap) <= 1E-06f && num3 > num))
			{
				result = prop;
				gap = num2;
				num = num3;
			}
		}
		return result;
	}
}
