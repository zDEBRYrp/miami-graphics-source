using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using SharpGLTF.Memory;
using SharpGLTF.Schema2;
using SharpGLTF.Validation;

namespace MiamiGraphics.Core.Services.Arena;

public static class PlaceBaseV4Repack
{
	public sealed class Result
	{
		public int Archetypes;

		public int Packed;

		public int KeptGlb;

		public int MissingGlb;

		public int Meshes;

		public int MeshesEmpty;

		public int Textures;

		public int TexMissing;

		public long GeoBytes;

		public long TexBytes;

		public long V3GeoBytes;

		public long V3TexBytes;

		public int GeoPacks;

		public int TexPacks;
	}

	public static PlaceBaseV4.Settings NetworkSettings => new PlaceBaseV4.Settings
	{
		GeoPackMaxBytes = 4194304L,
		TexPackMaxBytes = 4194304L
	};

	public static Result Repack(string v3Dir, string outDir, PlaceBaseV4.Settings? settings = null, Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		PlaceBaseV4.Settings settings2 = settings ?? NetworkSettings;
		Result result = new Result();
		JsonObject jsonObject = JsonNode.Parse(File.ReadAllText(Path.Combine(v3Dir, "scene.json"))).AsObject();
		JsonNode? jsonNode = jsonObject["format"];
		if (jsonNode != null && jsonNode.GetValue<int>() == 4)
		{
			throw new InvalidOperationException("основа уже v4: " + v3Dir);
		}
		Directory.CreateDirectory(Path.Combine(outDir, "geo"));
		Directory.CreateDirectory(Path.Combine(outDir, "tex"));
		PlaceBaseV4.Writer writer = new PlaceBaseV4.Writer(outDir, settings2, log);
		Dictionary<string, HashSet<string>> zones = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
		foreach (JsonNode item9 in jsonObject["entities"].AsArray())
		{
			string value = item9["a"].GetValue<string>();
			string text = item9["mlo"]?.GetValue<string>();
			JsonNode? jsonNode2 = item9["street"];
			string item;
			if (jsonNode2 != null && jsonNode2.GetValue<bool>())
			{
				item = "street";
			}
			else
			{
				item = (string.IsNullOrEmpty(text) ? "exterior" : text);
			}
			if (!zones.TryGetValue(value, out HashSet<string> value2))
			{
				value2 = (zones[value] = new HashSet<string>(StringComparer.Ordinal));
			}
			value2.Add(item);
		}
		List<string> zoneOrder = ((jsonObject["mlos"] as JsonArray) ?? new JsonArray()).Select((JsonNode m) => m?["name"]?.GetValue<string>()).OfType<string>().Concat(new string[3] { "exterior", "street", "shared" })
			.ToList();
		JsonObject source = jsonObject["archetypes"].AsObject();
		JsonObject source2 = jsonObject["textures"].AsObject();
		List<(JsonObject, int[])> list = new List<(JsonObject, int[])>();
		string key;
		JsonNode value3;
		foreach (KeyValuePair<string, JsonNode> item10 in source.ToList())
		{
			item10.Deconstruct(out key, out value3);
			string text2 = key;
			JsonObject jsonObject2 = value3.AsObject();
			result.Archetypes++;
			string text3 = Path.Combine(v3Dir, "geo", text2 + ".glb");
			JsonNode jsonNode3 = jsonObject2["anim"];
			bool flag = jsonNode3 != null && jsonNode3.GetValueKind() != JsonValueKind.Null;
			if (!File.Exists(text3))
			{
				result.MissingGlb++;
				jsonObject2["pk"] = null;
				continue;
			}
			result.V3GeoBytes += new FileInfo(text3).Length;
			if (flag)
			{
				KeepGlb(text3, outDir, text2);
				result.KeptGlb++;
				jsonObject2["pk"] = null;
				continue;
			}
			JsonArray jsonArray = jsonObject2["meshes"].AsArray();
			ModelRoot modelRoot;
			try
			{
				modelRoot = ModelRoot.Load(text3, new ReadSettings
				{
					Validation = ValidationMode.Skip
				});
			}
			catch (Exception ex)
			{
				log($"repack: {text2}.glb не прочитан ({ex.Message}) - остаётся файлом");
				KeepGlb(text3, outDir, text2);
				result.KeptGlb++;
				jsonObject2["pk"] = null;
				continue;
			}
			Dictionary<string, Mesh> dictionary = new Dictionary<string, Mesh>(StringComparer.Ordinal);
			foreach (Mesh logicalMesh in modelRoot.LogicalMeshes)
			{
				if (logicalMesh.Name != null)
				{
					dictionary.TryAdd(logicalMesh.Name, logicalMesh);
				}
			}
			if (modelRoot.LogicalSkins.Count > 0)
			{
				KeepGlb(text3, outDir, text2);
				result.KeptGlb++;
				jsonObject2["pk"] = null;
				continue;
			}
			writer.BeginArchetype();
			for (int num = 0; num < jsonArray.Count; num++)
			{
				JsonNode jsonNode4 = jsonArray[num]?["terr"];
				bool terrain = jsonNode4 != null && jsonNode4.GetValueKind() == JsonValueKind.Object;
				PlaceBaseV4.MeshData meshData = (dictionary.TryGetValue("m" + num, out var value4) ? FromGlb(value4, terrain) : null);
				if (meshData == null)
				{
					meshData = new PlaceBaseV4.MeshData
					{
						Terrain = terrain
					};
				}
				if (meshData.VertexCount == 0)
				{
					result.MeshesEmpty++;
				}
				writer.AddMeshData(meshData);
				result.Meshes++;
			}
			int[] item2 = writer.EndArchetype(text2);
			list.Add((jsonObject2, item2));
			result.Packed++;
			foreach (JsonNode item11 in jsonArray)
			{
				JsonNode[] first = new JsonNode[2]
				{
					item11?["key"],
					item11?["palKey"]
				};
				JsonArray obj = item11?["terr"]?["l"] as JsonArray;
				foreach (JsonNode item12 in first.Concat(((obj != null) ? obj.ToArray() : null) ?? Array.Empty<JsonNode>()).Append(item11?["terr"]?["m"]))
				{
					if (item12 is JsonValue jsonValue && jsonValue.TryGetValue<string>(out string value5))
					{
						writer.UseTexture(value5, text2);
					}
				}
			}
		}
		List<(JsonObject, long[], string)> list2 = new List<(JsonObject, long[], string)>();
		foreach (KeyValuePair<string, JsonNode> item13 in source2.ToList())
		{
			item13.Deconstruct(out key, out value3);
			string key2 = key;
			JsonObject jsonObject3 = value3.AsObject();
			string text4 = jsonObject3["file"]?.GetValue<string>();
			if (string.IsNullOrEmpty(text4))
			{
				continue;
			}
			string text5 = Path.Combine(v3Dir, text4.Replace('/', Path.DirectorySeparatorChar));
			if (!File.Exists(text5))
			{
				result.TexMissing++;
				continue;
			}
			byte[] array = File.ReadAllBytes(text5);
			result.V3TexBytes += array.Length;
			string text6 = Path.GetExtension(text4).ToLowerInvariant();
			byte b = (byte)((text6 == ".png") ? 2 : ((text6 == ".webp") ? 3 : 0));
			if (b == 0)
			{
				KeepFile(text5, outDir, text4);
				continue;
			}
			int num2 = jsonObject3["pw"]?.GetValue<int>() ?? jsonObject3["w"]?.GetValue<int>() ?? 0;
			int num3 = jsonObject3["ph"]?.GetValue<int>() ?? jsonObject3["h"]?.GetValue<int>() ?? 0;
			long[] item3 = writer.AddRawTexture(key2, b, array, (long)num2 * (long)num3 * 4 * 4 / 3);
			list2.Add((jsonObject3, item3, (b == 2) ? "png" : "webp"));
			result.Textures++;
		}
		JsonNode value6 = JsonSerializer.SerializeToNode(writer.Finish(ZoneOf, zoneOrder));
		foreach (var item14 in list)
		{
			JsonObject item4 = item14.Item1;
			int[] item5 = item14.Item2;
			item4["pk"] = new JsonArray(new JsonNode[2]
			{
				item5[0],
				item5[1]
			});
			item4["glb"] = null;
		}
		foreach (var item15 in list2)
		{
			JsonObject item6 = item15.Item1;
			long[] item7 = item15.Item2;
			string item8 = item15.Item3;
			item6["was"] = item6["file"]?.GetValue<string>();
			item6["file"] = null;
			item6["k"] = item8;
			item6["p"] = new JsonArray(new JsonNode[3]
			{
				item7[0],
				item7[1],
				item7[2]
			});
			item6["dds"] = null;
			item6["fb"] = null;
		}
		JsonObject jsonObject4 = new JsonObject();
		foreach (KeyValuePair<string, JsonNode> item16 in jsonObject.ToList())
		{
			item16.Deconstruct(out key, out value3);
			string text7 = key;
			JsonNode value7 = value3;
			jsonObject.Remove(text7);
			if (text7 == "ex")
			{
				jsonObject4["format"] = 4;
			}
			jsonObject4[text7] = value7;
			if (text7 == "source")
			{
				jsonObject4["v4"] = new JsonObject
				{
					["posBits"] = settings2.PosBits,
					["meshopt"] = settings2.Meshopt,
					["repack"] = true
				};
				jsonObject4["packs"] = value6;
			}
		}
		if (jsonObject4["format"] == null)
		{
			jsonObject4["format"] = 4;
		}
		if (jsonObject4["packs"] == null)
		{
			jsonObject4["v4"] = new JsonObject
			{
				["posBits"] = settings2.PosBits,
				["meshopt"] = settings2.Meshopt,
				["repack"] = true
			};
			jsonObject4["packs"] = value6;
		}
		File.WriteAllText(Path.Combine(outDir, "scene.json"), jsonObject4.ToJsonString());
		string text8 = Path.Combine(v3Dir, "extras.json");
		if (File.Exists(text8))
		{
			File.Copy(text8, Path.Combine(outDir, "extras.json"), overwrite: true);
		}
		result.GeoBytes = writer.Stats.GeoBytes;
		result.TexBytes = writer.Stats.TexBytes;
		result.GeoPacks = writer.Stats.GeoPacks;
		result.TexPacks = writer.Stats.TexPacks;
		log($"repack: архетипов {result.Archetypes} (в пачках {result.Packed}, GLB как есть {result.KeptGlb}, без GLB {result.MissingGlb}), мешей {result.Meshes} (пустых {result.MeshesEmpty}); геометрия {(double)result.V3GeoBytes / 1048576.0:F1} -> {(double)result.GeoBytes / 1048576.0:F1} МБ ({result.GeoPacks} пачек), текстуры {result.Textures} {(double)result.V3TexBytes / 1048576.0:F1} -> {(double)result.TexBytes / 1048576.0:F1} МБ ({result.TexPacks} пачек), нет файла {result.TexMissing}");
		return result;
		string ZoneOf(string arch)
		{
			if (!zones.TryGetValue(arch, out HashSet<string> value8) || value8.Count != 1)
			{
				return "shared";
			}
			return value8.First();
		}
	}

