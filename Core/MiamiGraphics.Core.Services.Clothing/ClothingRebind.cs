using System;
using System.Collections.Generic;
using System.Linq;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.Clothing;

public static class ClothingRebind
{
	private sealed record Anchor(int Index, Matrix Bind);

	public const double HeadShareMin = 0.85;

	private const int BoneCount = 128;

	private const int HeadIndex = 98;

	private const int HeadFirst = 98;

	private const int HeadLast = 123;

	private const int P = 0;

	private const int W = 1;

	private const int I = 2;

	private const int N = 3;

	private const int T = 14;

	private const int B = 15;

	private static readonly Anchor Head = new Anchor(98, M(-1.2530493E-06f, 0.008805871f, 0.9999611f, 2.6379108E-05f, -0.99996114f, 0.008805871f, (float)Math.PI * 113f / 355f, 2.6389118E-05f, 1.0207095E-06f, 4.4730655E-09f, 0.0029163826f, 0.64166975f));

	private static readonly Anchor LeftWrist = new Anchor(65, M(0.5434517f, -0.054957222f, -0.83763945f, -0.029910898f, -0.9984886f, 0.04610467f, -0.83890736f, -1.1627022E-06f, -0.5442742f, 0.4192168f, 0.04889536f, 0.120303854f));

	private static readonly Anchor RightWrist = new Anchor(94, M(-0.5434512f, -0.05495633f, -0.83763945f, 0.029911224f, -0.99848866f, 0.046103194f, -0.8389072f, 6.378002E-09f, 0.5442737f, -0.4192172f, 0.048896458f, 0.1203042f));

	private static readonly uint PedFur = JenkHash.GenHash("ped_fur");

	private static Matrix M(params float[] f)
	{
		return new Matrix(f[0], f[1], f[2], 0f, f[3], f[4], f[5], 0f, f[6], f[7], f[8], 0f, f[9], f[10], f[11], 1f);
	}

	private static Anchor AnchorOf(int propSlot)
	{
		switch (propSlot)
		{
		case 0:
		case 1:
		case 2:
			return Head;
		case 6:
			return LeftWrist;
		case 7:
			return RightWrist;
		default:
			throw new InvalidOperationException($"Неизвестное место пропа p{propSlot}.");
		}
	}

	public static bool IsHeadPropSlot(int propSlot)
	{
		if ((uint)propSlot <= 2u)
		{
			return true;
		}
		return false;
	}

	public static byte[] ForTarget(ClothingTarget source, ClothingTarget target, byte[] ydd)
	{
		if (source.Prop == target.Prop)
		{
			return ydd;
		}
		if (source.Prop != 0 && target.Prop == 0)
		{
			return PropToClothing(ydd, source.Slot);
		}
		if (!IsHeadPropSlot(target.Slot))
		{
			throw new InvalidOperationException("Часы и браслеты держатся за запястье - одежду на их место не поставить.");
		}
		double num = HeadShare(ydd);
		if (num < 0.85)
		{
			throw new InvalidOperationException($"«{source.Title}» висит на голове только на {num * 100.0:0}%: на месте шапки, очков или серёг " + "она будет ездить вместе с головой. Поставь её на любую одежду.");
		}
		return ClothingToHeadProp(ydd);
	}

