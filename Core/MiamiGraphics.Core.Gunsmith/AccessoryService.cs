using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;
using SharpDX;

namespace MiamiGraphics.Core.Gunsmith;

public static class AccessoryService
{
	public readonly record struct MeshVert(Vector3 P, Vector3 N, float U, float V);

	private readonly record struct PartSig(string Tex, Vector3 Min, Vector3 Max);

	internal const int MaxVertsPerGeometry = 65000;

	public const int MaxRawMeshVerts = 200000;

	public static List<string> AttachQuad(string gunDir, byte[] pngBytes, float px, float py, float pz, float nx, float ny, float nz, float size, string texName, bool glbSpace = true)
	{
		(byte[] Bgra, int Width, int Height) tuple = TextureCodec.PngToBgra(pngBytes);
		byte[] item = tuple.Bgra;
		int item2 = tuple.Width;
		int item3 = tuple.Height;
		(Vector3 pos, Vector3 nrm) tuple2 = ToDrawableSpace(px, py, pz, nx, ny, nz, glbSpace);
		Vector3 item4 = tuple2.pos;
		Vector3 item5 = tuple2.nrm;
		float num = size * (float)item3 / (float)item2;
		Vector3 vector = Vector3.Normalize(Vector3.Cross((Math.Abs(item5.Z) < 0.9f) ? new Vector3(0f, 0f, 1f) : new Vector3(1f, 0f, 0f), item5));
		Vector3 vector2 = Vector3.Cross(item5, vector);
		Vector3 vector3 = item4 + item5 * 0.004f;
		List<MeshVert> verts = new List<MeshVert>
		{
			new MeshVert(vector3 - vector * (size / 2f) + vector2 * (num / 2f), item5, 0f, 0f),
			new MeshVert(vector3 + vector * (size / 2f) + vector2 * (num / 2f), item5, 1f, 0f),
			new MeshVert(vector3 + vector * (size / 2f) - vector2 * (num / 2f), item5, 1f, 1f),
			new MeshVert(vector3 - vector * (size / 2f) - vector2 * (num / 2f), item5, 0f, 1f)
		};
		List<ushort> indices = new List<ushort>
		{
			0, 1, 2, 0, 2, 3, 2, 1, 0, 3,
			2, 0
		};
		return PatchGunFiles(gunDir, item, item2, item3, texName, verts, indices);
	}

	public static List<string> AttachPendant(string gunDir, byte[] pngBytes, float px, float py, float pz, float nx, float ny, float nz, float size, float depthFrac, string texName, bool glbSpace = true, bool stand = false, float rotDeg = 0f)
	{
		(byte[] Bgra, int Width, int Height) tuple = TextureCodec.PngToBgra(pngBytes);
		byte[] item = tuple.Bgra;
		int item2 = tuple.Width;
		int item3 = tuple.Height;
		(Vector3 pos, Vector3 nrm) tuple2 = ToDrawableSpace(px, py, pz, nx, ny, nz, glbSpace);
		Vector3 item4 = tuple2.pos;
		Vector3 item5 = tuple2.nrm;
		ExtrudeService.Mesh mesh = ExtrudeService.Build(item, item2, item3, size, size * Math.Clamp(depthFrac, 0.03f, 0.6f));
		if (mesh == null)
		{
			throw new InvalidOperationException(Loc.T("error.outlineFromPngFailedHint"));
		}
		Vector3 vector = new Vector3(item5.X, item5.Y, 0f);
		if (vector.LengthSquared() < 0.0001f)
		{
			vector = new Vector3(0f, -1f, 0f);
		}
		vector.Normalize();
		Vector3 vector2 = new Vector3(0f, 0f, 1f);
		Vector3 vector3 = Vector3.Normalize(Vector3.Cross(vector2, vector));
		float x = (float.IsFinite(rotDeg) ? (Math.Clamp(rotDeg, -180f, 180f) * (float)Math.PI / 180f) : 0f);
		Vector3 vector4 = vector3 * MathF.Cos(x) + vector2 * MathF.Sin(x);
		Vector3 vector5 = -vector3 * MathF.Sin(x) + vector2 * MathF.Cos(x);
		Vector3 vector6 = item4 + item5 * 0.004f;
		float num = 0f;
		if (stand)
		{
			foreach (Vector3 position in mesh.Positions)
			{
				num = Math.Max(num, 0f - position.Y);
			}
		}
		List<MeshVert> list = new List<MeshVert>(mesh.Positions.Count);
		for (int i = 0; i < mesh.Positions.Count; i++)
		{
			Vector3 vector7 = mesh.Positions[i];
			Vector3 vector8 = mesh.Normals[i];
			list.Add(new MeshVert(vector6 + vector4 * vector7.X + vector5 * (vector7.Y + num) + vector * vector7.Z, vector4 * vector8.X + vector5 * vector8.Y + vector * vector8.Z, mesh.UVs[i].X, mesh.UVs[i].Y));
		}
		return PatchGunFiles(gunDir, item, item2, item3, texName, list, mesh.Indices);
	}

