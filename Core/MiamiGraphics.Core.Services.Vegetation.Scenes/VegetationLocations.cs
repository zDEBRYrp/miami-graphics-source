using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Vegetation.Data;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public static class VegetationLocations
{
	private sealed class Node
	{
		public int Ymap;

		public int Index;

		public CEntityDef D;

		public int Level;

		public Vector3 P;

		public float R;

		public bool Known;

		public bool Plant;

		public float Dist;

		public Node? Parent;

		public List<Node>? Kids;

		public bool Open;

		public VegPick Pick;
	}

	public sealed record NurserySpot(string Model, Vector3 Position, float Yaw, string Kind, string? Species);

	public const int FormatVersion = 1;

	public const float DefaultRadius = 160f;

	public const float DefaultHorizon = 1200f;

	public const float DefaultLodBand = 600f;

	public const float MinEntityRadius = 2f;

	public const int MaxFiles = 1500;

	public const long MaxSourceBytes = 125829120L;

	public static readonly IReadOnlyList<string> Ids = new string[6] { "forest", "beach", "city", "hills", "desert", "nursery" };

	public const uint OnlyInPassFlags = 713031680u;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private static readonly Regex VegName = new Regex("(tree|palm|bush|hedge|plant|grass|flower|fern|veg_|ivy|shrub|cactus|joshua|creosote|agave|weed|leaf|leaves|foliage|reed|sapling)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public const float NurseryCameraShare = 0.8f;

	public const float FarCameraShare = 0.7f;

	public static VegLocationsManifest Load(string dataDir)
	{
		return LoadFile(VegetationData.LocationsPath(dataDir));
	}

	public static VegLocationsManifest LoadFile(string path)
	{
		byte[] array = File.ReadAllBytes(path);
		VegLocationsManifest vegLocationsManifest = JsonSerializer.Deserialize<VegLocationsManifest>(array, Json) ?? throw new InvalidDataException("Манифест мест пустой.");
		if (vegLocationsManifest.Version != 1)
		{
			throw new InvalidDataException($"Манифест мест: версия {vegLocationsManifest.Version}, ждём {1}.");
		}
		foreach (VegLocation location in vegLocationsManifest.Locations)
		{
			if (location.Centre.Length < 3)
			{
				throw new InvalidDataException("Место " + location.Id + ": центр без высоты.");
			}
			location.Parents = new Dictionary<string, string>(location.Parents, StringComparer.OrdinalIgnoreCase);
		}
		vegLocationsManifest.Sha256 = Convert.ToHexString(SHA256.HashData(array)).ToLowerInvariant();
		return vegLocationsManifest;
	}

	public static void Save(VegLocationsManifest manifest, string path)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
		File.WriteAllText(path, JsonSerializer.Serialize(manifest, Json) + "\n");
	}

	public static string HashOf(VegLocation location)
	{
		return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(location, Json))).ToLowerInvariant().Substring(0, 16);
	}

	public static bool IsPlantName(string? name)
	{
		if (!string.IsNullOrEmpty(name))
		{
			return VegName.IsMatch(name.ToLowerInvariant());
		}
		return false;
	}

	public static bool IsPlant(string? name, VegetationInventory? inventory)
	{
		if (IsPlantName(name))
		{
			return true;
		}
		if (name == null || inventory == null)
		{
			return false;
		}
		string[] array = new string[2] { ".ydr", ".yft" };
		foreach (string text in array)
		{
			VegFile vegFile = inventory.Find(name + text);
			if (vegFile != null && (vegFile.Has(VegKind.Leaves) || vegFile.Has(VegKind.Hedge) || vegFile.Has(VegKind.MapLeaves)))
			{
				return true;
			}
		}
		return false;
	}

	private static int LevelOf(rage__eLodType t)
	{
		switch (t)
		{
		case rage__eLodType.LODTYPES_DEPTH_HD:
		case rage__eLodType.LODTYPES_DEPTH_ORPHANHD:
			return 0;
		case rage__eLodType.LODTYPES_DEPTH_LOD:
			return 1;
		case rage__eLodType.LODTYPES_DEPTH_SLOD1:
			return 2;
		case rage__eLodType.LODTYPES_DEPTH_SLOD2:
			return 3;
		default:
			return 4;
		}
	}

	public static List<VegPickedEntity> PickEntities(VegLocation loc, IReadOnlyList<(string Name, YmapFile Ymap)> ymaps, Func<uint, (float Radius, bool Plant)?> archetype)
	{
		Vector3 centreV = loc.CentreV;
		Dictionary<uint, int> dictionary = new Dictionary<uint, int>();
		for (int i = 0; i < ymaps.Count; i++)
		{
			dictionary[JenkHash.GenHash(Path.GetFileNameWithoutExtension(ymaps[i].Name).ToLowerInvariant())] = i;
		}
		for (int j = 0; j < ymaps.Count; j++)
		{
			string text = Path.GetFileNameWithoutExtension(ymaps[j].Name).ToLowerInvariant();
			string[] array = new string[2] { "hei_", "lr_" };
			foreach (string text2 in array)
			{
				if (text.StartsWith(text2, StringComparison.Ordinal))
				{
					string text3 = text;
					int length = text2.Length;
					dictionary.TryAdd(JenkHash.GenHash(text3.Substring(length, text3.Length - length)), j);
				}
			}
		}
		List<Node[]> list = new List<Node[]>(ymaps.Count);
		for (int l = 0; l < ymaps.Count; l++)
		{
			YmapEntityDef[] array2 = ymaps[l].Ymap.AllEntities ?? Array.Empty<YmapEntityDef>();
			Node[] array3 = new Node[array2.Length];
			for (int m = 0; m < array2.Length; m++)
			{
				YmapEntityDef obj = array2[m];
				CEntityDef cEntityDef = obj._CEntityDef;
				Node node = new Node
				{
					Ymap = l,
					Index = m,
					D = cEntityDef,
					Level = LevelOf(cEntityDef.lodLevel),
					P = new Vector3(cEntityDef.position.X, cEntityDef.position.Y, cEntityDef.position.Z)
				};
				node.Dist = MathF.Sqrt((node.P.X - centreV.X) * (node.P.X - centreV.X) + (node.P.Y - centreV.Y) * (node.P.Y - centreV.Y));
				if (obj.MloInstance == null && (cEntityDef.flags & 0x2A800000) == 0)
				{
					(float, bool)? tuple = archetype(cEntityDef.archetypeName.Hash);
					if (tuple.HasValue)
					{
						(float, bool) valueOrDefault = tuple.GetValueOrDefault();
						node.Known = true;
						node.Plant = valueOrDefault.Item2;
						node.R = valueOrDefault.Item1 * Math.Max(Math.Abs(cEntityDef.scaleXY), Math.Abs(cEntityDef.scaleZ));
					}
				}
				array3[m] = node;
			}
			list.Add(array3);
		}
		for (int n = 0; n < ymaps.Count; n++)
		{
			Node[] array4 = list[n];
			HashSet<int> hashSet = new HashSet<int>(array4.Select((Node node5) => node5.Level));
			Node[] array5 = array4;
			foreach (Node node2 in array5)
			{
				int parentIndex = node2.D.parentIndex;
				if (parentIndex < 0 || node2.D.lodLevel == rage__eLodType.LODTYPES_DEPTH_ORPHANHD)
				{
					continue;
				}
				Node[] array6;
				if (hashSet.Contains(node2.Level + 1))
				{
					array6 = array4;
				}
				else
				{
					array6 = (dictionary.TryGetValue(ymaps[n].Ymap._CMapData.parent, out var value) ? list[value] : null);
				}
				if (array6 != null && parentIndex < array6.Length)
				{
					Node node3 = array6[parentIndex];
					if (node3.Level == node2.Level + 1)
					{
						node2.Parent = node3;
						Node node4 = node3;
						(node4.Kids ?? (node4.Kids = new List<Node>())).Add(node2);
					}
				}
			}
		}
		List<Node> list2 = list.SelectMany((Node[] a) => a).ToList();
		foreach (Node item in list2.Where((Node node5) => node5.Level == 0))
		{
			if (PlaceOk(item) && item.Dist - item.R <= loc.Radius)
			{
				item.Pick = VegPick.Place;
			}
		}
		foreach (Node item2 in list2.Where((Node node5) => node5.Level == 1 && node5.Kids != null))
		{
			if (!item2.Kids.Any((Node node5) => node5.Pick == VegPick.Place))
			{
				continue;
			}
			item2.Open = true;
			foreach (Node kid in item2.Kids)
			{
				if (kid.Pick == VegPick.None && PlaceOk(kid))
				{
					kid.Pick = VegPick.Place;
				}
			}
		}
		foreach (Node item3 in list2.Where((Node node5) => node5.Level == 2 && node5.Kids != null))
		{
			if (!item3.Kids.Any((Node node5) => node5.Open || node5.Dist - node5.R * 0.5f <= loc.LodBand))
			{
				continue;
			}
			item3.Open = true;
			foreach (Node kid2 in item3.Kids)
			{
				if (!kid2.Open && kid2.Known)
				{
					kid2.Pick = VegPick.Horizon;
				}
			}
		}
		foreach (Node item4 in list2.Where((Node node5) => node5.Level == 1 && node5.Parent == null && !node5.Open && node5.Known && node5.Dist <= loc.LodBand))
		{
			item4.Pick = VegPick.Horizon;
		}
		foreach (Node item5 in list2.Where((Node node5) => node5.Level == 2 && !node5.Open && node5.Known && node5.Dist <= loc.Horizon))
		{
			item5.Pick = VegPick.Horizon;
		}
		List<VegPickedEntity> list3 = new List<VegPickedEntity>();
		foreach (Node item6 in list2)
		{
			if (item6.Pick != VegPick.None)
			{
				list3.Add(new VegPickedEntity(ymaps[item6.Ymap].Name, item6.D.archetypeName.Hash, item6.D, item6.Pick));
			}
		}
		return list3;
		static bool PlaceOk(Node node5)
		{
			if (node5.Known && (node5.D.priorityLevel == rage__ePriorityLevel.PRI_REQUIRED || node5.Plant))
			{
				if (!(node5.R >= 2f))
				{
					return node5.Plant;
				}
				return true;
			}
			return false;
		}
	}

	public static (List<NurserySpot> Spots, List<VegCamera> Cameras) NurseryLayout(VegLocation loc, Func<string, float?> radiusOf)
	{
		VegNursery vegNursery = loc.Nursery ?? throw new InvalidOperationException(loc.Id + ": не «Питомник».");
		Vector3 centreV = loc.CentreV;
		List<NurserySpot> list = new List<NurserySpot>();
		List<VegCamera> list2 = new List<VegCamera>();
		List<(VegNurseryTree, float)> list3 = vegNursery.Trees.Select((VegNurseryTree t) => (t: t, r: Math.Clamp(radiusOf(t.Model) ?? 6f, 2.5f, 16f))).ToList();
		int count = (list3.Count + 1) / 2;
		List<(VegNurseryTree, float)>[] array = new List<(VegNurseryTree, float)>[2]
		{
			list3.Take(count).ToList(),
			list3.Skip(count).ToList()
		};
		float num = 0f;
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		for (int num2 = 0; num2 < array.Length; num2++)
		{
			List<(VegNurseryTree, float)> list4 = array[num2];
			if (list4.Count == 0)
			{
				continue;
			}
			float num3 = list4.Max(((VegNurseryTree t, float r) x) => x.r);
			if (num2 > 0)
			{
				num += num3 + 4f;
			}
			float num4 = (0f - (list4.Sum(((VegNurseryTree t, float r) x) => x.r * 1.6f) + 3f * (float)(list4.Count - 1))) / 2f;
			foreach (var item3 in list4)
			{
				VegNurseryTree item = item3.Item1;
				float item2 = item3.Item2;
				float num5 = item2 * 1.6f;
				Vector3 position = new Vector3(centreV.X + num4 + num5 / 2f, centreV.Y + num + (float)((num2 != 0) ? 2 : 0), centreV.Z);
				list.Add(new NurserySpot(item.Model, position, 0f, "tree", item.Species));
				if (hashSet.Add(item.Species))
				{
					list2.Add(Cam("species:" + item.Species, new Vector3(position.X - item2 * 0.8f, position.Y - item2 * 2.4f - 6f, centreV.Z + item2 * 0.9f + 2f), new Vector3(position.X, position.Y, centreV.Z + item2 * 0.7f)));
				}
				num4 += num5 + 3f;
			}
			if (num2 == 0)
			{
				num += num3;
			}
		}
		float num6 = 0f - ((list3.Count > 0) ? list3.Take(count).Max(((VegNurseryTree t, float r) x) => x.r) : 6f) - 8f;
		if (vegNursery.Bush != null)
		{
			list.Add(new NurserySpot(vegNursery.Bush, new Vector3(centreV.X - 10f, centreV.Y + num6, centreV.Z), 0f, "bush", "bush"));
		}
		if (vegNursery.Hedge != null)
		{
			list.Add(new NurserySpot(vegNursery.Hedge, new Vector3(centreV.X + 10f, centreV.Y + num6, centreV.Z), 0f, "hedge", null));
		}
		float num7 = Math.Max(20f, vegNursery.Size / 2f) * 0.8f;
		float num8 = Math.Min(1f, num7 / 64.6f);
		list2.Insert(0, Cam("far", new Vector3(centreV.X - num7 * 0.31f, centreV.Y - num7 * 0.94f, centreV.Z + num7 * 0.62f), new Vector3(centreV.X, centreV.Y + 6f, centreV.Z + 4f)));
		list2.Insert(0, Cam("close", new Vector3(centreV.X - 3f, centreV.Y + num6 - 12f, centreV.Z + 2.2f), new Vector3(centreV.X, centreV.Y + num6 + 6f, centreV.Z + 1.2f)));
		list2.Insert(0, Cam("overview", new Vector3(centreV.X - 18f * num8, centreV.Y - 62f * num8, centreV.Z + 26f * num8), new Vector3(centreV.X, centreV.Y + 6f, centreV.Z + 5f)));
		return (Spots: list, Cameras: list2);
	}

	public static (float Overview, float Far) CameraDistances(VegLocation loc)
	{
		return (Overview: Math.Min(115f, loc.Radius * 0.9f), Far: Math.Min(420f, loc.Horizon * 0.7f));
	}

	public static VegCamera Cam(string id, Vector3 pos, Vector3 target)
	{
		VegCamera vegCamera = new VegCamera();
		vegCamera.Id = id;
		vegCamera.Pos = new float[3]
		{
			R2(pos.X),
			R2(pos.Y),
			R2(pos.Z)
		};
		vegCamera.Target = new float[3]
		{
			R2(target.X),
			R2(target.Y),
			R2(target.Z)
		};
		return vegCamera;
	}

	private static float R2(float v)
	{
		return MathF.Round(v, 2);
	}
}