	public static byte[] PropToClothing(byte[] propYdd, int propSlot)
	{
		Anchor anchor = AnchorOf(propSlot);
		YddFile yddFile = new YddFile();
		yddFile.Load(propYdd);
		ushort[] array = (from i in Enumerable.Range(0, 128)
			select (ushort)i).ToArray();
		Drawable[] array2 = yddFile.Drawables ?? Array.Empty<Drawable>();
		foreach (Drawable drawable in array2)
		{
			if ((drawable.Skeleton?.Bones?.Items?.Length).GetValueOrDefault() > 1)
			{
				throw new InvalidOperationException("У этой вещи свой скелет - перенести её на одежду нельзя.");
			}
			HashSet<VertexData> hashSet = new HashSet<VertexData>();
			foreach (DrawableModel item in Lods(drawable))
			{
				DrawableGeometry[] array3 = item.Geometries ?? Array.Empty<DrawableGeometry>();
				foreach (DrawableGeometry drawableGeometry in array3)
				{
					VertexData vertexData = drawableGeometry.VertexData;
					if (vertexData != null && hashSet.Add(vertexData))
					{
						if (!Has(vertexData, 1) || !Has(vertexData, 2))
						{
							AddComponents(drawableGeometry, 1, 2);
						}
						for (int num3 = 0; num3 < vertexData.VertexCount; num3++)
						{
							TransformVertex(vertexData, num3, anchor.Bind);
							vertexData.SetColour(num3, 1, new Color(byte.MaxValue, (byte)0, (byte)0, (byte)0));
							vertexData.SetColour(num3, 2, new Color((byte)anchor.Index, (byte)0, (byte)0, (byte)0));
						}
					}
				}
				array3 = item.Geometries ?? Array.Empty<DrawableGeometry>();
				foreach (DrawableGeometry obj in array3)
				{
					obj.BoneIds = array;
					obj.BoneIdsCount = (ushort)array.Length;
				}
				item.SkeletonBinding = 0u;
				item.HasSkin = 1;
				item.SkeletonBindUnk1 = 128;
				item.Flags = 1;
			}
			drawable.Skeleton = null;
			DrawableModelsBlock drawableModels = drawable.DrawableModels;
			if (drawableModels.Med == null && drawableModels.Low == null && drawableModels.High != null)
			{
				drawableModels.Med = drawableModels.High;
				drawableModels.Low = drawableModels.High;
				drawable.LodDistMed = Math.Max(drawable.LodDistMed, 9998f);
				drawable.LodDistLow = Math.Max(drawable.LodDistLow, 9998f);
			}
			Finish(drawable);
			if (drawableModels.Med == drawableModels.High)
			{
				drawable.RenderMaskFlagsMed = drawable.RenderMaskFlagsHigh;
			}
			if (drawableModels.Low == drawableModels.High)
			{
				drawable.RenderMaskFlagsLow = drawable.RenderMaskFlagsHigh;
			}
		}
		return yddFile.Save();
	}