	public static List<string> AttachRawMesh(string gunDir, byte[] pngBytes, float[] pos, float[] nrm, float[] uv, int[] idx, string texName)
	{
		int num = pos.Length / 3;
		if (num == 0)
		{
			throw new InvalidOperationException(Loc.T("error.emptyGeometry"));
		}
		if (num > 200000)
		{
			throw new InvalidOperationException(Loc.T("error.modelTooDetailedLimit", ("verts", num), ("limit", 200000)));
		}
		if (idx.Length % 3 != 0)
		{
			throw new InvalidOperationException(Loc.T("error.indicesNotMultipleOf3"));
		}
		(byte[] Bgra, int Width, int Height) tuple = TextureCodec.PngToBgra(pngBytes);
		byte[] item = tuple.Bgra;
		int item2 = tuple.Width;
		int item3 = tuple.Height;
		List<MeshVert> list = new List<MeshVert>(num);
		for (int i = 0; i < num; i++)
		{
			Vector3 n = new Vector3(nrm[i * 3], nrm[i * 3 + 1], nrm[i * 3 + 2]);
			if (n.LengthSquared() < 1E-08f)
			{
				n = new Vector3(0f, 0f, 1f);
			}
			else
			{
				n.Normalize();
			}
			list.Add(new MeshVert(new Vector3(pos[i * 3], pos[i * 3 + 1], pos[i * 3 + 2]), n, (i * 2 + 1 < uv.Length) ? uv[i * 2] : 0f, (i * 2 + 1 < uv.Length) ? uv[i * 2 + 1] : 0f));
		}
		return PatchGunFiles(gunDir, item, item2, item3, texName, SplitForUInt16(list, idx, 65000));
	}

	internal static List<(List<MeshVert> Verts, List<ushort> Indices)> SplitForUInt16(IReadOnlyList<MeshVert> verts, IReadOnlyList<int> indices, int maxVerts)
	{
		if (maxVerts < 3 || maxVerts > 65536)
		{
			throw new ArgumentOutOfRangeException("maxVerts");
		}
		List<(List<MeshVert>, List<ushort>)> list = new List<(List<MeshVert>, List<ushort>)>();
		Dictionary<int, ushort> remap = new Dictionary<int, ushort>();
		List<MeshVert> pv = new List<MeshVert>();
		List<ushort> pi = new List<ushort>();
		for (int i = 0; i + 2 < indices.Count; i += 3)
		{
			int num = indices[i];
			int num2 = indices[i + 1];
			int num3 = indices[i + 2];
			if ((uint)num >= (uint)verts.Count || (uint)num2 >= (uint)verts.Count || (uint)num3 >= (uint)verts.Count)
			{
				throw new InvalidOperationException(Loc.T("error.indexOutOfMesh", ("verts", verts.Count)));
			}
			int num4 = ((!remap.ContainsKey(num)) ? 1 : 0) + ((num2 != num && !remap.ContainsKey(num2)) ? 1 : 0) + ((num3 != num && num3 != num2 && !remap.ContainsKey(num3)) ? 1 : 0);
			if (pv.Count + num4 > maxVerts)
			{
				list.Add((pv, pi));
				pv = new List<MeshVert>();
				pi = new List<ushort>();
				remap.Clear();
			}
			Take(num);
			Take(num2);
			Take(num3);
		}
		if (pi.Count > 0)
		{
			list.Add((pv, pi));
		}
		return list;
		void Take(int src)
		{
			if (!remap.TryGetValue(src, out var value))
			{
				value = (ushort)pv.Count;
				remap[src] = value;
				pv.Add(verts[src]);
			}
			pi.Add(value);
		}
	}

	public static List<string> ListAccessories(string gunDir)
	{
		string[] files = Directory.GetFiles(gunDir, "*.ydr");
		foreach (string path in files)
		{
			string text = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
			if (text.Contains("_mag") || text.Contains("_sight"))
			{
				continue;
			}
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(File.ReadAllBytes(path));
			Drawable drawable = ydrFile.Drawable;
			DrawableModel drawableModel = drawable?.DrawableModels?.High?.FirstOrDefault();
			ShaderFX[] array = drawable?.ShaderGroup?.Shaders?.data_items;
			if (drawableModel?.ShaderMapping == null || array == null)
			{
				continue;
			}
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			ushort[] shaderMapping = drawableModel.ShaderMapping;
			foreach (ushort num in shaderMapping)
			{
				if (num < array.Length)
				{
					Texture texture = FirstTexture(array[num]);
					if (texture != null && texture.Name != null && texture.Name.StartsWith("brelok", StringComparison.OrdinalIgnoreCase))
					{
						hashSet.Add(texture.Name);
					}
				}
			}
			return hashSet.OrderBy((string x) => x).ToList();
		}
		return new List<string>();
	}

