using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Xml;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.Services.Armor;
using MiamiGraphics.Core.Services.Vegetation.Dlc;
using SharpDX;

namespace MiamiGraphics.Core.Services.Climbs;

public static class ClimbLookBuilder
{
	public sealed record Result(byte[] Rpf, IReadOnlyList<string> Files, IReadOnlyList<string> Notes, int FrontCopies, int RemovedPlaces, IReadOnlyDictionary<string, int> RemovedBySet);

	public sealed record Face(global::System.Numerics.Vector3 Normal, global::System.Numerics.Vector3 Min, global::System.Numerics.Vector3 Max, bool Standing);

	private struct Vert
	{
		public global::System.Numerics.Vector3 P;

		public global::System.Numerics.Vector3 N;

		public string Colour;

		public float U;

		public float V;

		public string Line => string.Join("   ", $"{F(P.X)} {F(P.Y)} {F(P.Z)}", $"{F(N.X)} {F(N.Y)} {F(N.Z)}", Colour, F(U) + " " + F(V));

		private static string F(float f)
		{
			return f.ToString("R", Inv);
		}
	}

	private sealed record PlacesResult(byte[] Bytes, List<int> FrontModels, Dictionary<int, string> ModelOf, int FrontCopies, int Removed);

	private sealed record WorldPlate(global::System.Numerics.Vector3 Centre, global::System.Numerics.Vector3 Normal, global::System.Numerics.Vector3 Right, global::System.Numerics.Vector3 Up, float HalfW, float HalfH);

	public const string FrontSuffix = "_mgf";

	private const int MaxSide = 1024;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public static Dictionary<string, byte[]> ReadTemplates(string climbsPackPath)
	{
		List<string> internalPaths = ClimbSlots.All.Select((ClimbSlots.Slot s) => s.Model + ".ydr").ToList();
		Dictionary<string, byte[]> dictionary = PatchCustomizationSupport.ExtractManyFromArchive(climbsPackPath, internalPaths);
		Dictionary<string, byte[]> dictionary2 = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (ClimbSlots.Slot item in ClimbSlots.All)
		{
			if (dictionary.TryGetValue(item.Model + ".ydr", out var value))
			{
				dictionary2[item.Model] = value;
			}
		}
		return dictionary2;
	}