	public static double HeadShare(byte[] clothingYdd)
	{
		YddFile yddFile = new YddFile();
		yddFile.Load(clothingYdd);
		double num = 0.0;
		double num2 = 0.0;
		DrawableModel[] array = yddFile.Drawables?.FirstOrDefault()?.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		foreach (DrawableModel drawableModel in array)
		{
			if (drawableModel.HasSkin == 0)
			{
				continue;
			}
			DrawableGeometry[] array2 = drawableModel.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array2)
			{
				VertexData vertexData = drawableGeometry.VertexData;
				if (vertexData == null || !Has(vertexData, 1) || !Has(vertexData, 2))
				{
					continue;
				}
				for (int k = 0; k < vertexData.VertexCount; k++)
				{
					Color colour = vertexData.GetColour(k, 1);
					Color colour2 = vertexData.GetColour(k, 2);
					(byte, byte)[] array3 = new (byte, byte)[4]
					{
						(colour.R, colour2.R),
						(colour.G, colour2.G),
						(colour.B, colour2.B),
						(colour.A, colour2.A)
					};
					for (int l = 0; l < array3.Length; l++)
					{
						var (b, b2) = array3[l];
						if (b != 0)
						{
							int num3 = ((drawableGeometry.BoneIds != null && b2 < drawableGeometry.BoneIds.Length) ? drawableGeometry.BoneIds[b2] : b2);
							num2 += (double)(int)b;
							if (num3 >= 98 && num3 <= 123)
							{
								num += (double)(int)b;
							}
						}
					}
				}
			}
		}
		if (!(num2 > 0.0))
		{
			return 0.0;
		}
		return num / num2;
	}

	public static byte[] ClothingToHeadProp(byte[] clothingYdd)
	{
		Matrix m = Matrix.Invert(Head.Bind);
		YddFile yddFile = new YddFile();
		yddFile.Load(clothingYdd);
		Drawable[] array = yddFile.Drawables ?? Array.Empty<Drawable>();
		foreach (Drawable drawable in array)
		{
			DrawableModel[] obj = drawable.DrawableModels?.High ?? throw new InvalidOperationException("У вещи нет модели.");
			bool flag = HasFur(drawable);
			HashSet<VertexData> hashSet = new HashSet<VertexData>();
			DrawableModel[] array2 = obj;
			foreach (DrawableModel drawableModel in array2)
			{
				DrawableGeometry[] array3 = drawableModel.Geometries ?? Array.Empty<DrawableGeometry>();
				foreach (DrawableGeometry drawableGeometry in array3)
				{
					VertexData vertexData = drawableGeometry.VertexData;
					if (vertexData == null || !hashSet.Add(vertexData))
					{
						continue;
					}
					if (flag && (!Has(vertexData, 1) || !Has(vertexData, 2)))
					{
						AddComponents(drawableGeometry, 1, 2);
					}
					for (int l = 0; l < vertexData.VertexCount; l++)
					{
						TransformVertex(vertexData, l, m);
						if (flag)
						{
							vertexData.SetColour(l, 1, new Color(byte.MaxValue, (byte)0, (byte)0, (byte)0));
							vertexData.SetColour(l, 2, new Color((byte)0, (byte)0, (byte)0, (byte)0));
						}
					}
					drawableGeometry.BoneIds = null;
					drawableGeometry.BoneIdsCount = 0;
				}
				drawableModel.SkeletonBinding = 0u;
				if (flag)
				{
					drawableModel.HasSkin = 1;
					drawableModel.SkeletonBindUnk1 = 1;
					drawableModel.Flags = 1;
				}
				else
				{
					drawableModel.Flags = 0;
				}
			}
			drawable.Skeleton = null;
			DrawableModelsBlock drawableModels = drawable.DrawableModels;
			DrawableModelsBlock drawableModels2 = drawable.DrawableModels;
			DrawableModel[] array4 = (drawable.DrawableModels.VLow = null);
			array2 = (drawableModels2.Low = array4);
			drawableModels.Med = array2;
			drawable.LodDistHigh = Math.Max(drawable.LodDistHigh, 9998f);
			float num = (drawable.LodDistVlow = 0f);
			float lodDistMed = (drawable.LodDistLow = num);
			drawable.LodDistMed = lodDistMed;
			Finish(drawable);
			uint num4 = (drawable.RenderMaskFlagsVlow = 0u);
			uint renderMaskFlagsMed = (drawable.RenderMaskFlagsLow = num4);
			drawable.RenderMaskFlagsMed = renderMaskFlagsMed;
		}
		return yddFile.Save();
	}

	public static bool HasFur(Drawable d)
	{
		ShaderGroup shaderGroup = d.ShaderGroup;
		if (shaderGroup == null)
		{
			return false;
		}
		return shaderGroup.Shaders?.data_items?.Any((ShaderFX s) => s != null && ((uint)s.Name == PedFur || (uint)s.FileName == JenkHash.GenHash("ped_fur.sps"))) == true;
	}

	private static bool Has(VertexData vd, int sem)
	{
		return ((vd.Info.Flags >> sem) & 1) != 0;
	}

	internal static IEnumerable<DrawableModel> Lods(Drawable d)
	{
		return new DrawableModel[4][]
		{
			d.DrawableModels?.High,
			d.DrawableModels?.Med,
			d.DrawableModels?.Low,
			d.DrawableModels?.VLow
		}.Where((DrawableModel[] x) => x != null).SelectMany((DrawableModel[] x) => x).Distinct();
	}

	private static void TransformVertex(VertexData vd, int v, Matrix m)
	{
		vd.SetVector3(v, 0, Vector3.TransformCoordinate(vd.GetVector3(v, 0), m));
		int[] array = new int[3] { 3, 14, 15 };
		foreach (int num in array)
		{
			if (Has(vd, num))
			{
				switch (vd.Info.GetComponentType(num))
				{
				case VertexComponentType.Float3:
					vd.SetVector3(v, num, Vector3.Normalize(Vector3.TransformNormal(vd.GetVector3(v, num), m)));
					break;
				case VertexComponentType.Float4:
				{
					Vector4 vector2 = vd.GetVector4(v, num);
					vd.SetVector4(v, num, new Vector4(Vector3.Normalize(Vector3.TransformNormal(new Vector3(vector2.X, vector2.Y, vector2.Z), m)), vector2.W));
					break;
				}
				case VertexComponentType.Half4:
				{
					Half4 half = vd.GetHalf4(v, num);
					Vector3 vector = Vector3.Normalize(Vector3.TransformNormal(new Vector3(half.X, half.Y, half.Z), m));
					vd.SetHalf4(v, num, new Half4(vector.X, vector.Y, vector.Z, (float)half.W));
					break;
				}
				case VertexComponentType.RGBA8SNorm:
				{
					Vector4 rGBA8SNorm = vd.GetRGBA8SNorm(v, num);
					vd.SetRGBA8SNorm(v, num, new Vector4(Vector3.Normalize(Vector3.TransformNormal(new Vector3(rGBA8SNorm.X, rGBA8SNorm.Y, rGBA8SNorm.Z), m)), rGBA8SNorm.W));
					break;
				}
				default:
					throw new NotSupportedException($"Формат вершин {vd.Info.GetComponentType(num)} не поддержан.");
				}
			}
		}
	}

	private static void AddComponents(DrawableGeometry g, params int[] sems)
	{
		VertexData vertexData = g.VertexData;
		VertexDeclaration info = vertexData.Info;
		ulong num = (ulong)info.Types;
		uint num2 = info.Flags;
		foreach (int num3 in sems)
		{
			num2 |= (uint)(1 << num3);
			num = (num & (ulong)(~(15L << num3 * 4))) | (ulong)(9L << num3 * 4);
		}
		VertexDeclaration vertexDeclaration = new VertexDeclaration
		{
			Flags = num2,
			Types = (VertexDeclarationTypes)num,
			Unknown_6h = info.Unknown_6h
		};
		vertexDeclaration.UpdateCountAndStride();
		byte[] array = new byte[vertexData.VertexCount * vertexDeclaration.Stride];
		for (int j = 0; j < 16; j++)
		{
			if (((info.Flags >> j) & 1) != 0)
			{
				int sizeInBytes = VertexComponentTypes.GetSizeInBytes(info.GetComponentType(j));
				int componentOffset = info.GetComponentOffset(j);
				int componentOffset2 = vertexDeclaration.GetComponentOffset(j);
				for (int k = 0; k < vertexData.VertexCount; k++)
				{
					Buffer.BlockCopy(vertexData.VertexBytes, k * info.Stride + componentOffset, array, k * vertexDeclaration.Stride + componentOffset2, sizeInBytes);
				}
			}
		}
		vertexData.Info = vertexDeclaration;
		vertexData.VertexBytes = array;
		vertexData.VertexStride = vertexDeclaration.Stride;
		vertexData.VertexType = (VertexType)vertexDeclaration.Flags;
		g.VertexStride = vertexDeclaration.Stride;
		if (g.VertexBuffer != null)
		{
			g.VertexBuffer.Info = vertexDeclaration;
			g.VertexBuffer.VertexStride = vertexDeclaration.Stride;
			if (g.VertexBuffer.Data1 != null)
			{
				g.VertexBuffer.Data1 = vertexData;
			}
			if (g.VertexBuffer.Data2 != null)
			{
				g.VertexBuffer.Data2 = vertexData;
			}
		}
	}

	internal static void Finish(Drawable d)
	{
		Vector3 vector = new Vector3(float.MaxValue);
		Vector3 vector2 = new Vector3(float.MinValue);
		foreach (DrawableModel item2 in Lods(d))
		{
			List<AABB_s> list = new List<AABB_s>();
			DrawableGeometry[] array = item2.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array)
			{
				Vector3 vector3 = new Vector3(float.MaxValue);
				Vector3 vector4 = new Vector3(float.MinValue);
				for (int j = 0; j < drawableGeometry.VertexData.VertexCount; j++)
				{
					Vector3 vector5 = drawableGeometry.VertexData.GetVector3(j, 0);
					vector3 = Vector3.Min(vector3, vector5);
					vector4 = Vector3.Max(vector4, vector5);
				}
				list.Add(new AABB_s
				{
					Min = new Vector4(vector3, vector3.X),
					Max = new Vector4(vector4, vector4.X)
				});
				vector = Vector3.Min(vector, vector3);
				vector2 = Vector3.Max(vector2, vector4);
			}
			if (list.Count > 1)
			{
				AABB_s item = new AABB_s
				{
					Min = new Vector4(float.MaxValue),
					Max = new Vector4(float.MinValue)
				};
				foreach (AABB_s item3 in list)
				{
					item.Min = Vector4.Min(item.Min, item3.Min);
					item.Max = Vector4.Max(item.Max, item3.Max);
				}
				list.Insert(0, item);
			}
			item2.BoundsData = list.ToArray();
		}
		d.BoundingBoxMin = vector;
		d.BoundingBoxMax = vector2;
		d.BoundingCenter = (vector + vector2) * 0.5f;
		d.BoundingSphereRadius = (vector2 - vector).Length() * 0.5f;
		d.BuildAllModels();
		d.BuildVertexDecls();
		d.BuildRenderMasks();
	}
}