	public static List<string> RemoveAccessory(string gunDir, string texName)
	{
		List<string> list = new List<string>();
		string[] files = Directory.GetFiles(gunDir, "*.ydr");
		foreach (string path in files)
		{
			string text = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
			if (!text.Contains("_mag") && !text.Contains("_sight"))
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(File.ReadAllBytes(path));
				if (RemoveFromDrawable(ydrFile.Drawable, texName))
				{
					File.WriteAllBytes(path, ydrFile.Save());
					list.Add(Path.GetFileName(path));
				}
			}
		}
		return list;
	}

	private static List<DrawableGeometry> GlbOrderGeoms(Drawable d)
	{
		List<DrawableGeometry> list = new List<DrawableGeometry>();
		DrawableModel[] array = d?.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		foreach (DrawableModel drawableModel in array)
		{
			if (drawableModel?.Geometries == null)
			{
				continue;
			}
			DrawableGeometry[] geometries = drawableModel.Geometries;
			foreach (DrawableGeometry drawableGeometry in geometries)
			{
				if (drawableGeometry?.VertexData?.VertexBytes != null && drawableGeometry.IndexBuffer?.Indices != null)
				{
					list.Add(drawableGeometry);
				}
			}
		}
		return list;
	}

	private static PartSig SigOf(Drawable d, DrawableGeometry g)
	{
		ShaderFX[] array = d.ShaderGroup?.Shaders?.data_items;
		object obj = ((array == null || g.ShaderID >= array.Length) ? null : FirstTexture(array[g.ShaderID])?.Name);
		AABB_s aABB_s = ComputeAabb(g);
		if (obj == null)
		{
			obj = "";
		}
		return new PartSig((string)obj, new Vector3(aABB_s.Min.X, aABB_s.Min.Y, aABB_s.Min.Z), new Vector3(aABB_s.Max.X, aABB_s.Max.Y, aABB_s.Max.Z));
	}

	public static List<string> RemoveParts(string gunDir, string sourceYdr, IReadOnlyCollection<int> meshIdx)
	{
		YdrFile src = new YdrFile();
		src.Load(File.ReadAllBytes(sourceYdr));
		List<DrawableGeometry> all = GlbOrderGeoms(src.Drawable);
		List<int> list = meshIdx.Distinct().ToList();
		if (list.Count == 0 || list.Any((int i) => i < 0 || i >= all.Count))
		{
			throw new ArgumentException(Loc.T("error.gunPartNotFound"));
		}
		if (list.Count >= all.Count)
		{
			throw new InvalidOperationException(Loc.T("error.gunPartLast"));
		}
		List<PartSig> sigs = list.Select((int i) => SigOf(src.Drawable, all[i])).ToList();
		HashSet<DrawableGeometry> hashSet = list.Select((int i) => all[i]).ToHashSet();
		List<string> list2 = new List<string>();
		string[] files = Directory.GetFiles(gunDir, "*.ydr");
		foreach (string path in files)
		{
			string text = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
			if (!text.Contains("_mag") && !text.Contains("_sight"))
			{
				bool flag = string.Equals(Path.GetFullPath(path), Path.GetFullPath(sourceYdr), StringComparison.OrdinalIgnoreCase);
				YdrFile ydrFile = (flag ? src : new YdrFile());
				if (!flag)
				{
					ydrFile.Load(File.ReadAllBytes(path));
				}
				if (DropParts(ydrFile.Drawable, sigs, flag ? hashSet : null))
				{
					File.WriteAllBytes(path, ydrFile.Save());
					list2.Add(Path.GetFileName(path));
				}
			}
		}
		return list2;
	}

	private static bool DropParts(Drawable d, List<PartSig> sigs, HashSet<DrawableGeometry> exact)
	{
		DrawableModelsBlock drawableModelsBlock = d?.DrawableModels;
		if (drawableModelsBlock == null)
		{
			return false;
		}
		HashSet<DrawableGeometry> drop = new HashSet<DrawableGeometry>(exact ?? new HashSet<DrawableGeometry>());
		DrawableModel[][] array = new DrawableModel[4][] { drawableModelsBlock.High, drawableModelsBlock.Med, drawableModelsBlock.Low, drawableModelsBlock.VLow };
		foreach (DrawableModel[] array2 in array)
		{
			if (array2 == null || (exact != null && array2 == drawableModelsBlock.High))
			{
				continue;
			}
			List<(DrawableGeometry, PartSig)> source = (from g in array2.Where((DrawableModel m) => m?.Geometries != null).SelectMany((DrawableModel m) => m.Geometries)
				where g?.VertexData?.VertexBytes != null
				select (g: g, s: SigOf(d, g))).ToList();
			foreach (PartSig sig in sigs)
			{
				float tol = Math.Max(0.005f, 0.1f * Vector3.Distance(sig.Min, sig.Max));
				(DrawableGeometry, float) tuple = (from c in source.Where(((DrawableGeometry g, PartSig s) c) => string.Equals(c.s.Tex, sig.Tex, StringComparison.OrdinalIgnoreCase)).Select(((DrawableGeometry g, PartSig s) c) => (g: c.g, err: Math.Max(MaxAbs(c.s.Min - sig.Min), MaxAbs(c.s.Max - sig.Max))))
					where c.err <= tol
					orderby c.err
					select c).FirstOrDefault();
				if (tuple.Item1 != null)
				{
					drop.Add(tuple.Item1);
				}
			}
		}
		if (drop.Count == 0)
		{
			return false;
		}
		bool changed = false;
		drawableModelsBlock.High = Strip(drawableModelsBlock.High);
		drawableModelsBlock.Med = Strip(drawableModelsBlock.Med);
		drawableModelsBlock.Low = Strip(drawableModelsBlock.Low);
		drawableModelsBlock.VLow = Strip(drawableModelsBlock.VLow);
		if (!changed)
		{
			return false;
		}
		d.BuildAllModels();
		d.BuildRenderMasks();
		return true;
		DrawableModel[] Strip(DrawableModel[] lod)
		{
			if (lod == null)
			{
				return null;
			}
			List<DrawableModel> list = new List<DrawableModel>();
			foreach (DrawableModel drawableModel in lod)
			{
				if (drawableModel?.Geometries == null || !drawableModel.Geometries.Any(drop.Contains))
				{
					list.Add(drawableModel);
				}
				else
				{
					List<DrawableGeometry> list2 = new List<DrawableGeometry>();
					List<ushort> list3 = new List<ushort>();
					for (int k = 0; k < drawableModel.Geometries.Length; k++)
					{
						if (!drop.Contains(drawableModel.Geometries[k]))
						{
							list2.Add(drawableModel.Geometries[k]);
							list3.Add((drawableModel.ShaderMapping != null && k < drawableModel.ShaderMapping.Length) ? drawableModel.ShaderMapping[k] : drawableModel.Geometries[k].ShaderID);
						}
					}
					changed = true;
					if (list2.Count != 0)
					{
						drawableModel.Geometries = list2.ToArray();
						ushort num = (drawableModel.GeometriesCount3 = (ushort)list2.Count);
						ushort geometriesCount = (drawableModel.GeometriesCount2 = num);
						drawableModel.GeometriesCount1 = geometriesCount;
						drawableModel.ShaderMapping = list3.ToArray();
						RebuildBoundsAll(drawableModel);
						list.Add(drawableModel);
					}
				}
			}
			if (list.Count != 0)
			{
				return list.ToArray();
			}
			return lod;
		}
	}

	private static float MaxAbs(Vector3 v)
	{
		return Math.Max(Math.Abs(v.X), Math.Max(Math.Abs(v.Y), Math.Abs(v.Z)));
	}

	private static Texture FirstTexture(ShaderFX sh)
	{
		ShaderParameter[] array = sh?.ParametersList?.Parameters;
		if (array == null)
		{
			return null;
		}
		ShaderParameter[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			if (array2[i]?.Data is Texture result)
			{
				return result;
			}
		}
		return null;
	}

	private static bool RemoveFromDrawable(Drawable d, string texName)
	{
		DrawableModel drawableModel = d?.DrawableModels?.High?.FirstOrDefault();
		ShaderFX[] array = d?.ShaderGroup?.Shaders?.data_items;
		if (drawableModel?.Geometries == null || drawableModel.ShaderMapping == null || array == null)
		{
			return false;
		}
		HashSet<int> hashSet = new HashSet<int>();
		for (int i = 0; i < array.Length; i++)
		{
			Texture texture = FirstTexture(array[i]);
			if (texture != null && texture.Name != null && texture.Name.Equals(texName, StringComparison.OrdinalIgnoreCase))
			{
				hashSet.Add(i);
			}
		}
		if (hashSet.Count == 0)
		{
			return false;
		}
		List<DrawableGeometry> list = new List<DrawableGeometry>();
		List<ushort> list2 = new List<ushort>();
		for (int j = 0; j < drawableModel.Geometries.Length; j++)
		{
			ushort item = (ushort)((j < drawableModel.ShaderMapping.Length) ? drawableModel.ShaderMapping[j] : 0);
			if (!hashSet.Contains(item))
			{
				list.Add(drawableModel.Geometries[j]);
				list2.Add(item);
			}
		}
		Dictionary<int, int> remap = new Dictionary<int, int>();
		List<ShaderFX> list3 = new List<ShaderFX>();
		for (int k = 0; k < array.Length; k++)
		{
			if (!hashSet.Contains(k))
			{
				remap[k] = list3.Count;
				list3.Add(array[k]);
			}
		}
		d.ShaderGroup.Shaders.data_items = list3.ToArray();
		d.ShaderGroup.ShadersCount1 = (ushort)list3.Count;
		d.ShaderGroup.ShadersCount2 = (ushort)list3.Count;
		drawableModel.Geometries = list.ToArray();
		drawableModel.GeometriesCount1 = (ushort)list.Count;
		drawableModel.GeometriesCount2 = (ushort)list.Count;
		drawableModel.GeometriesCount3 = (ushort)list.Count;
		drawableModel.ShaderMapping = list2.Select((ushort o) => (ushort)remap[o]).ToArray();
		RebuildBoundsAll(drawableModel);
		TextureDictionary textureDictionary = d.ShaderGroup.TextureDictionary;
		if (textureDictionary?.Textures?.data_items != null)
		{
			List<Texture> textures = textureDictionary.Textures.data_items.Where((Texture t) => !t.Name.Equals(texName, StringComparison.OrdinalIgnoreCase)).ToList();
			textureDictionary.BuildFromTextureList(textures);
		}
		d.BuildRenderMasks();
		return true;
	}

	private static void RebuildBoundsAll(DrawableModel model)
	{
		DrawableGeometry[] geometries = model.Geometries;
		if (geometries == null || geometries.Length == 0)
		{
			model.BoundsData = null;
			return;
		}
		List<AABB_s> list = geometries.Select(ComputeAabb).ToList();
		if (list.Count == 1)
		{
			model.BoundsData = list.ToArray();
			return;
		}
		AABB_s item = new AABB_s
		{
			Min = new Vector4(float.MaxValue),
			Max = new Vector4(float.MinValue)
		};
		foreach (AABB_s item2 in list)
		{
			item.Min = Vector4.Min(item.Min, item2.Min);
			item.Max = Vector4.Max(item.Max, item2.Max);
		}
		List<AABB_s> list2 = new List<AABB_s> { item };
		list2.AddRange(list);
		model.BoundsData = list2.ToArray();
	}

	private static (Vector3 pos, Vector3 nrm) ToDrawableSpace(float px, float py, float pz, float nx, float ny, float nz, bool glbSpace)
	{
		Vector3 item = (glbSpace ? new Vector3(px, 0f - pz, py) : new Vector3(px, py, pz));
		Vector3 item2 = (glbSpace ? new Vector3(nx, 0f - nz, ny) : new Vector3(nx, ny, nz));
		if (item2.LengthSquared() < 1E-06f)
		{
			item2 = new Vector3(0f, 0f, 1f);
		}
		item2.Normalize();
		return (pos: item, nrm: item2);
	}

	private static List<string> PatchGunFiles(string gunDir, byte[] bgra, int tw, int th, string texName, List<MeshVert> verts, List<ushort> indices)
	{
		return PatchGunFiles(gunDir, bgra, tw, th, texName, new List<(List<MeshVert>, List<ushort>)> { (verts, indices) });
	}

	private static List<string> PatchGunFiles(string gunDir, byte[] bgra, int tw, int th, string texName, List<(List<MeshVert> Verts, List<ushort> Indices)> parts)
	{
		List<string> list = new List<string>();
		string[] files = Directory.GetFiles(gunDir, "*.ydr");
		foreach (string path in files)
		{
			string text = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
			if (!text.Contains("_mag") && !text.Contains("_sight"))
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(File.ReadAllBytes(path));
				Drawable drawable = ydrFile.Drawable;
				if (drawable?.ShaderGroup != null && drawable.DrawableModels?.High != null && drawable.DrawableModels.High.Length != 0)
				{
					InjectMesh(drawable, bgra, tw, th, texName, parts);
					File.WriteAllBytes(path, ydrFile.Save());
					list.Add(Path.GetFileName(path));
				}
			}
		}
		return list;
	}

	private static void InjectMesh(Drawable d, byte[] bgra, int tw, int th, string texName, List<(List<MeshVert> Verts, List<ushort> Indices)> parts)
	{
		TextureDictionary textureDictionary = d.ShaderGroup.TextureDictionary;
		if (textureDictionary == null)
		{
			textureDictionary = new TextureDictionary();
			d.ShaderGroup.TextureDictionary = textureDictionary;
		}
		List<Texture> list = (textureDictionary.Textures?.data_items ?? Array.Empty<Texture>()).ToList();
		Texture texture = list.FirstOrDefault();
		Texture tex = new Texture
		{
			Name = texName,
			NameHash = JenkHash.GenHash(texName.ToLowerInvariant()),
			Width = (ushort)tw,
			Height = (ushort)th,
			Depth = 1,
			Levels = 1,
			Format = TextureFormat.D3DFMT_A8R8G8B8,
			Stride = (ushort)(tw * 4),
			Data = new TextureData
			{
				FullData = bgra
			},
			VFT = (uint)(((int?)texture?.VFT) ?? (-1811184064)),
			Unknown_4h = (texture?.Unknown_4h ?? 32760),
			Unknown_30h = (texture?.Unknown_30h ?? 1),
			Unknown_32h = (texture?.Unknown_32h ?? 128),
			Usage = (texture?.Usage ?? TextureUsage.UNKNOWN),
			UsageData = (texture?.UsageData ?? 538269056)
		};
		list.RemoveAll((Texture t) => t.NameHash == tex.NameHash);
		list.Add(tex);
		textureDictionary.BuildFromTextureList(list);
		DrawableModel drawableModel = d.DrawableModels.High[0];
		bool skinned = drawableModel.HasSkin != 0;
		DrawableGeometry donorGeom = drawableModel.Geometries?.FirstOrDefault();
		ushort boneLocal = FindMainBoneLocalIndex(d, donorGeom);
		ShaderFX donor = donorGeom?.Shader ?? ((d.ShaderGroup.Shaders.data_items.Length != 0) ? d.ShaderGroup.Shaders.data_items[0] : null);
		ShaderFX shader = CloneShaderWithDiffuse(donor, tex) ?? BuildDefaultShader(tex);
		List<ShaderFX> list2 = d.ShaderGroup.Shaders.data_items.ToList();
		int shaderIdx = list2.Count;
		list2.Add(shader);
		d.ShaderGroup.Shaders.data_items = list2.ToArray();
		d.ShaderGroup.ShadersCount1 = (ushort)list2.Count;
		d.ShaderGroup.ShadersCount2 = (ushort)list2.Count;
		List<DrawableGeometry> list3 = parts.Select(((List<MeshVert> Verts, List<ushort> Indices) p) => BuildGeometry(p.Verts, p.Indices, skinned, boneLocal, shader, donorGeom)).ToList();
		List<DrawableGeometry> list4 = (drawableModel.Geometries ?? Array.Empty<DrawableGeometry>()).ToList();
		list4.AddRange(list3);
		drawableModel.Geometries = list4.ToArray();
		drawableModel.GeometriesCount1 = (ushort)list4.Count;
		drawableModel.GeometriesCount2 = (ushort)list4.Count;
		drawableModel.GeometriesCount3 = (ushort)list4.Count;
		List<ushort> list5 = (drawableModel.ShaderMapping ?? Array.Empty<ushort>()).ToList();
		list5.AddRange(list3.Select((DrawableGeometry _) => (ushort)shaderIdx));
		drawableModel.ShaderMapping = list5.ToArray();
		RebuildBoundsData(drawableModel, list3);
		foreach (MeshVert item in parts.SelectMany(((List<MeshVert> Verts, List<ushort> Indices) p) => p.Verts))
		{
			d.BoundingBoxMin = Vector3.Min(d.BoundingBoxMin, item.P);
			d.BoundingBoxMax = Vector3.Max(d.BoundingBoxMax, item.P);
			float num = (item.P - d.BoundingCenter).Length();
			if (num > d.BoundingSphereRadius)
			{
				d.BoundingSphereRadius = num;
			}
		}
		d.BuildRenderMasks();
	}

	private static byte FindMainBoneLocalIndex(Drawable d, DrawableGeometry donorGeom)
	{
		Bone[] array = d.Skeleton?.Bones?.Items;
		if (array == null || array.Length == 0)
		{
			return 0;
		}
		int num = -1;
		string[] array2 = new string[2] { "Gun_Main_Bone", "Gun_Root" };
		foreach (string b in array2)
		{
			for (int j = 0; j < array.Length; j++)
			{
				if (string.Equals(array[j].Name, b, StringComparison.OrdinalIgnoreCase))
				{
					num = j;
					break;
				}
			}
			if (num >= 0)
			{
				break;
			}
		}
		if (num < 0)
		{
			for (int k = 0; k < array.Length; k++)
			{
				if (array[k].ParentIndex < 0)
				{
					num = k;
					break;
				}
			}
		}
		if (num < 0)
		{
			Console.WriteLine("[Accessory] WARN: кость крепления не найдена, бинжу к 0");
			return 0;
		}
		ushort[] array3 = donorGeom?.BoneIds;
		if (array3 != null)
		{
			for (int l = 0; l < array3.Length; l++)
			{
				if (array3[l] == num)
				{
					return (byte)Math.Min(l, 255);
				}
			}
		}
		return (byte)Math.Min(num, 255);
	}

	private static ShaderFX CloneShaderWithDiffuse(ShaderFX donor, Texture tex)
	{
		ShaderParametersBlock shaderParametersBlock = donor?.ParametersList;
		if (shaderParametersBlock?.Parameters == null || shaderParametersBlock.Hashes == null)
		{
			return null;
		}
		ShaderFX shaderFX = new ShaderFX
		{
			Name = donor.Name,
			FileName = donor.FileName,
			RenderBucket = donor.RenderBucket,
			RenderBucketMask = donor.RenderBucketMask,
			Unknown_Ch = donor.Unknown_Ch,
			Unknown_12h = donor.Unknown_12h,
			Unknown_1Ch = donor.Unknown_1Ch,
			Unknown_24h = donor.Unknown_24h,
			Unknown_26h = donor.Unknown_26h,
			Unknown_28h = donor.Unknown_28h,
			ParameterSize = donor.ParameterSize,
			ParameterDataSize = donor.ParameterDataSize,
			ParameterCount = donor.ParameterCount,
			TextureParametersCount = donor.TextureParametersCount,
			ParametersList = new ShaderParametersBlock()
		};
		bool flag = false;
		ShaderParameter[] array = new ShaderParameter[shaderParametersBlock.Parameters.Length];
		for (int i = 0; i < shaderParametersBlock.Parameters.Length; i++)
		{
			ShaderParameter shaderParameter = shaderParametersBlock.Parameters[i];
			object data = shaderParameter.Data;
			if (!flag && shaderParameter.Data is TextureBase)
			{
				data = tex;
				flag = true;
			}
			array[i] = new ShaderParameter
			{
				DataType = shaderParameter.DataType,
				Unknown_1h = shaderParameter.Unknown_1h,
				Data = data
			};
		}
		if (!flag)
		{
			return null;
		}
		ShaderParametersBlock parametersList = shaderFX.ParametersList;
		parametersList.Hashes = (MetaName[])shaderParametersBlock.Hashes.Clone();
		parametersList.Parameters = array;
		parametersList.Count = shaderParametersBlock.Count;
		return shaderFX;
	}

	private static DrawableGeometry BuildGeometry(List<MeshVert> verts, List<ushort> indices, bool skinned, ushort boneLocal, ShaderFX shader, DrawableGeometry donorGeom)
	{
		VertexDeclaration vertexDeclaration = new VertexDeclaration
		{
			Types = VertexDeclarationTypes.GTAV1,
			Unknown_6h = 0,
			Flags = (skinned ? 95u : 89u),
			Stride = (ushort)(skinned ? 44u : 36u),
			Count = (byte)(skinned ? 6u : 4u)
		};
		ushort stride = vertexDeclaration.Stride;
		byte[] array = new byte[verts.Count * stride];
		using (MemoryStream output = new MemoryStream(array))
		{
			using BinaryWriter binaryWriter = new BinaryWriter(output);
			foreach (MeshVert vert in verts)
			{
				binaryWriter.Write(vert.P.X);
				binaryWriter.Write(vert.P.Y);
				binaryWriter.Write(vert.P.Z);
				if (skinned)
				{
					binaryWriter.Write(byte.MaxValue);
					binaryWriter.Write((byte)0);
					binaryWriter.Write((byte)0);
					binaryWriter.Write((byte)0);
					binaryWriter.Write((byte)boneLocal);
					binaryWriter.Write((byte)0);
					binaryWriter.Write((byte)0);
					binaryWriter.Write((byte)0);
				}
				binaryWriter.Write(vert.N.X);
				binaryWriter.Write(vert.N.Y);
				binaryWriter.Write(vert.N.Z);
				binaryWriter.Write(byte.MaxValue);
				binaryWriter.Write(byte.MaxValue);
				binaryWriter.Write(byte.MaxValue);
				binaryWriter.Write(byte.MaxValue);
				binaryWriter.Write(vert.U);
				binaryWriter.Write(vert.V);
			}
		}
		VertexData vertexData = new VertexData
		{
			Info = vertexDeclaration,
			VertexType = (VertexType)vertexDeclaration.Flags,
			VertexStride = stride,
			VertexCount = verts.Count,
			VertexBytes = array
		};
		VertexBuffer vertexBuffer = new VertexBuffer
		{
			Data1 = vertexData,
			Data2 = vertexData,
			Info = vertexDeclaration,
			VertexCount = (uint)verts.Count,
			VertexStride = stride,
			VFT = (donorGeom?.VertexBuffer?.VFT ?? 1080153064),
			Unknown_4h = 1u
		};
		IndexBuffer indexBuffer = new IndexBuffer
		{
			IndicesCount = (uint)indices.Count,
			Indices = indices.ToArray(),
			VFT = (donorGeom?.IndexBuffer?.VFT ?? 1080111576),
			Unknown_4h = 1u
		};
		return new DrawableGeometry
		{
			Shader = shader,
			VertexData = vertexData,
			VertexBuffer = vertexBuffer,
			IndexBuffer = indexBuffer,
			VFT = (donorGeom?.VFT ?? 1080133736),
			Unknown_4h = (donorGeom?.Unknown_4h ?? 1),
			IndicesCount = (uint)indices.Count,
			TrianglesCount = (uint)indices.Count / 3u,
			VerticesCount = (ushort)verts.Count,
			Unknown_62h = 3,
			VertexStride = stride,
			BoneIds = donorGeom?.BoneIds?.ToArray(),
			BoneIdsCount = (ushort)(donorGeom?.BoneIds?.Length).GetValueOrDefault()
		};
	}

	private static void RebuildBoundsData(DrawableModel model, IReadOnlyList<DrawableGeometry> newGeoms)
	{
		DrawableGeometry[] geometries = model.Geometries;
		AABB_s[] array = model.BoundsData ?? Array.Empty<AABB_s>();
		List<AABB_s> list = new List<AABB_s>();
		int num = geometries.Length - newGeoms.Count;
		if (num >= 1)
		{
			if (num == 1 && array.Length >= 1)
			{
				list.Add(array[^1]);
			}
			else if (array.Length == num + 1)
			{
				list.AddRange(array.Skip(1));
			}
			else if (array.Length == num)
			{
				list.AddRange(array);
			}
		}
		while (list.Count < num)
		{
			list.Add(array.LastOrDefault());
		}
		list.AddRange(newGeoms.Select(ComputeAabb));
		if (list.Count == 1)
		{
			model.BoundsData = list.ToArray();
			return;
		}
		AABB_s item = new AABB_s
		{
			Min = new Vector4(float.MaxValue),
			Max = new Vector4(float.MinValue)
		};
		foreach (AABB_s item2 in list)
		{
			item.Min = Vector4.Min(item.Min, item2.Min);
			item.Max = Vector4.Max(item.Max, item2.Max);
		}
		List<AABB_s> list2 = new List<AABB_s> { item };
		list2.AddRange(list);
		model.BoundsData = list2.ToArray();
	}

	private static AABB_s ComputeAabb(DrawableGeometry g)
	{
		AABB_s result = new AABB_s
		{
			Min = new Vector4(float.MaxValue),
			Max = new Vector4(float.MinValue)
		};
		byte[] vertexBytes = g.VertexData.VertexBytes;
		int vertexStride = g.VertexData.VertexStride;
		int vertexCount = g.VertexData.VertexCount;
		for (int i = 0; i < vertexCount; i++)
		{
			float num = BitConverter.ToSingle(vertexBytes, i * vertexStride);
			float y = BitConverter.ToSingle(vertexBytes, i * vertexStride + 4);
			float z = BitConverter.ToSingle(vertexBytes, i * vertexStride + 8);
			Vector4 right = new Vector4(num, y, z, num);
			result.Min = Vector4.Min(result.Min, right);
			result.Max = Vector4.Max(result.Max, right);
		}
		return result;
	}

	private static ShaderFX BuildDefaultShader(Texture tex)
	{
		ShaderFX shaderFX = new ShaderFX
		{
			Name = JenkHash.GenHash("default"),
			FileName = JenkHash.GenHash("default.sps"),
			Unknown_Ch = 0u,
			RenderBucket = 0,
			Unknown_12h = 32768,
			Unknown_1Ch = 0u,
			Unknown_24h = 0,
			Unknown_26h = 0,
			Unknown_28h = 0uL,
			ParametersList = new ShaderParametersBlock()
		};
		List<ShaderParamNames> pNames = new List<ShaderParamNames>();
		List<ShaderParameter> pVals = new List<ShaderParameter>();
		Add(ShaderParamNames.DiffuseSampler, tex);
		Add(ShaderParamNames.matMaterialColorScale, new Vector4(1f, 0f, 0f, 1f));
		Add(ShaderParamNames.HardAlphaBlend, new Vector4(0f, 0f, 0f, 0f));
		Add(ShaderParamNames.useTessellation, new Vector4(0f, 0f, 0f, 0f));
		Add(ShaderParamNames.wetnessMultiplier, new Vector4(1f, 0f, 0f, 0f));
		Add(ShaderParamNames.globalAnimUV1, new Vector4(0f, 1f, 0f, 0f));
		Add(ShaderParamNames.globalAnimUV0, new Vector4(1f, 0f, 0f, 0f));
		for (int i = 0; i < pVals.Count; i++)
		{
			if (pVals[i].DataType == 1)
			{
				pVals[i].Unknown_1h = (byte)(160 + (pVals.Count - 1 - i));
			}
		}
		ShaderParametersBlock parametersList = shaderFX.ParametersList;
		parametersList.Hashes = pNames.Select((ShaderParamNames x) => (MetaName)x).ToArray();
		parametersList.Parameters = pVals.ToArray();
		parametersList.Count = pVals.Count;
		shaderFX.ParameterSize = parametersList.ParametersSize;
		shaderFX.ParameterDataSize = (ushort)(parametersList.BlockLength + 36);
		shaderFX.ParameterCount = (byte)pVals.Count;
		shaderFX.TextureParametersCount = parametersList.TextureParamsCount;
		shaderFX.RenderBucketMask = (uint)((1 << (int)shaderFX.RenderBucket) | 0xFF00);
		return shaderFX;
		void Add(ShaderParamNames name, object val)
		{
			ShaderParameter shaderParameter = new ShaderParameter
			{
				Data = val
			};
			if (val is TextureBase)
			{
				shaderParameter.DataType = 0;
				shaderParameter.Unknown_1h = (byte)((pNames.Count > 0) ? ((uint)(pNames.Count + 1)) : 0u);
			}
			else
			{
				shaderParameter.DataType = 1;
			}
			pNames.Add(name);
			pVals.Add(shaderParameter);
		}
	}
}
