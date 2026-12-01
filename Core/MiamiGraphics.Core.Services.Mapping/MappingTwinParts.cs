using System;
using System.Collections.Generic;
using System.Numerics;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Arena;
using SharpDX;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingTwinParts
{
	private sealed record MeshInfo(string? Tex, int Verts, global::System.Numerics.Vector3 Lo, global::System.Numerics.Vector3 Hi);

	private const float BoxTolerance = 0.05f;

	public static Dictionary<string, List<double[]>>? Mirror(ArenaBase b, Dictionary<string, List<double[]>>? src, Func<string, string?> twin, List<string>? warnings = null)
	{
		if (src == null || src.Count == 0)
		{
			return src;
		}
		Dictionary<string, List<MeshInfo>?> cache = new Dictionary<string, List<MeshInfo>>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, List<double[]>> dictionary = null;
		foreach (KeyValuePair<string, List<double[]>> item in src)
		{
			item.Deconstruct(out var key, out var value);
			string text = key;
			List<double[]> value2 = value;
			int num = text.LastIndexOf('#');
			if (num <= 0)
			{
				continue;
			}
			key = text;
			int num2 = num + 1;
			if (!int.TryParse(key.Substring(num2, key.Length - num2), out var result))
			{
				continue;
			}
			string text2 = text.Substring(0, num);
			string text3 = twin(text2);
			if (text3 == null)
			{
				continue;
			}
			List<MeshInfo> list;
			List<MeshInfo> list2;
			try
			{
				list = Meshes(text2);
				list2 = Meshes(text3);
			}
			catch (Exception ex)
			{
				warnings?.Add($"{text}: двойник {text3} - {ex.Message}");
				continue;
			}
			if (list == null || list2 == null || result < 0 || result >= list.Count)
			{
				continue;
			}
			int num3 = TwinMesh(list[result], result, list2);
			if (num3 < 0)
			{
				warnings?.Add(text + ": у двойника " + text3 + " такой детали нет - в сюжетке останется");
				continue;
			}
			string key2 = text3 + "#" + num3;
			if (dictionary == null)
			{
				dictionary = new Dictionary<string, List<double[]>>(src, StringComparer.OrdinalIgnoreCase);
			}
			if (!dictionary.ContainsKey(key2))
			{
				dictionary[key2] = value2;
			}
		}
		return dictionary ?? src;
		List<MeshInfo>? Meshes(string model)
		{
			if (!cache.TryGetValue(model, out List<MeshInfo> value3))
			{
				value3 = (cache[model] = Describe(b.LoadDrawable(model)));
			}
			return value3;
		}
	}

	private static int TwinMesh(MeshInfo m, int mi, List<MeshInfo> twin)
	{
		if (mi < twin.Count && Same(twin[mi]))
		{
			return mi;
		}
		int num = twin.FindIndex(Same);
		if (num >= 0)
		{
			return num;
		}
		return twin.FindIndex((MeshInfo x) => Box(x) && string.Equals(x.Tex, m.Tex, StringComparison.OrdinalIgnoreCase));
		bool Box(MeshInfo x)
		{
			if (global::System.Numerics.Vector3.Distance(x.Lo, m.Lo) <= 0.05f)
			{
				return global::System.Numerics.Vector3.Distance(x.Hi, m.Hi) <= 0.05f;
			}
			return false;
		}
		bool Same(MeshInfo x)
		{
			if (x.Verts == m.Verts)
			{
				return Box(x);
			}
			return false;
		}
	}

	private static List<MeshInfo>? Describe(DrawableBase? dr)
	{
		if (dr == null)
		{
			return null;
		}
		ShaderFX[] array = dr.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		List<MeshInfo> list = new List<MeshInfo>();
		foreach (DrawableGeometry item in ArenaBuilder.SceneGeometries(dr))
		{
			VertexData vertexData = item.VertexData;
			global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(float.MaxValue);
			global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(float.MinValue);
			for (int i = 0; i < vertexData.VertexCount; i++)
			{
				SharpDX.Vector3 vector3 = vertexData.GetVector3(i, 0);
				global::System.Numerics.Vector3 value = new global::System.Numerics.Vector3(vector3.X, vector3.Y, vector3.Z);
				vector = global::System.Numerics.Vector3.Min(vector, value);
				vector2 = global::System.Numerics.Vector3.Max(vector2, value);
			}
			ShaderFX sh = ((item.ShaderID < array.Length) ? array[item.ShaderID] : null);
			list.Add(new MeshInfo(ArenaSceneExporter.ShaderParams(sh).Tex("DiffuseSampler"), vertexData.VertexCount, vector, vector2));
		}
		return list;
	}
}
