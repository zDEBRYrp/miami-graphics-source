using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.CoreRedux;
using SharpDX;

namespace MiamiGraphics.Core.Gunsmith;

public static class WeaponModelScaler
{
	public sealed record Outcome(byte[] Bytes, bool Changed, int Vertices, int Bones, string? Note);

	public const float Standard = 1f;

	public static Outcome ScaleYdr(string fileName, byte[] bytes, float scale)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		Outcome outcome = ScaleYdrInner(fileName, bytes, scale);
		ModelCoreShadow.Scale(fileName, bytes, scale, outcome, null, stopwatch.ElapsedMilliseconds);
		return outcome;
	}

	private static Outcome ScaleYdrInner(string fileName, byte[] bytes, float scale)
	{
		if (bytes == null || bytes.Length == 0)
		{
			return new Outcome(bytes ?? Array.Empty<byte>(), Changed: false, 0, 0, "пусто");
		}
		if (!fileName.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
		{
			return new Outcome(bytes, Changed: false, 0, 0, "не ydr");
		}
		if (!IsMeaningful(scale))
		{
			return new Outcome(bytes, Changed: false, 0, 0, null);
		}
		try
		{
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(bytes);
			Drawable drawable = ydrFile.Drawable;
			if (drawable == null)
			{
				return new Outcome(bytes, Changed: false, 0, 0, "нет drawable");
			}
			int num = ScaleDrawable(drawable, scale, out var bones);
			if (num == 0)
			{
				return new Outcome(bytes, Changed: false, 0, 0, "нет геометрии");
			}
			return new Outcome(ydrFile.Save(), Changed: true, num, bones, null);
		}
		catch (Exception ex)
		{
			return new Outcome(bytes, Changed: false, 0, 0, ex.Message);
		}
	}

	public static bool IsMeaningful(float scale)
	{
		if (scale > 0.05f && scale < 4f)
		{
			return Math.Abs(scale - 1f) > 0.001f;
		}
		return false;
	}

	public static int ScaleDrawable(DrawableBase d, float s, out int bones)
	{
		bones = 0;
		int num = 0;
		HashSet<byte[]> hashSet = new HashSet<byte[]>(ReferenceEqualityComparer.Instance);
		HashSet<DrawableModel> seenModels = new HashSet<DrawableModel>(ReferenceEqualityComparer.Instance);
		List<DrawableModel> models = new List<DrawableModel>();
		AddModels(d.DrawableModels?.High);
		AddModels(d.DrawableModels?.Med);
		AddModels(d.DrawableModels?.Low);
		AddModels(d.DrawableModels?.VLow);
		AddModels(d.AllModels);
		foreach (DrawableModel item in models)
		{
			DrawableGeometry[] array = item.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array)
			{
				VertexData vertexData = drawableGeometry?.VertexData;
				if (vertexData?.VertexBytes == null || vertexData.Info == null || vertexData.VertexCount <= 0)
				{
					continue;
				}
				if (hashSet.Add(vertexData.VertexBytes))
				{
					num += ScalePositions(vertexData, s);
				}
				VertexData[] array2 = new VertexData[2]
				{
					drawableGeometry.VertexBuffer?.Data1,
					drawableGeometry.VertexBuffer?.Data2
				};
				foreach (VertexData vertexData2 in array2)
				{
					if (vertexData2?.VertexBytes != null && vertexData2.Info != null && hashSet.Add(vertexData2.VertexBytes))
					{
						ScalePositions(vertexData2, s);
					}
				}
				drawableGeometry.AABB = Scale(drawableGeometry.AABB, s);
			}
			if (item.BoundsData != null)
			{
				for (int k = 0; k < item.BoundsData.Length; k++)
				{
					item.BoundsData[k] = Scale(item.BoundsData[k], s);
				}
			}
		}
		d.BoundingCenter *= s;
		d.BoundingSphereRadius *= s;
		d.BoundingBoxMin *= s;
		d.BoundingBoxMax *= s;
		Skeleton skeleton = d.Skeleton;
		if (skeleton?.Bones?.Items != null)
		{
			Bone[] items = skeleton.Bones.Items;
			foreach (Bone bone in items)
			{
				if (bone != null)
				{
					bone.Translation *= s;
					bones++;
				}
			}
			ScaleTranslations(skeleton.Transformations, s);
			ScaleTranslations(skeleton.TransformationsInverted, s);
		}
		if (d is Drawable drawable)
		{
			if (drawable.Bound != null)
			{
				ScaleBounds(drawable.Bound, s);
			}
			LightAttributes[] array3 = drawable.LightAttributes?.data_items;
			if (array3 != null)
			{
				LightAttributes[] array4 = array3;
				foreach (LightAttributes lightAttributes in array4)
				{
					if (lightAttributes != null)
					{
						lightAttributes.Position *= s;
					}
				}
			}
		}
		return num;
		void AddModels(DrawableModel[]? arr)
		{
			if (arr != null)
			{
				foreach (DrawableModel drawableModel in arr)
				{
					if (drawableModel != null && seenModels.Add(drawableModel))
					{
						models.Add(drawableModel);
					}
				}
			}
		}
	}

	private static int ScalePositions(VertexData vd, float s)
	{
		VertexDeclaration info = vd.Info;
		int componentOffset = info.GetComponentOffset(0);
		if (componentOffset < 0)
		{
			return 0;
		}
		VertexComponentType componentType = info.GetComponentType(0);
		int vertexStride = vd.VertexStride;
		int vertexCount = vd.VertexCount;
		byte[] vertexBytes = vd.VertexBytes;
		int num;
		bool flag;
		switch (componentType)
		{
		case VertexComponentType.Float3:
		case VertexComponentType.Float4:
			num = 3;
			flag = false;
			break;
		case VertexComponentType.Half4:
			num = 3;
			flag = true;
			break;
		case VertexComponentType.Half2:
			num = 2;
			flag = true;
			break;
		default:
			return 0;
		}
		int num2 = (flag ? 2 : 4);
		for (int i = 0; i < vertexCount; i++)
		{
			int num3 = i * vertexStride + componentOffset;
			if (num3 + num * num2 > vertexBytes.Length)
			{
				break;
			}
			for (int j = 0; j < num; j++)
			{
				int num4 = num3 + j * num2;
				if (flag)
				{
					global::System.Half value = (global::System.Half)((float)BitConverter.ToHalf(vertexBytes, num4) * s);
					BitConverter.TryWriteBytes(vertexBytes.AsSpan(num4, 2), value);
				}
				else
				{
					BitConverter.TryWriteBytes(vertexBytes.AsSpan(num4, 4), BitConverter.ToSingle(vertexBytes, num4) * s);
				}
			}
		}
		return vertexCount;
	}

	private static void ScaleTranslations(Matrix[]? arr, float s)
	{
		if (arr != null)
		{
			for (int i = 0; i < arr.Length; i++)
			{
				Matrix matrix = arr[i];
				matrix.M41 *= s;
				matrix.M42 *= s;
				matrix.M43 *= s;
				arr[i] = matrix;
			}
		}
	}

	private static AABB_s Scale(AABB_s a, float s)
	{
		return new AABB_s
		{
			Min = new Vector4(a.Min.X * s, a.Min.Y * s, a.Min.Z * s, a.Min.W),
			Max = new Vector4(a.Max.X * s, a.Max.Y * s, a.Max.Z * s, a.Max.W)
		};
	}

	public static void ScaleBounds(Bounds b, float s)
	{
		b.BoxMin *= s;
		b.BoxMax *= s;
		b.BoxCenter *= s;
		b.SphereCenter *= s;
		b.SphereRadius *= s;
		b.Unknown_60h *= s;
		b.Volume *= s * s * s;
		if (!(b is BoundComposite { Children: var children } boundComposite))
		{
			if (!(b is BoundGeometry boundGeometry))
			{
				return;
			}
			boundGeometry.CenterGeom *= s;
			boundGeometry.Quantum *= s;
			if (boundGeometry.Vertices != null)
			{
				for (int i = 0; i < boundGeometry.Vertices.Length; i++)
				{
					boundGeometry.Vertices[i] *= s;
				}
			}
			if (boundGeometry.VerticesShrunk != null)
			{
				for (int j = 0; j < boundGeometry.VerticesShrunk.Length; j++)
				{
					boundGeometry.VerticesShrunk[j] *= s;
				}
			}
			if (boundGeometry.Polygons == null)
			{
				return;
			}
			BoundPolygon[] polygons = boundGeometry.Polygons;
			foreach (BoundPolygon boundPolygon in polygons)
			{
				if (!(boundPolygon is BoundPolygonSphere boundPolygonSphere))
				{
					if (!(boundPolygon is BoundPolygonCapsule boundPolygonCapsule))
					{
						if (boundPolygon is BoundPolygonCylinder boundPolygonCylinder)
						{
							boundPolygonCylinder.cylinderRadius *= s;
						}
					}
					else
					{
						boundPolygonCapsule.capsuleRadius *= s;
					}
				}
				else
				{
					boundPolygonSphere.sphereRadius *= s;
				}
			}
			return;
		}
		Bounds[] array = children?.data_items;
		if (array != null)
		{
			Bounds[] array2 = array;
			foreach (Bounds bounds in array2)
			{
				if (bounds != null)
				{
					ScaleBounds(bounds, s);
				}
			}
		}
		ScaleTransforms(boundComposite.ChildrenTransformation1, s);
		if (boundComposite.ChildrenTransformation2 != boundComposite.ChildrenTransformation1)
		{
			ScaleTransforms(boundComposite.ChildrenTransformation2, s);
		}
		if (boundComposite.ChildrenBoundingBoxes != null)
		{
			for (int l = 0; l < boundComposite.ChildrenBoundingBoxes.Length; l++)
			{
				boundComposite.ChildrenBoundingBoxes[l] = Scale(boundComposite.ChildrenBoundingBoxes[l], s);
			}
		}
	}

	private static void ScaleTransforms(Matrix4F_s[]? arr, float s)
	{
		if (arr != null)
		{
			for (int i = 0; i < arr.Length; i++)
			{
				Matrix4F_s matrix4F_s = arr[i];
				matrix4F_s.Column4 *= s;
				arr[i] = matrix4F_s;
			}
		}
	}

	public static float ScaleFor(string fileName, float packScale, IReadOnlyDictionary<string, float>? perGun)
	{
		if (perGun != null && perGun.Count > 0)
		{
			string text = Path.GetFileNameWithoutExtension(fileName).ToLowerInvariant();
			if (text.EndsWith("+hi"))
			{
				string text2 = text;
				text = text2.Substring(0, text2.Length - 3);
			}
			string text3 = null;
			foreach (string key in perGun.Keys)
			{
				string text4 = key.ToLowerInvariant();
				if (text.StartsWith(text4, StringComparison.Ordinal) && (text.Length == text4.Length || text[text4.Length] == '_') && (text3 == null || text4.Length > text3.Length))
				{
					text3 = key;
				}
			}
			if (text3 != null)
			{
				return perGun[text3];
			}
		}
		return packScale;
	}
}
