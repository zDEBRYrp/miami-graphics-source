using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.WorldLook;

public static class WorldLookReader
{
	private static readonly uint DiffuseSampler = JenkHash.GenHash("diffusesampler");

	private static readonly uint TextureSampler = JenkHash.GenHash("texturesampler");

	private static readonly Dictionary<uint, string> Shaders = BuildShaders();

	public static List<string> Resolve(string gameRoot, string spec)
	{
		List<string> list = new List<string>();
		string[] array = spec.Split('|');
		for (int i = 0; i < array.Length; i++)
		{
			string text = WorldLookGame.Norm(array[i]);
			int num = text.IndexOf("/*", StringComparison.Ordinal);
			if (num > 0)
			{
				string text2 = text;
				int num2 = num + 2;
				string ext = text2.Substring(num2, text2.Length - num2);
				List<string> list2 = (from f in WorldLookGame.List(gameRoot, text.Substring(0, num))
					where f.EndsWith(ext, StringComparison.OrdinalIgnoreCase)
					select f).ToList();
				if (list2.Count > 0)
				{
					return list2;
				}
			}
			else if (WorldLookGame.Has(gameRoot, text))
			{
				list.Add(text);
				return list;
			}
		}
		return list;
	}

	public static bool Present(string gameRoot, WorldLookTarget t)
	{
		return t.Models.All((string m) => Resolve(gameRoot, m).Count > 0);
	}

	public static List<string> Files(string gameRoot, WorldLookTarget t)
	{
		return t.Models.Concat(t.Dictionaries).SelectMany((string s) => Resolve(gameRoot, s)).Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();
	}

