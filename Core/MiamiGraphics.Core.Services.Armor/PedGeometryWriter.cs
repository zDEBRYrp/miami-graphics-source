using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public static class PedGeometryWriter
{
	public const int MaxVertsPerGeometry = 65000;

	public const float DefaultMlThreshold = 0.03f;

	public const string FlatNormalName = "mg_ped_flatn";

	public const string FlatSpecName = "mg_ped_flats";

	private static readonly Vector4 NewColour0 = new Vector4(255f, 128f, 0f, 255f);

	private static readonly Vector4 NewTexCoord1 = new Vector4(0f, 1f, 0f, 0f);

	private static readonly HashSet<uint> ClothShaders = new string[5] { "ped_cloth", "ped_cloth_enveff", "ped_default_cloth", "ped_wrinkle_cloth", "ped_wrinkle_cloth_enveff" }.SelectMany((string n) => new uint[2]
	{
		JenkHash.GenHash(n),
		JenkHash.GenHash(n + ".sps")
	}).ToHashSet();

	public static RigidAddResult AddRigid(Drawable d, RigidMesh mesh, int bone, CharmTextureMode mode, CharmTexture? texture = null, AtlasPlan? atlas = null, RigidLods? lods = null, bool prepareAtlas = true)
	{
		EnsureNoCloth(d);
		mesh.Validate();
		if (lods == null)
		{
			lods = RigidLods.All;
		}
		lods.LowMesh?.Validate();
		if (bone < 0 || bone >= 128)
		{
			throw new ArgumentOutOfRangeException("bone", bone, $"кость 0..{127}");
		}
		if (mode == CharmTextureMode.Embedded && texture == null)
		{
			throw new ArgumentException("Режим своей текстуры без картинки брелка.", "texture");
		}
		if (mode == CharmTextureMode.Atlas && atlas == null)
		{
			throw new ArgumentException("Режим атласа без плана (PedAtlas.Plan).", "atlas");
		}
		ShaderFX[] shaders = d.ShaderGroup?.Shaders?.data_items ?? throw new InvalidDataException("У drawable нет шейдеров.");
		List<(string Name, DrawableModel[] Models)> list = (from l in Lods(d)
			where l.Name switch
			{
				"H" => lods.High, 
				"M" => lods.Med, 
				"L" => lods.Low, 
				_ => false, 
			}
			select l).ToList();
		if (list.Count == 0)
		{
			throw new InvalidOperationException("Ни одного LOD для детали: у drawable нет нужных моделей.");
		}
		RigidMesh body = mesh;
		RigidMesh low = lods.LowMesh ?? mesh;
		if (mode == CharmTextureMode.Atlas)
		{
			body = mesh.WithUvRect(atlas.U0, atlas.V0, atlas.U1, atlas.V1);
			low = low.WithUvRect(atlas.U0, atlas.V0, atlas.U1, atlas.V1);
		}
		List<(string, DrawableModel, int, RigidMesh, List<DrawableGeometry>)> list2 = list.Select(((string Name, DrawableModel[] Models) t) =>
		{
			(int Index, DrawableGeometry Geom) tuple = FirstVestGeometry(d, t.Models[0], t.Name);
			int item6 = tuple.Index;
			DrawableGeometry item7 = tuple.Geom;
			int num3 = t.Models[0].ShaderMapping[item6];
			ShaderParametersBlock parametersList = shaders[num3].ParametersList;
			if (mode == CharmTextureMode.Embedded && (parametersList?.Hashes == null || parametersList.Parameters == null || !parametersList.Hashes.Any((MetaName h) => h == MetaName.diffusesampler)))
			{
				throw new InvalidDataException($"LOD {t.Name}: у шейдера {num3} нет DiffuseSampler, клонировать не с чего.");
			}
			RigidMesh rigidMesh = ((t.Name == "L") ? low : body);
			return (Lod: t.Name, Model: t.Models[0], DonorShader: num3, Src: rigidMesh, Built: BuildGeometries(rigidMesh, item7, bone));
		}).ToList();
		Texture charm = null;
		if (mode == CharmTextureMode.Embedded)
		{
			charm = PedTextureEncoder.Encode(texture.Bgra, texture.Width, texture.Height, texture.Name);
			ShaderGroup shaderGroup = d.ShaderGroup;
			if (shaderGroup != null && shaderGroup.TextureDictionary?.Textures?.data_items?.Any((Texture t) => t.NameHash == charm.NameHash) == true)
			{
				throw new ArgumentException("В словаре drawable уже есть текстура " + charm.Name + ".", "texture");
			}
		}
		if (mode == CharmTextureMode.Atlas)
		{
			if (prepareAtlas)
			{
				PedAtlas.Prepare(d, atlas);
			}
		}
		else
		{
			AddTextures(EnsureDictionary(d), charm);
		}
		Dictionary<int, int> clones = new Dictionary<int, int>();
		List<RigidLodResult> list3 = new List<RigidLodResult>();
		Vector3 vector = d.BoundingBoxMin;
		Vector3 vector2 = d.BoundingBoxMax;
		float num = d.BoundingSphereRadius;
		foreach (var item8 in list2)
		{
			string item = item8.Item1;
			DrawableModel item2 = item8.Item2;
			int item3 = item8.Item3;
			RigidMesh item4 = item8.Item4;
			List<DrawableGeometry> item5 = item8.Item5;
			int shaderIndex = ((mode == CharmTextureMode.Atlas) ? item3 : CloneFor(d, item3, charm, clones));
			int num2 = item2.Geometries.Length;
			item2.Geometries = item2.Geometries.Concat(item5).ToArray();
			item2.ShaderMapping = item2.ShaderMapping.Concat(item5.Select((DrawableGeometry _) => (ushort)shaderIndex)).ToArray();
			foreach (DrawableGeometry item9 in item5)
			{
				item9.ShaderID = (ushort)shaderIndex;
				item9.Shader = d.ShaderGroup.Shaders.data_items[shaderIndex];
			}
			SetCounts(item2);
			RebuildBounds(item2, num2);
			byte renderBucket = d.ShaderGroup.Shaders.data_items[shaderIndex].RenderBucket;
			SetBucketFlag(d, item, renderBucket);
			foreach (Vector3 position in item4.Positions)
			{
				vector = Vector3.Min(vector, position);
				vector2 = Vector3.Max(vector2, position);
				num = Math.Max(num, (position - d.BoundingCenter).Length());
			}
			list3.Add(new RigidLodResult(item, Enumerable.Range(num2, item5.Count).ToArray(), shaderIndex, item5.Sum((DrawableGeometry g) => g.VertexData.VertexCount), item5.Sum((DrawableGeometry g) => (int)g.IndicesCount / 3)));
		}
		d.BoundingBoxMin = vector;
		d.BoundingBoxMax = vector2;
		d.BoundingSphereRadius = num;
		d.BuildRenderMasks();
		return new RigidAddResult(bone, mode, charm?.Name, list3);
	}

	public static int SuggestBone(Drawable d, Vector3 point, int nearest = 24)
	{
		List<(float, byte[], byte[])> list = new List<(float, byte[], byte[])>();
		DrawableModel[] array = d.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		foreach (DrawableModel drawableModel in array)
		{
			foreach (var item5 in VestGeometries(d, new DrawableModel[1] { drawableModel }))
			{
				VertexData vertexData = item5.Geom.VertexData;
				if (PedVertexData.Offset(vertexData.Info, VertexSemantics.BlendIndices) >= 0)
				{
					for (int j = 0; j < vertexData.VertexCount; j++)
					{
						var (item, item2) = PedVertexData.Blend(vertexData, j);
						list.Add(((PedVertexData.Position(vertexData, j) - point).LengthSquared(), item, item2));
					}
				}
			}
		}
		if (list.Count == 0)
		{
			return 38;
		}
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		foreach (var item6 in list.OrderBy(((float Dist, byte[] Bones, byte[] Weights) x) => x.Dist).Take(nearest))
		{
			byte[] item3 = item6.Item2;
			byte[] item4 = item6.Item3;
			for (int num = 0; num < 4; num++)
			{
				if (item4[num] > 0)
				{
					dictionary[item3[num]] = dictionary.GetValueOrDefault(item3[num]) + item4[num];
				}
			}
		}
		if (dictionary.Count != 0)
		{
			return (from kv in dictionary
				orderby kv.Value descending, kv.Key
				select kv).First().Key;
		}
		return 38;
	}

	public static (Vector3 Point, Vector3 Normal, float Distance)? RaycastHigh(Drawable d, Vector3 origin, Vector3 direction)
	{
		Vector3 vector = Vector3.Normalize(direction);
		(Vector3, Vector3, float)? result = null;
		DrawableModel[] array = d.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		foreach (DrawableModel drawableModel in array)
		{
			foreach (var item2 in VestGeometries(d, new DrawableModel[1] { drawableModel }))
			{
				DrawableGeometry item = item2.Geom;
				VertexData vertexData = item.VertexData;
				ushort[] array2 = PedVertexData.Indices(item);
				for (int j = 0; j + 2 < array2.Length; j += 3)
				{
					Vector3 vector2 = PedVertexData.Position(vertexData, array2[j]);
					Vector3 vector3 = PedVertexData.Position(vertexData, array2[j + 1]);
					Vector3 vector4 = PedVertexData.Position(vertexData, array2[j + 2]);
					Vector3 vector5 = vector3 - vector2;
					Vector3 vector6 = vector4 - vector2;
					Vector3 right = Vector3.Cross(vector, vector6);
					float num = Vector3.Dot(vector5, right);
					if (Math.Abs(num) < 1E-10f)
					{
						continue;
					}
					float num2 = 1f / num;
					Vector3 left = origin - vector2;
					float num3 = Vector3.Dot(left, right) * num2;
					if (num3 < 0f || num3 > 1f)
					{
						continue;
					}
					Vector3 right2 = Vector3.Cross(left, vector5);
					float num4 = Vector3.Dot(vector, right2) * num2;
					if (num4 < 0f || num3 + num4 > 1f)
					{
						continue;
					}
					float num5 = Vector3.Dot(vector6, right2) * num2;
					if (!(num5 <= 0f) && (!result.HasValue || !(num5 >= result.GetValueOrDefault().Item3)))
					{
						Vector3 vector7 = Vector3.Normalize(Vector3.Cross(vector5, vector6));
						if (Vector3.Dot(vector7, vector) > 0f)
						{
							vector7 = -vector7;
						}
						result = (origin + vector * num5, vector7, num5);
					}
				}
			}
		}
		return result;
	}

	public static IReadOnlyList<MeshPart> Parts(Drawable d, float weld = 0.0001f)
	{
		DrawableModel drawableModel = d.DrawableModels?.High?.FirstOrDefault() ?? throw new InvalidDataException("У drawable нет LOD High.");
		return VestGeometries(d, new DrawableModel[1] { drawableModel }).SelectMany(((int Index, DrawableGeometry Geom) x) => PedMeshParts.Components(x.Geom, x.Index, weld)).ToList();
	}

	public static IReadOnlyList<PartRemoval> RemoveComponents(Drawable d, IEnumerable<PartId> parts, float mlThreshold = 0.03f, float weld = 0.0001f)
	{
		EnsureNoCloth(d);
		HashSet<PartId> hashSet = parts.ToHashSet();
		if (hashSet.Count == 0)
		{
			throw new ArgumentException("Не выбрано ни одной части.", "parts");
		}
		IReadOnlyList<MeshPart> source = Parts(d, weld);
		DrawableModel drawableModel = d.DrawableModels.High[0];
		Dictionary<DrawableGeometry, HashSet<int>> dictionary = new Dictionary<DrawableGeometry, HashSet<int>>();
		List<(Vector3, Vector3, Vector3)> list = new List<(Vector3, Vector3, Vector3)>();
		foreach (PartId id in hashSet)
		{
			MeshPart? meshPart = source.FirstOrDefault((MeshPart meshPart2) => meshPart2.Geometry == id.Geometry && meshPart2.Id == id.Component) ?? throw new ArgumentException($"Нет части {id.Component} в геометрии {id.Geometry}.", "parts");
			DrawableGeometry drawableGeometry = drawableModel.Geometries[id.Geometry];
			if (!dictionary.TryGetValue(drawableGeometry, out var value))
			{
				value = (dictionary[drawableGeometry] = new HashSet<int>());
			}
			VertexData vertexData = drawableGeometry.VertexData;
			ushort[] array = PedVertexData.Indices(drawableGeometry);
			int[] triangles = meshPart.Triangles;
			foreach (int num2 in triangles)
			{
				value.Add(num2);
				list.Add((PedVertexData.Position(vertexData, array[num2 * 3]), PedVertexData.Position(vertexData, array[num2 * 3 + 1]), PedVertexData.Position(vertexData, array[num2 * 3 + 2])));
			}
		}
		float num3 = mlThreshold * mlThreshold;
		List<(string, DrawableModel, Dictionary<DrawableGeometry, HashSet<int>>)> list2 = new List<(string, DrawableModel, Dictionary<DrawableGeometry, HashSet<int>>)> { ("H", drawableModel, dictionary) };
		foreach (var (text, array2) in Lods(d))
		{
			if (text == "H")
			{
				continue;
			}
			DrawableModel[] array3 = array2;
			foreach (DrawableModel drawableModel2 in array3)
			{
				Dictionary<DrawableGeometry, HashSet<int>> dictionary2 = new Dictionary<DrawableGeometry, HashSet<int>>();
				foreach (var item4 in VestGeometries(d, new DrawableModel[1] { drawableModel2 }))
				{
					DrawableGeometry item = item4.Geom;
					VertexData vertexData2 = item.VertexData;
					ushort[] array4 = PedVertexData.Indices(item);
					HashSet<int> hashSet3 = new HashSet<int>();
					for (int num4 = 0; num4 + 2 < array4.Length; num4 += 3)
					{
						Vector3 p = (PedVertexData.Position(vertexData2, array4[num4]) + PedVertexData.Position(vertexData2, array4[num4 + 1]) + PedVertexData.Position(vertexData2, array4[num4 + 2])) / 3f;
						foreach (var (a, b, c) in list)
						{
							if (MeshSimplify.PointTriDist2(p, a, b, c) <= (double)num3)
							{
								hashSet3.Add(num4 / 3);
								break;
							}
						}
					}
					if (hashSet3.Count > 0)
					{
						dictionary2[item] = hashSet3;
					}
				}
				list2.Add((text, drawableModel2, dictionary2));
			}
		}
		foreach (var item5 in list2)
		{
			string text2;
			DrawableModel drawableModel3;
			Dictionary<DrawableGeometry, HashSet<int>> mcut;
			(text2, drawableModel3, mcut) = item5;
			if (drawableModel3.Geometries.Sum((DrawableGeometry drawableGeometry3) => (int)(drawableGeometry3.IndicesCount / 3) - (mcut.TryGetValue(drawableGeometry3, out HashSet<int> value2) ? value2.Count : 0)) <= 0)
			{
				throw new InvalidOperationException("После удаления в LOD " + text2 + " не остаётся треугольников.");
			}
		}
		List<PartRemoval> list3 = new List<PartRemoval>();
		foreach (var item6 in list2)
		{
			string item2 = item6.Item1;
			DrawableModel model = item6.Item2;
			Dictionary<DrawableGeometry, HashSet<int>> item3 = item6.Item3;
			int trianglesBefore = model.Geometries.Sum((DrawableGeometry drawableGeometry3) => (int)(drawableGeometry3.IndicesCount / 3));
			foreach (var (g, tris) in item3)
			{
				RemoveTriangles(g, tris);
			}
			int[] array5 = (from i in Enumerable.Range(0, model.Geometries.Length)
				where model.Geometries[i].IndicesCount != 0
				select i).ToArray();
			if (array5.Length != model.Geometries.Length)
			{
				model.Geometries = array5.Select((int i) => model.Geometries[i]).ToArray();
				model.ShaderMapping = array5.Select((int i) => model.ShaderMapping[i]).ToArray();
			}
			SetCounts(model);
			RebuildBounds(model, 0);
			list3.Add(new PartRemoval(item2, trianglesBefore, model.Geometries.Sum((DrawableGeometry drawableGeometry3) => (int)(drawableGeometry3.IndicesCount / 3))));
		}
		d.BuildRenderMasks();
		return list3;
	}

	public static IReadOnlyList<PartRemoval> RemoveComponent(Drawable d, PartId part, float mlThreshold = 0.03f, float weld = 0.0001f)
	{
		return RemoveComponents(d, new PartId[1] { part }, mlThreshold, weld);
	}

	public static IReadOnlyList<MaterialChange> SetMaterial(Drawable d, MaterialParams p)
	{
		ShaderFX[] array = d.ShaderGroup?.Shaders?.data_items ?? throw new InvalidDataException("У drawable нет шейдеров.");
		List<MaterialChange> list = new List<MaterialChange>();
		List<(ShaderParameter, Vector4)> list2 = new List<(ShaderParameter, Vector4)>();
		for (int i = 0; i < array.Length; i++)
		{
			ShaderFX shaderFX = array[i];
			if (shaderFX == null || !IsVestShader(shaderFX))
			{
				continue;
			}
			ShaderParametersBlock pl = shaderFX.ParametersList;
			if (pl?.Parameters == null || pl.Hashes == null)
			{
				continue;
			}
			bool flag = Enumerable.Range(0, pl.Parameters.Length).Any((int num6) => pl.Hashes[num6] == MetaName.bumpsampler && pl.Parameters[num6]?.Data is TextureBase);
			for (int num = 0; num < pl.Parameters.Length; num++)
			{
				uint num2 = (uint)pl.Hashes[num];
				float num3;
				string param;
				switch (num2)
				{
				case 4095226703u:
					num3 = p.SpecularIntensity;
					param = "specularIntensityMult";
					break;
				case 2272544384u:
					num3 = p.SpecularFalloff;
					param = "specularFalloffMult";
					break;
				default:
					if (!((num2 == 4134611841u) & flag))
					{
						continue;
					}
					num3 = p.Bumpiness;
					param = "bumpiness";
					break;
				}
				if (num3 != 1f && pl.Parameters[num]?.Data is Vector4 vector)
				{
					Vector4 item = new Vector4(vector.X * num3, vector.Y, vector.Z, vector.W);
					list2.Add((pl.Parameters[num], item));
					list.Add(new MaterialChange(i, param, vector.X, item.X));
				}
			}
		}
		(float, string)[] array2 = new (float, string)[3]
		{
			(p.SpecularIntensity, "specularIntensityMult"),
			(p.SpecularFalloff, "specularFalloffMult"),
			(p.Bumpiness, "bumpiness")
		};
		for (int num4 = 0; num4 < array2.Length; num4++)
		{
			var (num5, name) = array2[num4];
			if (num5 != 1f && !list.Any((MaterialChange c) => c.Param == name))
			{
				throw new InvalidOperationException($"В шейдерах жилета нет параметра {name} для множителя ×{num5}.");
			}
		}
		foreach (var item4 in list2)
		{
			ShaderParameter item2 = item4.Item1;
			Vector4 item3 = item4.Item2;
			item2.Data = item3;
		}
		return list;
	}

	public static UvReport ReportUv(Drawable d)
	{
		return PedUvReport.Report(d);
	}

	public static Drawable SingleDrawable(YddFile ydd)
	{
		Drawable[] array = ydd.DrawableDict?.Drawables?.data_items;
		if (array == null || array.Length != 1)
		{
			throw new InvalidDataException($"В ydd {array?.Length ?? 0} drawable, у ped-вещи должен быть один.");
		}
		return array[0];
	}

	public static void EnsureNoCloth(Drawable d)
	{
		ShaderFX[] array = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		foreach (ShaderFX shaderFX in array)
		{
			if (shaderFX != null && (ClothShaders.Contains(shaderFX.FileName) || ClothShaders.Contains(shaderFX.Name)))
			{
				throw new InvalidOperationException("Вещь с тканью (ped_cloth): геометрию не меняем, доступна только перекраска.");
			}
		}
	}

	internal static IEnumerable<(string Name, DrawableModel[] Models)> Lods(Drawable d)
	{
		DrawableModelsBlock m = d.DrawableModels;
		DrawableModel[] array = m?.High;
		if (array != null && array.Length > 0)
		{
			yield return (Name: "H", Models: array);
		}
		DrawableModel[] array2 = m?.Med;
		if (array2 != null && array2.Length > 0)
		{
			yield return (Name: "M", Models: array2);
		}
		DrawableModel[] array3 = m?.Low;
		if (array3 != null && array3.Length > 0)
		{
			yield return (Name: "L", Models: array3);
		}
	}

	internal static IEnumerable<(int Index, DrawableGeometry Geom)> VestGeometries(Drawable d, DrawableModel[]? models)
	{
		ShaderFX[] shaders = d.ShaderGroup?.Shaders?.data_items;
		if (models == null || shaders == null)
		{
			yield break;
		}
		foreach (DrawableModel model in models)
		{
			for (int j = 0; j < (model.Geometries?.Length ?? 0); j++)
			{
				int num = ((j < (model.ShaderMapping?.Length ?? 0)) ? model.ShaderMapping[j] : (-1));
				if (num >= 0 && num < shaders.Length && IsVestShader(shaders[num]))
				{
					DrawableGeometry drawableGeometry = model.Geometries[j];
					if (drawableGeometry?.VertexData?.VertexBytes != null && drawableGeometry.IndexBuffer?.Indices != null)
					{
						yield return (Index: j, Geom: drawableGeometry);
					}
				}
			}
		}
	}

	internal static bool IsVestShader(ShaderFX? sh)
	{
		ShaderParametersBlock shaderParametersBlock = sh?.ParametersList;
		if (shaderParametersBlock?.Parameters == null || shaderParametersBlock.Hashes == null)
		{
			return false;
		}
		for (int i = 0; i < shaderParametersBlock.Parameters.Length; i++)
		{
			if (shaderParametersBlock.Hashes[i] == MetaName.diffusesampler)
			{
				return !(shaderParametersBlock.Parameters[i]?.Data is Texture);
			}
		}
		return false;
	}

	private static (int Index, DrawableGeometry Geom) FirstVestGeometry(Drawable d, DrawableModel model, string lod)
	{
		foreach (var item in VestGeometries(d, new DrawableModel[1] { model }))
		{
			VertexDeclaration info = item.Geom.VertexData.Info;
			if (PedVertexData.Has(info, VertexSemantics.Position) && PedVertexData.Has(info, VertexSemantics.TexCoord0) && PedVertexData.Has(info, VertexSemantics.BlendIndices) && PedVertexData.Has(info, VertexSemantics.BlendWeights))
			{
				return item;
			}
		}
		throw new InvalidDataException("LOD " + lod + ": нет скиновой геометрии жилета, от которой взять декларацию.");
	}

	private static List<DrawableGeometry> BuildGeometries(RigidMesh src, DrawableGeometry donor, int bone)
	{
		VertexDeclaration info = donor.VertexData.Info;
		VertexDeclaration decl = new VertexDeclaration
		{
			Flags = info.Flags,
			Stride = info.Stride,
			Unknown_6h = info.Unknown_6h,
			Count = info.Count,
			Types = info.Types
		};
		int stride = decl.Stride;
		int num = bone;
		ushort[] boneIds = donor.BoneIds;
		if (boneIds != null && boneIds.Length > 0)
		{
			num = Array.IndexOf(boneIds, (ushort)bone);
			if (num < 0)
			{
				throw new InvalidDataException($"Кости {bone} нет в BoneIds донора ({boneIds.Length} шт.).");
			}
		}
		if (num > 255)
		{
			throw new InvalidDataException($"Номер кости {num} не помещается в байт BlendIndices.");
		}
		Vector4[] array = ((PedVertexData.Has(decl, VertexSemantics.Tangent) || PedVertexData.Has(decl, VertexSemantics.Binormal)) ? PedTangents.Compute(src.Positions, src.Normals, src.Uvs, src.Indices) : null);
		VertexSemantics[] array2 = (from k in Enumerable.Range(0, 16)
			where ((decl.Flags >> k) & 1) == 1
			select (VertexSemantics)k).ToArray();
		int[] array3 = array2.Select((VertexSemantics s) => decl.GetComponentOffset((int)s)).ToArray();
		VertexComponentType[] array4 = array2.Select((VertexSemantics s) => decl.GetComponentType((int)s)).ToArray();
		List<DrawableGeometry> list = new List<DrawableGeometry>();
		foreach (var item3 in SplitForUInt16(src.Indices, src.VertexCount, 65000))
		{
			int[] item = item3.Source;
			ushort[] item2 = item3.Indices;
			byte[] array5 = new byte[item.Length * stride];
			for (int num2 = 0; num2 < item.Length; num2++)
			{
				int num3 = item[num2];
				Vector3 vector = Vector3.Normalize(src.Normals[num3]);
				for (int num4 = 0; num4 < array2.Length; num4++)
				{
					Vector4 value = array2[num4] switch
					{
						VertexSemantics.Position => new Vector4(src.Positions[num3], 0f), 
						VertexSemantics.BlendWeights => new Vector4(255f, 0f, 0f, 0f), 
						VertexSemantics.BlendIndices => new Vector4(num, 0f, 0f, 0f), 
						VertexSemantics.Normal => new Vector4(vector, 0f), 
						VertexSemantics.Colour0 => NewColour0, 
						VertexSemantics.Colour1 => Vector4.Zero, 
						VertexSemantics.TexCoord0 => new Vector4(src.Uvs[num3], 0f, 0f), 
						VertexSemantics.TexCoord1 => NewTexCoord1, 
						VertexSemantics.Tangent => array[num3], 
						VertexSemantics.Binormal => new Vector4(Vector3.Cross(vector, new Vector3(array[num3].X, array[num3].Y, array[num3].Z)) * array[num3].W, 0f), 
						_ => Vector4.Zero, 
					};
					PedVertexData.Write(array5, num2 * stride + array3[num4], array4[num4], value, array2[num4], decl.Flags);
				}
			}
			VertexData vertexData = new VertexData
			{
				Info = decl,
				VertexType = (VertexType)decl.Flags,
				VertexStride = stride,
				VertexCount = item.Length,
				VertexBytes = array5
			};
			VertexBuffer vertexBuffer = new VertexBuffer
			{
				Data1 = vertexData,
				Data2 = vertexData,
				Info = decl,
				VertexCount = (uint)item.Length,
				VertexStride = (ushort)stride,
				VFT = donor.VertexBuffer.VFT,
				Unknown_4h = donor.VertexBuffer.Unknown_4h,
				Flags = donor.VertexBuffer.Flags
			};
			IndexBuffer indexBuffer = new IndexBuffer
			{
				IndicesCount = (uint)item2.Length,
				Indices = item2,
				VFT = donor.IndexBuffer.VFT,
				Unknown_4h = donor.IndexBuffer.Unknown_4h
			};
			list.Add(new DrawableGeometry
			{
				VertexData = vertexData,
				VertexBuffer = vertexBuffer,
				IndexBuffer = indexBuffer,
				VFT = donor.VFT,
				Unknown_4h = donor.Unknown_4h,
				Unknown_62h = donor.Unknown_62h,
				IndicesCount = (uint)item2.Length,
				TrianglesCount = (uint)item2.Length / 3u,
				VerticesCount = (ushort)item.Length,
				VertexStride = (ushort)stride,
				BoneIds = donor.BoneIds?.ToArray(),
				BoneIdsCount = (ushort)(donor.BoneIds?.Length ?? 0)
			});
		}
		return list;
	}

	internal static List<(int[] Source, ushort[] Indices)> SplitForUInt16(IReadOnlyList<int> indices, int vertexCount, int maxVerts)
	{
		if (maxVerts < 3 || maxVerts > 65536)
		{
			throw new ArgumentOutOfRangeException("maxVerts");
		}
		List<(int[], ushort[])> list = new List<(int[], ushort[])>();
		Dictionary<int, ushort> remap = new Dictionary<int, ushort>();
		List<int> pv = new List<int>();
		List<ushort> pi = new List<ushort>();
		for (int i = 0; i + 2 < indices.Count; i += 3)
		{
			int num = indices[i];
			int num2 = indices[i + 1];
			int num3 = indices[i + 2];
			if ((uint)num >= (uint)vertexCount || (uint)num2 >= (uint)vertexCount || (uint)num3 >= (uint)vertexCount)
			{
				throw new InvalidDataException($"Индекс вне сетки из {vertexCount} вершин.");
			}
			int num4 = ((!remap.ContainsKey(num)) ? 1 : 0) + ((num2 != num && !remap.ContainsKey(num2)) ? 1 : 0) + ((num3 != num && num3 != num2 && !remap.ContainsKey(num3)) ? 1 : 0);
			if (pv.Count + num4 > maxVerts)
			{
				list.Add((pv.ToArray(), pi.ToArray()));
				pv.Clear();
				pi.Clear();
				remap.Clear();
			}
			Take(num);
			Take(num2);
			Take(num3);
		}
		if (pi.Count > 0)
		{
			list.Add((pv.ToArray(), pi.ToArray()));
		}
		return list;
		void Take(int src)
		{
			if (!remap.TryGetValue(src, out var value))
			{
				value = (ushort)pv.Count;
				remap[src] = value;
				pv.Add(src);
			}
			pi.Add(value);
		}
	}

	private static int CloneFor(Drawable d, int donorShader, Texture charm, Dictionary<int, int> clones)
	{
		if (clones.TryGetValue(donorShader, out var value))
		{
			return value;
		}
		ShaderGroup shaderGroup = d.ShaderGroup;
		ShaderFX shaderFX = shaderGroup.Shaders.data_items[donorShader];
		ShaderParametersBlock shaderParametersBlock = shaderFX.ParametersList ?? throw new InvalidDataException($"У шейдера {donorShader} нет параметров.");
		Texture texture = null;
		Texture texture2 = null;
		ShaderParameter[] array = new ShaderParameter[shaderParametersBlock.Parameters.Length];
		bool flag = false;
		ShaderParameter shaderParameter;
		object data;
		for (int i = 0; i < array.Length; array[i] = new ShaderParameter
		{
			DataType = shaderParameter.DataType,
			Unknown_1h = shaderParameter.Unknown_1h,
			Data = data
		}, i++)
		{
			shaderParameter = shaderParametersBlock.Parameters[i];
			uint num = (uint)shaderParametersBlock.Hashes[i];
			data = shaderParameter.Data;
			switch (num)
			{
			case 4059966321u:
				data = charm;
				flag = true;
				continue;
			case 1186448975u:
				if (shaderParameter.Data != null)
				{
					data = texture ?? (texture = FlatHelper(d, "mg_ped_flatn", shaderParameter.Data as Texture, normal: true));
					continue;
				}
				break;
			}
			if (num == 1619499462 && shaderParameter.Data != null)
			{
				data = texture2 ?? (texture2 = FlatHelper(d, "mg_ped_flats", shaderParameter.Data as Texture, normal: false));
			}
		}
		if (!flag)
		{
			throw new InvalidDataException($"У шейдера {donorShader} нет DiffuseSampler.");
		}
		ShaderFX shaderFX2 = new ShaderFX
		{
			Name = shaderFX.Name,
			FileName = shaderFX.FileName,
			RenderBucket = shaderFX.RenderBucket,
			RenderBucketMask = shaderFX.RenderBucketMask,
			Unknown_Ch = shaderFX.Unknown_Ch,
			Unknown_12h = shaderFX.Unknown_12h,
			Unknown_1Ch = shaderFX.Unknown_1Ch,
			Unknown_24h = shaderFX.Unknown_24h,
			Unknown_26h = shaderFX.Unknown_26h,
			Unknown_28h = shaderFX.Unknown_28h,
			ParameterSize = shaderFX.ParameterSize,
			ParameterDataSize = shaderFX.ParameterDataSize,
			ParameterCount = shaderFX.ParameterCount,
			TextureParametersCount = shaderFX.TextureParametersCount
		};
		shaderFX2.ParametersList = new ShaderParametersBlock
		{
			Hashes = (MetaName[])shaderParametersBlock.Hashes.Clone(),
			Parameters = array,
			Count = shaderParametersBlock.Count,
			Owner = shaderFX2
		};
		List<ShaderFX> list = shaderGroup.Shaders.data_items.ToList();
		list.Add(shaderFX2);
		shaderGroup.Shaders.data_items = list.ToArray();
		shaderGroup.ShadersCount1 = (ushort)list.Count;
		shaderGroup.ShadersCount2 = (ushort)list.Count;
		clones[donorShader] = list.Count - 1;
		return list.Count - 1;
	}

	private static Texture FlatHelper(Drawable d, string name, Texture? donor, bool normal)
	{
		TextureDictionary textureDictionary = EnsureDictionary(d);
		uint hash = JenkHash.GenHash(name);
		Texture texture = textureDictionary.Textures?.data_items?.FirstOrDefault((Texture t) => t.NameHash == hash);
		if (texture != null)
		{
			return texture;
		}
		byte[] array = new byte[64];
		for (int num = 0; num < array.Length; num += 4)
		{
			if (normal)
			{
				array[num] = byte.MaxValue;
				array[num + 1] = 128;
				array[num + 2] = 128;
			}
			array[num + 3] = byte.MaxValue;
		}
		Texture texture2 = PedTextureEncoder.Encode(array, 4, 4, name, PedTextureFormat.Bc1, donor);
		if (donor == null)
		{
			texture2.UsageData = (normal ? 537047062u : 536915991u);
		}
		AddTextures(textureDictionary, texture2);
		return texture2;
	}

	private static TextureDictionary EnsureDictionary(Drawable d)
	{
		ShaderGroup shaderGroup = d.ShaderGroup ?? throw new InvalidDataException("У drawable нет ShaderGroup.");
		return shaderGroup.TextureDictionary ?? (shaderGroup.TextureDictionary = new TextureDictionary());
	}

	private static void AddTextures(TextureDictionary dict, params Texture[] add)
	{
		List<Texture> list = (dict.Textures?.data_items ?? Array.Empty<Texture>()).ToList();
		list.AddRange(add);
		dict.BuildFromTextureList(list);
	}

	private static void SetCounts(DrawableModel model)
	{
		model.GeometriesCount1 = (ushort)model.Geometries.Length;
		model.GeometriesCount2 = model.GeometriesCount1;
		model.GeometriesCount3 = model.GeometriesCount1;
	}

	private static void SetBucketFlag(Drawable d, string lod, byte bucket)
	{
		byte b = (byte)(1 << (int)bucket);
		switch (lod)
		{
		case "H":
			d.FlagsHigh |= b;
			break;
		case "M":
			d.FlagsMed |= b;
			break;
		case "L":
			d.FlagsLow |= b;
			break;
		}
	}

	private static void RebuildBounds(DrawableModel model, int keep)
	{
		DrawableGeometry[] geometries = model.Geometries;
		AABB_s[] array = model.BoundsData ?? Array.Empty<AABB_s>();
		List<AABB_s> list = new List<AABB_s>(geometries.Length);
		bool flag = keep > 0 && ((keep == 1 && array.Length >= 1) || array.Length == keep + 1);
		for (int i = 0; i < geometries.Length; i++)
		{
			if (flag && i < keep)
			{
				list.Add((keep == 1) ? array[^1] : array[i + 1]);
			}
			else
			{
				list.Add(Aabb(geometries[i]));
			}
		}
		if (list.Count == 1)
		{
			model.BoundsData = list.ToArray();
			return;
		}
		AABB_s aABB_s = new AABB_s
		{
			Min = new Vector4(float.MaxValue),
			Max = new Vector4(float.MinValue)
		};
		foreach (AABB_s item in list)
		{
			aABB_s.Min = Vector4.Min(aABB_s.Min, item.Min);
			aABB_s.Max = Vector4.Max(aABB_s.Max, item.Max);
		}
		model.BoundsData = new AABB_s[1] { aABB_s }.Concat(list).ToArray();
	}

	private static AABB_s Aabb(DrawableGeometry g)
	{
		VertexData vertexData = g.VertexData;
		Vector3 vector = new Vector3(float.MaxValue);
		Vector3 vector2 = new Vector3(float.MinValue);
		ushort[] array = g.IndexBuffer?.Indices;
		if (array != null && array.Length != 0)
		{
			ushort[] array2 = array;
			foreach (ushort v in array2)
			{
				Vector3 right = PedVertexData.Position(vertexData, v);
				vector = Vector3.Min(vector, right);
				vector2 = Vector3.Max(vector2, right);
			}
		}
		else
		{
			for (int j = 0; j < vertexData.VertexCount; j++)
			{
				Vector3 right2 = PedVertexData.Position(vertexData, j);
				vector = Vector3.Min(vector, right2);
				vector2 = Vector3.Max(vector2, right2);
			}
		}
		return new AABB_s
		{
			Min = new Vector4(vector, vector.X),
			Max = new Vector4(vector2, vector2.X)
		};
	}

	private static void RemoveTriangles(DrawableGeometry g, HashSet<int> tris)
	{
		VertexData vertexData = g.VertexData;
		ushort[] array = PedVertexData.Indices(g);
		Dictionary<ushort, ushort> dictionary = new Dictionary<ushort, ushort>();
		List<ushort> list = new List<ushort>(array.Length);
		List<int> list2 = new List<int>();
		for (int i = 0; i + 2 < array.Length; i += 3)
		{
			if (tris.Contains(i / 3))
			{
				continue;
			}
			for (int j = 0; j < 3; j++)
			{
				ushort num = array[i + j];
				if (!dictionary.TryGetValue(num, out var value))
				{
					value = (dictionary[num] = (ushort)list2.Count);
					list2.Add(num);
				}
				list.Add(value);
			}
		}
		int vertexStride = vertexData.VertexStride;
		byte[] array2 = new byte[list2.Count * vertexStride];
		for (int k = 0; k < list2.Count; k++)
		{
			Buffer.BlockCopy(vertexData.VertexBytes, list2[k] * vertexStride, array2, k * vertexStride, vertexStride);
		}
		vertexData.VertexBytes = array2;
		vertexData.VertexCount = list2.Count;
		if (g.VertexBuffer != null)
		{
			g.VertexBuffer.VertexCount = (uint)list2.Count;
			if (g.VertexBuffer.Data1 != null && g.VertexBuffer.Data1 != vertexData)
			{
				g.VertexBuffer.Data1.VertexBytes = array2;
				g.VertexBuffer.Data1.VertexCount = list2.Count;
			}
			if (g.VertexBuffer.Data2 != null && g.VertexBuffer.Data2 != vertexData)
			{
				g.VertexBuffer.Data2.VertexBytes = array2;
				g.VertexBuffer.Data2.VertexCount = list2.Count;
			}
		}
		g.IndexBuffer.Indices = list.ToArray();
		g.IndexBuffer.IndicesCount = (uint)list.Count;
		g.IndicesCount = (uint)list.Count;
		g.TrianglesCount = (uint)list.Count / 3u;
		g.VerticesCount = (ushort)list2.Count;
	}
}