	public static Result Build(ClimbLookSpec spec, IReadOnlyDictionary<string, byte[]> templates, IReadOnlyList<ClimbSetDetector.FoundSet> sets, IReadOnlySet<string> knownYmaps)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		List<ClimbSetDetector.FoundSet> list2 = sets.Where((ClimbSetDetector.FoundSet s) => s.Profile != null).ToList();
		if (list2.Count == 0)
		{
			throw new InvalidOperationException("climbs: no known set");
		}
		List<string> list3 = (from m in list2.SelectMany((ClimbSetDetector.FoundSet s) => s.Models).Distinct(StringComparer.OrdinalIgnoreCase)
			where templates.ContainsKey(m)
			select m).ToList();
		Dictionary<string, ClimbSlotLook> dictionary2 = new Dictionary<string, ClimbSlotLook>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, Face> dictionary3 = new Dictionary<string, Face>(StringComparer.OrdinalIgnoreCase);
		foreach (string model in list3)
		{
			ClimbSlots.Slot slot = ClimbSlots.All.First((ClimbSlots.Slot s) => s.Model.Equals(model, StringComparison.OrdinalIgnoreCase));
			ClimbSlotLook climbSlotLook = (spec.Slots.TryGetValue(slot.Id, out ClimbSlotLook value) ? value : new ClimbSlotLook());
			dictionary2[model] = climbSlotLook;
			var (value2, value3) = BuildModel(templates[model], model, climbSlotLook, frontOnly: false);
			dictionary3[model] = value3;
			dictionary[model + ".ydr"] = value2;
		}
		int num = 0;
		int num2 = 0;
		Dictionary<string, int> dictionary4 = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		bool flag = spec.FixOverlaps || spec.LodDistance > 0 || spec.HiddenPlaces.Count > 0;
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (ClimbSetDetector.FoundSet item3 in list2)
		{
			(string Ytyp, string Ymap) value4 = ClimbProfiles.Files(item3.Profile).Value;
			string item = value4.Ytyp;
			string item2 = value4.Ymap;
			string ymapSha = item3.YmapSha;
			bool flag2 = ymapSha != null && knownYmaps.Contains(ymapSha);
			byte[] array = null;
			if (flag & flag2)
			{
				PlacesResult r = EditPlaces(item3.Ymap, item2, spec, dictionary2, dictionary3);
				array = r.Bytes;
				num += r.FrontCopies;
				num2 += r.Removed;
				dictionary4[item3.RelPath] = r.Removed;
				foreach (string item4 in r.FrontModels.Select((int i) => r.ModelOf[i]))
				{
					hashSet.Add(item4);
				}
			}
			else if (flag)
			{
				list.Add("places-unknown:" + item3.RelPath);
			}
			byte[] array2 = EditTypes(item3.Ytyp, item, dictionary2, (array == null) ? new HashSet<string>() : hashSet);
			if (array2 != null)
			{
				dictionary[item] = array2;
			}
			if (array != null)
			{
				dictionary[item2] = array;
			}
		}
		foreach (string item5 in hashSet)
		{
			dictionary[item5 + "_mgf.ydr"] = BuildModel(templates[item5], item5 + "_mgf", dictionary2[item5], frontOnly: true).Ydr;
		}
		List<Rpf7Entry> entries = (from f in dictionary.OrderBy((KeyValuePair<string, byte[]> f) => f.Key, StringComparer.OrdinalIgnoreCase)
			select Rpf7Entry.FromBytes(f.Key, f.Value)).ToList();
		string text = Path.Combine(Path.GetTempPath(), "mg_climbs_look_" + Guid.NewGuid().ToString("N") + ".rpf");
		try
		{
			Rpf7Writer.Write(text, entries, null, default, shareIdentical: true);
			return new Result(File.ReadAllBytes(text), dictionary.Keys.OrderBy((string k) => k).ToList(), list, num, num2, dictionary4);
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
	}