	public static Dictionary<string, List<(WorldResource Res, WorldSheet Sheet)>> SheetsOf(string gameRoot, WorldLookTarget t)
	{
		Dictionary<string, List<(WorldResource, WorldSheet)>> dictionary = new Dictionary<string, List<(WorldResource, WorldSheet)>>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in Files(gameRoot, t))
		{
			WorldResource worldResource = WorldLookGame.Resource(gameRoot, item);
			foreach (WorldSheet item2 in WorldLookSheets.Scan(worldResource))
			{
				if (!dictionary.TryGetValue(item2.Name, out var value))
				{
					value = (dictionary[item2.Name] = new List<(WorldResource, WorldSheet)>());
				}
				value.Add((worldResource, item2));
			}
		}
		foreach (List<(WorldResource, WorldSheet)> value2 in dictionary.Values)
		{
			value2.Sort(((WorldResource, WorldSheet) a, (WorldResource, WorldSheet) b) => ((long)b.Item2.Width * (long)b.Item2.Height).CompareTo((long)a.Item2.Width * (long)a.Item2.Height));
		}
		return dictionary;
	}

	public static WorldModel Read(string gameRoot, WorldLookTarget t, int maxEdge)
	{
		if (!Present(gameRoot, t))
		{
			throw new WorldLookException("no_file", t.Kind + "/" + t.Id + ": файлов цели в игре нет");
		}
		List<WorldPart> list = new List<WorldPart>();
		foreach (string model in t.Models)
		{
			foreach (string item in Resolve(gameRoot, model))
			{
				list.AddRange(Mesh(WorldLookGame.Resource(gameRoot, item)));
			}
		}
		HashSet<string> hashSet = new HashSet<string>(from p in list
			where p.Sheet != null
			select p.Sheet, StringComparer.OrdinalIgnoreCase);
		List<WorldSheetInfo> list2 = new List<WorldSheetInfo>();
		Dictionary<string, List<(WorldResource Res, WorldSheet Sheet)>> own = SheetsOf(gameRoot, t);
		foreach (var (text2, copies) in own.OrderBy((KeyValuePair<string, List<(WorldResource Res, WorldSheet Sheet)>> kv) => kv.Key, StringComparer.Ordinal))
		{
			bool flag = Editable(t, copies);
			if (hashSet.Contains(text2) || flag)
			{
				WorldSheetInfo worldSheetInfo = SheetInfo(text2, copies, flag, maxEdge);
				if ((object)worldSheetInfo != null)
				{
					list2.Add(worldSheetInfo);
				}
			}
		}
		HashSet<string> missing = hashSet.Where((string u) => !own.ContainsKey(u)).ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (string item2 in t.Shared ?? Array.Empty<string>())
		{
			if (missing.Count == 0)
			{
				break;
			}
			foreach (string item3 in Resolve(gameRoot, item2))
			{
				WorldResource worldResource;
				try
				{
					worldResource = WorldLookGame.Resource(gameRoot, item3);
				}
				catch (WorldLookException)
				{
					continue;
				}
				foreach (WorldSheet item4 in from s in WorldLookSheets.Scan(worldResource)
					where missing.Contains(s.Name)
					select s)
				{
					WorldSheetInfo worldSheetInfo2 = SheetInfo(item4.Name, new List<(WorldResource, WorldSheet)> { (worldResource, item4) }, editable: false, maxEdge);
					if ((object)worldSheetInfo2 != null)
					{
						list2.Add(worldSheetInfo2);
						missing.Remove(item4.Name);
					}
				}
			}
		}
		return new WorldModel(t.Kind, t.Id, list, list2, WorldLookGame.Stamp(gameRoot, Files(gameRoot, t)));
	}

	public static bool Editable(WorldLookTarget t, IReadOnlyList<(WorldResource Res, WorldSheet Sheet)> copies)
	{
		if (t.IsEditable(copies[0].Sheet.Name))
		{
			return copies.All(((WorldResource Res, WorldSheet Sheet) c) => c.Sheet.Width >= 16 && c.Sheet.Height >= 16 && WorldLookCodec.CanEncode(c.Sheet.Format));
		}
		return false;
	}

	private static WorldSheetInfo? SheetInfo(string name, IReadOnlyList<(WorldResource Res, WorldSheet Sheet)> copies, bool editable, int maxEdge)
	{
		WorldSheet item = copies[0].Sheet;
		try
		{
			byte[] rgba = WorldLookCodec.DecodeRgba(item.Texture);
			int num = item.Width;
			int num2 = item.Height;
			if (maxEdge > 0 && Math.Max(num, num2) > maxEdge)
			{
				double num3 = (double)maxEdge / (double)Math.Max(num, num2);
				int num4 = Math.Max(1, (int)Math.Round((double)num * num3));
				int num5 = Math.Max(1, (int)Math.Round((double)num2 * num3));
				rgba = WorldLookCodec.Resize(rgba, num, num2, num4, num5);
				num = num4;
				num2 = num5;
			}
			return new WorldSheetInfo(name, item.Width, item.Height, item.Levels, item.Format.ToString(), editable, WorldLookCodec.ToPng(rgba, num, num2), copies.Select(((WorldResource Res, WorldSheet Sheet) c) => c.Res.Path).Distinct().ToList());
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static IEnumerable<DrawableBase> Drawables(WorldResource res)
	{
		string text = Path.GetExtension(res.Name).ToLowerInvariant();
		res.Entry.Name = res.Name;
		byte[] data = (byte[])res.Data.Clone();
		switch (text)
		{
		case ".ydr":
		{
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(data, res.Entry);
			if (ydrFile.Drawable != null)
			{
				yield return ydrFile.Drawable;
			}
			break;
		}
		case ".ydd":
		{
			YddFile yddFile = new YddFile();
			yddFile.Load(data, res.Entry);
			Drawable[] array = yddFile.Drawables ?? Array.Empty<Drawable>();
			foreach (Drawable drawable in array)
			{
				if (drawable != null)
				{
					yield return drawable;
				}
			}
			break;
		}
		case ".yft":
		{
			YftFile yftFile = new YftFile();
			yftFile.Load(data, res.Entry);
			if (yftFile.Fragment?.Drawable != null)
			{
				yield return yftFile.Fragment.Drawable;
			}
			break;
		}
		}
	}

	public static List<WorldPart> Mesh(WorldResource res)
	{
		List<WorldPart> list = new List<WorldPart>();
		int num = 0;
		foreach (DrawableBase item in Drawables(res))
		{
			Bone[] array = item.Skeleton?.Bones?.Items;
			DrawableModel[] array2 = item.DrawableModels?.High ?? Array.Empty<DrawableModel>();
			foreach (DrawableModel drawableModel in array2)
			{
				if (drawableModel?.Geometries == null)
				{
					continue;
				}
				Matrix? xf = null;
				if (drawableModel.HasSkin == 0 && array != null && drawableModel.BoneIndex < array.Length)
				{
					xf = array[drawableModel.BoneIndex].AbsTransform;
				}
				DrawableGeometry[] geometries = drawableModel.Geometries;
				for (int j = 0; j < geometries.Length; j++)
				{
					WorldPart worldPart = Part(geometries[j], xf, $"{Path.GetFileNameWithoutExtension(res.Name)}#{num++}");
					if (worldPart != null)
					{
						list.Add(worldPart);
					}
				}
			}
		}
		return list;
	}

	private static WorldPart? Part(DrawableGeometry g, Matrix? xf, string name)
	{
		VertexData vertexData = g.VertexData;
		ushort[] array = g.IndexBuffer?.Indices;
		if (vertexData?.VertexBytes == null || vertexData.Info == null || array == null || array.Length < 3)
		{
			return null;
		}
		int vertexCount = vertexData.VertexCount;
		int stride = vertexData.VertexStride;
		byte[] vertexBytes = vertexData.VertexBytes;
		VertexDeclaration info = vertexData.Info;
		if (stride <= 0 || (long)vertexCount * (long)stride > vertexBytes.Length)
		{
			return null;
		}
		int num = Off(VertexSemantics.Position);
		int num2 = Off(VertexSemantics.Normal);
		int num3 = Off(VertexSemantics.TexCoord0);
		if (num < 0)
		{
			return null;
		}
		VertexComponentType componentType = info.GetComponentType(0);
		VertexComponentType vertexComponentType = ((num2 >= 0) ? info.GetComponentType(3) : VertexComponentType.Nothing);
		VertexComponentType vertexComponentType2 = ((num3 >= 0) ? info.GetComponentType(6) : VertexComponentType.Nothing);
		float[] array2 = new float[vertexCount * 3];
		bool flag = ((vertexComponentType == VertexComponentType.Half4 || vertexComponentType - 6 <= VertexComponentType.Half2) ? true : false);
		float[] array3 = (flag ? new float[vertexCount * 3] : null);
		float[] array4 = new float[vertexCount * 2];
		for (int i = 0; i < vertexCount; i++)
		{
			int num4 = i * stride;
			Vector3 coordinate = Read3(vertexBytes, num4 + num, componentType);
			if (xf.HasValue)
			{
				Matrix valueOrDefault = xf.GetValueOrDefault();
				coordinate = Vector3.TransformCoordinate(coordinate, valueOrDefault);
			}
			array2[i * 3] = coordinate.X;
			array2[i * 3 + 1] = coordinate.Y;
			array2[i * 3 + 2] = coordinate.Z;
			if (array3 != null)
			{
				Vector3 normal = Read3(vertexBytes, num4 + num2, vertexComponentType);
				if (xf.HasValue)
				{
					Matrix valueOrDefault2 = xf.GetValueOrDefault();
					normal = Vector3.TransformNormal(normal, valueOrDefault2);
				}
				if (normal.LengthSquared() > 1E-08f)
				{
					normal.Normalize();
				}
				array3[i * 3] = normal.X;
				array3[i * 3 + 1] = normal.Y;
				array3[i * 3 + 2] = normal.Z;
			}
			if (num3 >= 0)
			{
				switch (vertexComponentType2)
				{
				case VertexComponentType.Float2:
					array4[i * 2] = BitConverter.ToSingle(vertexBytes, num4 + num3);
					array4[i * 2 + 1] = BitConverter.ToSingle(vertexBytes, num4 + num3 + 4);
					break;
				case VertexComponentType.Half2:
					array4[i * 2] = (float)BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(vertexBytes, num4 + num3));
					array4[i * 2 + 1] = (float)BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(vertexBytes, num4 + num3 + 2));
					break;
				}
			}
		}
		uint[] array5 = new uint[array.Length - array.Length % 3];
		for (int j = 0; j < array5.Length; j++)
		{
			array5[j] = (uint)((array[j] < vertexCount) ? array[j] : 0);
		}
		string sheet = null;
		string alpha = "opaque";
		bool emissive = false;
		ShaderFX shader = g.Shader;
		if (shader != null)
		{
			ShaderParametersBlock parametersList = shader.ParametersList;
			if (parametersList?.Parameters != null && parametersList.Hashes != null)
			{
				for (int k = 0; k < parametersList.Parameters.Length && k < parametersList.Hashes.Length; k++)
				{
					uint num5 = (uint)parametersList.Hashes[k];
					if (parametersList.Parameters[k]?.Data is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name) && (num5 == DiffuseSampler || num5 == TextureSampler))
					{
						sheet = textureBase.Name.ToLowerInvariant();
						break;
					}
				}
			}
			string text = ShaderName(shader.FileName.Hash) ?? ShaderName(shader.Name.Hash) ?? "";
			if (text.Contains("decal") || text.Contains("alpha") || text.Contains("glass"))
			{
				alpha = "blend";
			}
			else if (text.Contains("cutout") || text.Contains("cloth") || text.Contains("fur"))
			{
				alpha = "cutout";
			}
			emissive = text.Contains("emissive");
		}
		return new WorldPart(name, array2, array3, array4, array5, sheet, alpha, emissive);
		int Off(VertexSemantics s)
		{
			if (((info.Flags >> (int)s) & 1) == 0)
			{
				return -1;
			}
			int componentOffset = info.GetComponentOffset((int)s);
			if (componentOffset < 0 || componentOffset >= stride)
			{
				return -1;
			}
			return componentOffset;
		}
	}

	private static Vector3 Read3(byte[] b, int o, VertexComponentType t)
	{
		switch (t)
		{
		case VertexComponentType.Float3:
		case VertexComponentType.Float4:
			return new Vector3(BitConverter.ToSingle(b, o), BitConverter.ToSingle(b, o + 4), BitConverter.ToSingle(b, o + 8));
		case VertexComponentType.Half4:
			return new Vector3((float)BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(b, o)), (float)BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(b, o + 2)), (float)BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(b, o + 4)));
		default:
			return Vector3.Zero;
		}
	}

	private static Dictionary<uint, string> BuildShaders()
	{
		string[] array = new string[93]
		{
			"default", "default_tnt", "default_spec", "normal", "normal_spec", "normal_spec_tnt", "spec", "emissive", "emissivenight", "emissivestrong",
			"emissive_alpha", "emissivenight_alpha", "emissivestrong_alpha", "emissive_additive_alpha", "alpha", "normal_alpha", "normal_spec_alpha", "spec_alpha", "cutout", "normal_cutout",
			"normal_spec_cutout", "decal", "normal_decal", "normal_spec_decal", "spec_decal", "decal_tnt", "decal_dirt", "decal_glue", "decal_emissive_only", "decal_emissivenight_only",
			"glass", "glass_pv", "glass_pv_env", "glass_spec", "glass_normal_spec_reflect", "glass_emissive", "glass_emissivenight", "ped", "ped_alpha", "ped_cloth",
			"ped_cloth_enveff", "ped_decal", "ped_decal_decoration", "ped_default", "ped_default_enveff", "ped_default_mp", "ped_emissive", "ped_enveff", "ped_fur", "ped_hair_cutout_alpha",
			"ped_hair_spiked", "ped_nopeddamagedecals", "ped_wrinkle", "ped_wrinkle_cloth", "ped_wrinkle_cs", "ped_palette", "vehicle_paint1", "vehicle_paint2", "vehicle_paint3", "vehicle_paint4",
			"vehicle_paint5", "vehicle_paint6", "vehicle_paint7", "vehicle_paint8", "vehicle_paint9", "vehicle_basic", "vehicle_generic", "vehicle_decal", "vehicle_decal2", "vehicle_shuts",
			"vehicle_mesh", "vehicle_mesh_enveff", "vehicle_interior", "vehicle_interior2", "vehicle_emissive_opaque", "vehicle_emissive_alpha", "vehicle_lights", "vehicle_lightsemissive", "vehicle_vehglass", "vehicle_vehglass_inner",
			"vehicle_badges", "vehicle_cutout", "vehicle_dash_emissive", "vehicle_dash_emissive_opaque", "vehicle_detail", "vehicle_detail2", "vehicle_tire", "vehicle_track", "vehicle_blurredrotor", "vehicle_blurredrotor_emissive",
			"vehicle_cloth", "vehicle_mesh2_enveff", "vehicle_licenseplate"
		};
		Dictionary<uint, string> dictionary = new Dictionary<uint, string>();
		string[] array2 = array;
		foreach (string text in array2)
		{
			dictionary[JenkHash.GenHash(text)] = text;
			dictionary[JenkHash.GenHash(text + ".sps")] = text;
		}
		return dictionary;
	}

	private static string? ShaderName(uint hash)
	{
		if (!Shaders.TryGetValue(hash, out string value))
		{
			return null;
		}
		return value;
	}
}