	private static void KeepGlb(string glb, string outDir, string name)
	{
		File.Copy(glb, Path.Combine(outDir, "geo", name + ".glb"), overwrite: true);
	}

	private static void KeepFile(string src, string outDir, string rel)
	{
		string text = Path.Combine(outDir, rel.Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(text));
		File.Copy(src, text, overwrite: true);
	}

	private static PlaceBaseV4.MeshData? FromGlb(Mesh mesh, bool terrain)
	{
		MeshPrimitive meshPrimitive = mesh.Primitives.FirstOrDefault();
		if (meshPrimitive == null)
		{
			return null;
		}
		Accessor vertexAccessor = meshPrimitive.GetVertexAccessor("POSITION");
		if (vertexAccessor == null)
		{
			return null;
		}
		IAccessorArray<Vector3> accessorArray = vertexAccessor.AsVector3Array();
		int count = accessorArray.Count;
		IAccessorArray<Vector3> accessorArray2 = meshPrimitive.GetVertexAccessor("NORMAL")?.AsVector3Array();
		IAccessorArray<Vector4> accessorArray3 = meshPrimitive.GetVertexAccessor("COLOR_0")?.AsColorArray();
		IAccessorArray<Vector2> accessorArray4 = meshPrimitive.GetVertexAccessor("TEXCOORD_0")?.AsVector2Array();
		IAccessorArray<Vector2> accessorArray5 = (terrain ? meshPrimitive.GetVertexAccessor("TEXCOORD_1") : null)?.AsVector2Array();
		PlaceBaseV4.MeshData meshData = new PlaceBaseV4.MeshData
		{
			VertexCount = count,
			Pos = new float[count * 3],
			Nrm = new float[count * 3],
			Col = new byte[count * 4],
			Uv0 = new float[count * 2],
			Uv1 = (terrain ? new float[count * 2] : null),
			Terrain = terrain
		};
		for (int i = 0; i < count; i++)
		{
			Vector3 vector = accessorArray[i];
			meshData.Pos[i * 3] = vector.X;
			meshData.Pos[i * 3 + 1] = vector.Y;
			meshData.Pos[i * 3 + 2] = vector.Z;
			Vector3 vector2 = accessorArray2?[i] ?? Vector3.UnitZ;
			meshData.Nrm[i * 3] = vector2.X;
			meshData.Nrm[i * 3 + 1] = vector2.Y;
			meshData.Nrm[i * 3 + 2] = vector2.Z;
			Vector4 vector3 = accessorArray3?[i] ?? Vector4.One;
			meshData.Col[i * 4] = U8(vector3.X);
			meshData.Col[i * 4 + 1] = U8(vector3.Y);
			meshData.Col[i * 4 + 2] = U8(vector3.Z);
			meshData.Col[i * 4 + 3] = U8(vector3.W);
			Vector2 vector4 = accessorArray4?[i] ?? Vector2.Zero;
			meshData.Uv0[i * 2] = Finite(vector4.X);
			meshData.Uv0[i * 2 + 1] = Finite(vector4.Y);
			if (meshData.Uv1 != null)
			{
				Vector2 vector5 = accessorArray5?[i] ?? vector4;
				meshData.Uv1[i * 2] = Finite(vector5.X);
				meshData.Uv1[i * 2 + 1] = Finite(vector5.Y);
			}
		}
		meshData.Idx = (from result in meshPrimitive.GetIndices()
			select (int)result).ToArray();
		return meshData;
	}

	private static byte U8(float f)
	{
		return (byte)Math.Clamp((int)MathF.Round(f * 255f), 0, 255);
	}

	private static float Finite(float f)
	{
		if (!float.IsFinite(f))
		{
			return 0f;
		}
		return f;
	}
}