	public static (byte[] Ydr, Face Face) BuildModel(byte[] template, string name, ClimbSlotLook look, bool frontOnly)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_climb_ydr_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(template);
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			XmlElement xmlElement = xmlDocument.DocumentElement ?? throw new InvalidDataException("climbs: empty ydr");
			SetText(xmlElement, "Name", name);
			XmlElement xmlElement2 = (xmlElement.SelectSingleNode("DrawableModelsHigh/Item/Geometries/Item") as XmlElement) ?? throw new InvalidDataException("climbs: no geometry");
			XmlElement xmlElement3 = (xmlElement2.SelectSingleNode("VertexBuffer/Data") as XmlElement) ?? throw new InvalidDataException("climbs: no vertices");
			XmlElement xmlElement4 = (xmlElement2.SelectSingleNode("IndexBuffer/Data") as XmlElement) ?? throw new InvalidDataException("climbs: no indices");
			List<Vert> list = ParseVerts(xmlElement3.InnerText);
			List<int> list2 = xmlElement4.InnerText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
			Face face = ReadableFace(list);
			float num = (float)Math.Clamp(look.Scale, 50, 200) / 100f;
			bool[] array = list.Select((Vert vert) => global::System.Numerics.Vector3.Dot(vert.N, face.Normal) < -0.5f).ToArray();
			for (int num2 = 0; num2 < list.Count; num2++)
			{
				Vert value = list[num2];
				value.P *= num;
				if (array[num2] && look.Back == ClimbBack.Readable && !look.Hidden)
				{
					value.U = 1f - value.U;
				}
				list[num2] = value;
			}
			if (frontOnly || look.Back == ClimbBack.None)
			{
				List<int> list3 = new List<int>();
				for (int num3 = 0; num3 + 2 < list2.Count; num3 += 3)
				{
					if (!array[list2[num3]] || !array[list2[num3 + 1]] || !array[list2[num3 + 2]])
					{
						list3.AddRange(list2.Skip(num3).Take(3));
					}
				}
				list2 = list3;
			}
			xmlElement3.InnerText = "\n" + string.Join("\n", list.Select((Vert vert) => vert.Line)) + "\n";
			xmlElement4.InnerText = string.Join(" ", list2);
			global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(list.Min((Vert vert) => vert.P.X), list.Min((Vert vert) => vert.P.Y), list.Min((Vert vert) => vert.P.Z));
			global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(list.Max((Vert vert) => vert.P.X), list.Max((Vert vert) => vert.P.Y), list.Max((Vert vert) => vert.P.Z));
			SetVec(xmlElement2, "BoundingBoxMin", vector, w: true);
			SetVec(xmlElement2, "BoundingBoxMax", vector2, w: true);
			SetVec(xmlElement, "BoundingBoxMin", vector);
			SetVec(xmlElement, "BoundingBoxMax", vector2);
			global::System.Numerics.Vector3 v = (vector + vector2) / 2f;
			SetVec(xmlElement, "BoundingSphereCenter", v);
			SetValue(xmlElement, "BoundingSphereRadius", ((vector2 - vector).Length() / 2f).ToString("R", Inv));
			XmlElement xmlElement5 = (xmlElement.SelectSingleNode("ShaderGroup/TextureDictionary/Item") as XmlElement) ?? throw new InvalidDataException("climbs: no texture");
			string innerText = xmlElement5.SelectSingleNode("Name").InnerText;
			byte[] array2 = (look.Hidden ? TransparentPng() : look.Png);
			if (array2 != null)
			{
				var (bgra, num4, num5) = TextureCodec.PngToBgra(array2);
				if (num4 > 1024 || num5 > 1024 || num4 % 4 != 0 || num5 % 4 != 0)
				{
					throw new InvalidDataException($"climbs: texture {num4}x{num5}");
				}
				Texture texture = PedTextureEncoder.Encode(bgra, num4, num5, innerText, PedTextureFormat.Bc3);
				File.WriteAllBytes(Path.Combine(text, innerText + ".dds"), DDSIO.GetDDSFile(texture));
				SetValue(xmlElement5, "Width", num4.ToString(Inv));
				SetValue(xmlElement5, "Height", num5.ToString(Inv));
				SetValue(xmlElement5, "MipLevels", texture.Levels.ToString(Inv));
				SetText(xmlElement5, "Format", "D3DFMT_DXT5");
				SetText(xmlElement5, "FileName", innerText + ".dds");
			}
			XmlElement xmlElement6 = (xmlElement.SelectSingleNode("ShaderGroup/Shaders/Item") as XmlElement) ?? throw new InvalidDataException("climbs: no shader");
			XmlElement xmlElement7 = (xmlElement6.SelectSingleNode("Parameters") as XmlElement) ?? throw new InvalidDataException("climbs: no params");
			bool flag = array2 != null;
			double x = (look.Hidden ? 0.0 : Math.Clamp(look.Emissive, 0.5, 16.0));
			if (flag || look.Glow != ClimbGlow.Always)
			{
				var (value2, value3) = look.Glow switch
				{
					ClimbGlow.Night => ("emissivenight", "emissivenight_alpha.sps"), 
					ClimbGlow.None => ("default", "alpha.sps"), 
					_ => ("emissive", "emissive_alpha.sps"), 
				};
				SetText(xmlElement6, "Name", value2);
				SetText(xmlElement6, "FileName", value3);
				SetValue(xmlElement6, "RenderBucket", "1");
				xmlElement7.RemoveAll();
				Param(xmlDocument, xmlElement7, "DiffuseSampler", "Texture").AppendChild(xmlDocument.CreateElement("Name")).InnerText = innerText;
				VecParam(xmlDocument, xmlElement7, "matMaterialColorScale", 1.0, 0.0, 0.0, 1.0);
				VecParam(xmlDocument, xmlElement7, "HardAlphaBlend", 1.0, 0.0, 0.0, 0.0);
				VecParam(xmlDocument, xmlElement7, "useTessellation", 0.0, 0.0, 0.0, 0.0);
				if (look.Glow != ClimbGlow.None)
				{
					VecParam(xmlDocument, xmlElement7, "emissiveMultiplier", x, 0.0, 0.0, 0.0);
				}
				VecParam(xmlDocument, xmlElement7, "globalAnimUV1", 0.0, 1.0, 0.0, 0.0);
				VecParam(xmlDocument, xmlElement7, "globalAnimUV0", 1.0, 0.0, 0.0, 0.0);
			}
			else if (xmlElement7.SelectSingleNode("Item[@name='emissiveMultiplier']") is XmlElement xmlElement8)
			{
				xmlElement8.SetAttribute("x", x.ToString("R", Inv));
			}
			byte[] item = (XmlYdr.GetYdr(xmlDocument, text) ?? throw new InvalidDataException("climbs: ydr import failed")).Save();
			Face item2 = new Face(face.Normal, vector, vector2, face.Standing);
			return (Ydr: item, Face: item2);
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static List<Vert> ParseVerts(string text)
	{
		List<Vert> list = new List<Vert>();
		string[] array = text.Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].Trim();
			string[] p;
			if (text2.Length != 0)
			{
				p = text2.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
				if (p.Length != 12)
				{
					throw new InvalidDataException("climbs: vertex layout " + p.Length);
				}
				list.Add(new Vert
				{
					P = new global::System.Numerics.Vector3(f(0), f(1), f(2)),
					N = new global::System.Numerics.Vector3(f(3), f(4), f(5)),
					Colour = $"{p[6]} {p[7]} {p[8]} {p[9]}",
					U = f(10),
					V = f(11)
				});
			}
			float f(int num)
			{
				return float.Parse(p[num], Inv);
			}
		}
		return list;
	}

	public static Face ReadableFace(IReadOnlyList<(global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U)> verts)
	{
		List<IGrouping<(float, float, float), (global::System.Numerics.Vector3, global::System.Numerics.Vector3, float)>> list = (from v in verts
			group v by (MathF.Round(v.N.X), MathF.Round(v.N.Y), MathF.Round(v.N.Z))).ToList();
		bool standing = list.Any((IGrouping<(float, float, float), (global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U)> g) => MathF.Abs(g.Key.Item2) > 0.5f);
		foreach (IGrouping<(float, float, float), (global::System.Numerics.Vector3, global::System.Numerics.Vector3, float)> item in list)
		{
			global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Normalize(new global::System.Numerics.Vector3(item.Key.Item1, item.Key.Item2, item.Key.Item3));
			global::System.Numerics.Vector3 vector2 = ((MathF.Abs(vector.Z) > 0.5f) ? global::System.Numerics.Vector3.UnitY : global::System.Numerics.Vector3.UnitZ);
			global::System.Numerics.Vector3 right = global::System.Numerics.Vector3.Cross(-vector, vector2);
			List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, float)> source = item.ToList();
			(global::System.Numerics.Vector3, global::System.Numerics.Vector3, float) tuple = source.OrderBy(((global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U) v) => global::System.Numerics.Vector3.Dot(v.P, right)).First();
			if (source.OrderBy(((global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U) v) => global::System.Numerics.Vector3.Dot(v.P, right)).Last().Item3 > tuple.Item3 + 0.0001f)
			{
				global::System.Numerics.Vector3 min = new global::System.Numerics.Vector3(verts.Min(((global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U) v) => v.P.X), verts.Min(((global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U) v) => v.P.Y), verts.Min(((global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U) v) => v.P.Z));
				global::System.Numerics.Vector3 max = new global::System.Numerics.Vector3(verts.Max(((global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U) v) => v.P.X), verts.Max(((global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U) v) => v.P.Y), verts.Max(((global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U) v) => v.P.Z));
				return new Face(vector, min, max, standing);
			}
		}
		(float, float, float) key = list[0].Key;
		global::System.Numerics.Vector3 min2 = new global::System.Numerics.Vector3(verts.Min(((global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U) v) => v.P.X), verts.Min(((global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U) v) => v.P.Y), verts.Min(((global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U) v) => v.P.Z));
		global::System.Numerics.Vector3 max2 = new global::System.Numerics.Vector3(verts.Max(((global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U) v) => v.P.X), verts.Max(((global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U) v) => v.P.Y), verts.Max(((global::System.Numerics.Vector3 P, global::System.Numerics.Vector3 N, float U) v) => v.P.Z));
		return new Face(global::System.Numerics.Vector3.Normalize(new global::System.Numerics.Vector3(key.Item1, key.Item2, key.Item3)), min2, max2, standing);
	}

	private static Face ReadableFace(List<Vert> verts)
	{
		return ReadableFace(verts.Select((Vert v) => (P: v.P, N: v.N, U: v.U)).ToList());
	}

	public static Face FaceOf(byte[] template)
	{
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(template);
		VertexData vertexData = (ydrFile.Drawable?.DrawableModels?.High?.FirstOrDefault()?.Geometries?.FirstOrDefault() ?? throw new InvalidDataException("climbs: no geometry")).VertexData;
		List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, float)> list = new List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, float)>();
		for (int i = 0; i < vertexData.VertexCount; i++)
		{
			SharpDX.Vector3 vector = vertexData.GetVector3(i, 0);
			SharpDX.Vector3 vector2 = vertexData.GetVector3(i, 3);
			SharpDX.Vector2 vector3 = vertexData.GetVector2(i, 6);
			list.Add((new global::System.Numerics.Vector3(vector.X, vector.Y, vector.Z), new global::System.Numerics.Vector3(vector2.X, vector2.Y, vector2.Z), vector3.X));
		}
		return ReadableFace(list);
	}

	private static byte[] TransparentPng()
	{
		return TextureCodec.BgraToPng(new byte[64], 4, 4);
	}

	private static byte[]? EditTypes(byte[] ytypBytes, string name, IReadOnlyDictionary<string, ClimbSlotLook> looks, ISet<string> frontModels)
	{
		if (!looks.Values.Any((ClimbSlotLook l) => l.Scale > 100) && frontModels.Count == 0)
		{
			return null;
		}
		YtypFile ytypFile = new YtypFile();
		ytypFile.Load(ytypBytes);
		ytypFile.Name = name;
		Dictionary<uint, string> dictionary = ClimbSlots.All.ToDictionary((ClimbSlots.Slot s) => JenkHash.GenHash(s.Model), (ClimbSlots.Slot s) => s.Model);
		Archetype[] array = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
		foreach (Archetype archetype in array)
		{
			if (dictionary.TryGetValue(archetype._BaseArchetypeDef.name.Hash, out var value) && looks.TryGetValue(value, out ClimbSlotLook value2) && value2.Scale > 100)
			{
				float num2 = (float)value2.Scale / 100f;
				ref CBaseArchetypeDef baseArchetypeDef = ref archetype._BaseArchetypeDef;
				baseArchetypeDef.bbMin *= num2;
				baseArchetypeDef.bbMax *= num2;
				baseArchetypeDef.bsCentre *= num2;
				baseArchetypeDef.bsRadius *= num2;
				archetype.Init(ytypFile, ref baseArchetypeDef);
			}
		}
		foreach (string m in frontModels)
		{
			Archetype archetype2 = (ytypFile.AllArchetypes ?? Array.Empty<Archetype>()).FirstOrDefault((Archetype a) => a._BaseArchetypeDef.name.Hash == JenkHash.GenHash(m));
			if (archetype2 != null)
			{
				Archetype archetype3 = new Archetype();
				CBaseArchetypeDef arch = archetype2._BaseArchetypeDef;
				arch.name = JenkHash.GenHash(m + "_mgf");
				arch.assetName = arch.name;
				archetype3.Init(ytypFile, ref arch);
				ytypFile.AddArchetype(archetype3);
			}
		}
		return ytypFile.Save();
	}

	private static PlacesResult EditPlaces(byte[] ymapBytes, string name, ClimbLookSpec spec, IReadOnlyDictionary<string, ClimbSlotLook> looks, IReadOnlyDictionary<string, Face> faces)
	{
		YmapFile ymapFile = new YmapFile();
		ymapFile.Load(ymapBytes);
		ymapFile.Name = name;
		List<YmapEntityDef> ents = ymapFile.AllEntities?.ToList() ?? new List<YmapEntityDef>();
		Dictionary<int, string> dictionary = new Dictionary<int, string>();
		Dictionary<uint, string> dictionary2 = ClimbSlots.All.ToDictionary((ClimbSlots.Slot s) => JenkHash.GenHash(s.Model), (ClimbSlots.Slot s) => s.Model);
		for (int num = 0; num < ents.Count; num++)
		{
			if (dictionary2.TryGetValue(ents[num]._CEntityDef.archetypeName.Hash, out var value))
			{
				dictionary[num] = value;
			}
		}
		HashSet<int> hashSet = new HashSet<int>(spec.HiddenPlaces.Where((int i) => i >= 0 && i < ents.Count));
		HashSet<int> hashSet2 = new HashSet<int>();
		if (spec.FixOverlaps)
		{
			List<(int, WorldPlate)> list = (from kv in dictionary
				where faces.ContainsKey(kv.Value)
				select (i: kv.Key, p: Plate(ents[kv.Key], faces[kv.Value]))).ToList();
			for (int num2 = 0; num2 < list.Count; num2++)
			{
				for (int num3 = num2 + 1; num3 < list.Count; num3++)
				{
					var (num4, worldPlate) = list[num2];
					var (num5, worldPlate2) = list[num3];
					if (global::System.Numerics.Vector3.Distance(worldPlate.Centre, worldPlate2.Centre) > 1.5f)
					{
						continue;
					}
					if (dictionary[num4] == dictionary[num5] && global::System.Numerics.Vector3.Distance(worldPlate.Centre, worldPlate2.Centre) < 0.02f && MathF.Abs(global::System.Numerics.Quaternion.Dot(ents[num4].Orientation.ToNumerics(), ents[num5].Orientation.ToNumerics())) > 0.999f)
					{
						hashSet.Add(num5);
					}
					else if (global::System.Numerics.Vector3.Dot(worldPlate.Normal, worldPlate2.Normal) < -0.7f && MathF.Abs(global::System.Numerics.Vector3.Dot(worldPlate2.Centre - worldPlate.Centre, worldPlate.Normal)) < 0.3f && Overlap(worldPlate, worldPlate2) > 0.001f)
					{
						if (faces[dictionary[num4]].Standing)
						{
							hashSet2.Add(num4);
						}
						if (faces[dictionary[num5]].Standing)
						{
							hashSet2.Add(num5);
						}
					}
				}
			}
		}
		foreach (int item in hashSet2.ToList())
		{
			if (hashSet.Contains(item))
			{
				hashSet2.Remove(item);
			}
		}
		foreach (int item2 in hashSet2)
		{
			ents[item2]._CEntityDef.archetypeName = JenkHash.GenHash(dictionary[item2] + "_mgf");
		}
		if (spec.LodDistance > 0)
		{
			foreach (int key in dictionary.Keys)
			{
				ents[key]._CEntityDef.lodDist = Math.Clamp(spec.LodDistance, 20, 400);
			}
		}
		foreach (int item3 in hashSet.OrderByDescending((int i) => i))
		{
			ymapFile.RemoveEntity(ents[item3]);
		}
		ymapFile.CalcExtents();
		ymapFile.CalcFlags();
		return new PlacesResult(ymapFile.Save(), hashSet2.ToList(), dictionary, hashSet2.Count, hashSet.Count);
	}

	private static WorldPlate Plate(YmapEntityDef e, Face f)
	{
		global::System.Numerics.Quaternion rotation = e.Orientation.ToNumerics();
		SharpDX.Vector3 scale = e.Scale;
		global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(e.Position.X, e.Position.Y, e.Position.Z);
		global::System.Numerics.Vector3 normal = global::System.Numerics.Vector3.Transform(f.Normal, rotation);
		global::System.Numerics.Vector3 vector2 = (f.Standing ? global::System.Numerics.Vector3.UnitZ : global::System.Numerics.Vector3.UnitY);
		global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Cross(-f.Normal, vector2);
		global::System.Numerics.Vector3 vector3 = (f.Max - f.Min) * scale.X;
		return new WorldPlate(HalfW: MathF.Abs(global::System.Numerics.Vector3.Dot(vector3, global::System.Numerics.Vector3.Abs(value))) / 2f, HalfH: MathF.Abs(global::System.Numerics.Vector3.Dot(vector3, global::System.Numerics.Vector3.Abs(vector2))) / 2f, Centre: vector + global::System.Numerics.Vector3.Transform((f.Min + f.Max) / 2f * scale.X, rotation), Normal: normal, Right: global::System.Numerics.Vector3.Transform(value, rotation), Up: global::System.Numerics.Vector3.Transform(vector2, rotation));
	}

	private static float Overlap(WorldPlate a, WorldPlate b)
	{
		global::System.Numerics.Vector3 vector = b.Centre - a.Centre;
		float num = global::System.Numerics.Vector3.Dot(vector, a.Right);
		float num2 = global::System.Numerics.Vector3.Dot(vector, a.Up);
		float num3 = MathF.Abs(global::System.Numerics.Vector3.Dot(b.Right, a.Right)) * b.HalfW + MathF.Abs(global::System.Numerics.Vector3.Dot(b.Up, a.Right)) * b.HalfH;
		float num4 = MathF.Abs(global::System.Numerics.Vector3.Dot(b.Right, a.Up)) * b.HalfW + MathF.Abs(global::System.Numerics.Vector3.Dot(b.Up, a.Up)) * b.HalfH;
		float num5 = MathF.Min(a.HalfW, num + num3) - MathF.Max(0f - a.HalfW, num - num3);
		float num6 = MathF.Min(a.HalfH, num2 + num4) - MathF.Max(0f - a.HalfH, num2 - num4);
		if (!(num5 > 0f) || !(num6 > 0f))
		{
			return 0f;
		}
		return num5 * num6;
	}

	private static void SetText(XmlElement parent, string tag, string value)
	{
		((parent.SelectSingleNode(tag) as XmlElement) ?? ((XmlElement)parent.AppendChild(parent.OwnerDocument.CreateElement(tag)))).InnerText = value;
	}

	private static void SetValue(XmlElement parent, string tag, string value)
	{
		((parent.SelectSingleNode(tag) as XmlElement) ?? ((XmlElement)parent.AppendChild(parent.OwnerDocument.CreateElement(tag)))).SetAttribute("value", value);
	}

	private static void SetVec(XmlElement parent, string tag, global::System.Numerics.Vector3 v, bool w = false)
	{
		XmlElement xmlElement = (parent.SelectSingleNode(tag) as XmlElement) ?? ((XmlElement)parent.AppendChild(parent.OwnerDocument.CreateElement(tag)));
		xmlElement.SetAttribute("x", v.X.ToString("R", Inv));
		xmlElement.SetAttribute("y", v.Y.ToString("R", Inv));
		xmlElement.SetAttribute("z", v.Z.ToString("R", Inv));
		if (w)
		{
			xmlElement.SetAttribute("w", "0");
		}
	}

	private static XmlElement Param(XmlDocument doc, XmlElement pars, string name, string type)
	{
		XmlElement xmlElement = doc.CreateElement("Item");
		xmlElement.SetAttribute("name", name);
		xmlElement.SetAttribute("type", type);
		pars.AppendChild(xmlElement);
		return xmlElement;
	}

	private static void VecParam(XmlDocument doc, XmlElement pars, string name, double x, double y, double z, double w)
	{
		XmlElement xmlElement = Param(doc, pars, name, "Vector");
		xmlElement.SetAttribute("x", x.ToString("R", Inv));
		xmlElement.SetAttribute("y", y.ToString("R", Inv));
		xmlElement.SetAttribute("z", z.ToString("R", Inv));
		xmlElement.SetAttribute("w", w.ToString("R", Inv));
	}

	private static global::System.Numerics.Quaternion ToNumerics(this SharpDX.Quaternion q)
	{
		return new global::System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W);
	}
}
