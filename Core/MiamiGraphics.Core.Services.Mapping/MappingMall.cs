using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Xml;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using ImageMagick;
using MiamiGraphics.Core.Services.Arena;
using SharpDX;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingMall
{
	public sealed record Wall(string Id, bool AlongY, float Plane, int Sign, float From, float To, int Panels, int AtlasX, int AtlasY, int AtlasWidth);

	public sealed record Zone(int Number, string WallId, int Panel, double[] Rect);

	public sealed class Placed
	{
		public string Name { get; set; } = "";

		public global::System.Numerics.Vector3 Min { get; set; }

		public global::System.Numerics.Vector3 Max { get; set; }

		public float LodDist { get; set; }

		public uint Txd { get; set; }

		public List<(global::System.Numerics.Vector3 p, global::System.Numerics.Quaternion stored)> At { get; } = new List<(global::System.Numerics.Vector3, global::System.Numerics.Quaternion)>();

		public CBaseArchetypeDef? Like { get; set; }

		public string? Replaces { get; set; }
	}

	public const string LocId = "megamall";

	public const string WallModel = "miami_megamall_wall";

	public const string WallTexture = "miami_megamall_wall_t0";

	public const int AtlasW = 8192;

	public const int AtlasH = 4096;

	public const int RowH = 1280;

	public static readonly global::System.Numerics.Vector3 Origin = new global::System.Numerics.Vector3(70.8994f, -1773.2747f, 35.4347f);

	public const float FrameYawDeg = -40f;

	public const float Bottom = -0.9f;

	public const float Top = 10.95f;

	public const float CopyPush = 0.08f;

	public const float RailingsPush = 0.02f;

	public static readonly IReadOnlySet<string> NoCopyModels = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "sc1_22_ladder_01", "sc1_22_ladder_002" };

	public const float WallLodDist = 800f;

	public static readonly Wall[] Walls = new Wall[4]
	{
		new Wall("front", AlongY: true, -33.74f, -1, -34.95f, 39.94f, 5, 0, 0, 8192),
		new Wall("back", AlongY: true, -5.85f, 1, -34.95f, 39.94f, 5, 0, 1344, 8192),
		new Wall("south", AlongY: false, -34.95f, -1, -33.74f, -5.85f, 2, 0, 2688, 3028),
		new Wall("north", AlongY: false, 39.94f, 1, -33.74f, -5.85f, 2, 3092, 2688, 3028)
	};

	private static readonly string[] LetterModels = new string[2] { "sc1_22_mall_04bb", "sc1_22_mall_dec" };

	private const float DavisFrom = 22.8f;

	private const float DavisTo = 38.3f;

	private const float DavisZ0 = 3.5f;

	private const float DavisZ1 = 10.2f;

	private const float DavisInward = 0.45f;

	public const float EndsOut = 0.17f;

	public const float GameTop = 11.1f;

	private const float HdLodDist = 134f;

	private static readonly float[] FarLodDist = new float[3] { 220f, 420f, 1500f };

	private static readonly uint[] FarFlags = new uint[3] { 1572864u, 1572880u, 1572864u };

	private const uint LodInParentMap = 8u;

	private static readonly uint[] FarStickerTex = new uint[3] { 512u, 256u, 256u };

	private static readonly float[] FarPush = new float[3] { 0.15f, 0.3f, 0.6f };

	private static readonly rage__eLodType[] FarLevel = new rage__eLodType[3]
	{
		rage__eLodType.LODTYPES_DEPTH_LOD,
		rage__eLodType.LODTYPES_DEPTH_SLOD1,
		rage__eLodType.LODTYPES_DEPTH_SLOD2
	};

	private const float LodCardInward = 0.3f;

	public const string ClothTxd = "miami_mm_cloth";

	public const float CladdingGap = 0.004f;

	private const float WeldTol = 0.001f;

	public static IReadOnlyList<Zone> Zones { get; } = BuildZones();

	public static string FarYmapName => "miami_megamall_lod.ymap";

	public static float CopyPushOf(string model)
	{
		if (!model.Contains("railings", StringComparison.OrdinalIgnoreCase))
		{
			return 0.08f;
		}
		return 0.02f;
	}

	private static List<Zone> BuildZones()
	{
		List<Zone> list = new List<Zone>();
		Wall[] walls = Walls;
		foreach (Wall wall in walls)
		{
			list.Add(new Zone(list.Count + 1, wall.Id, -1, RectOf(wall, 0.0, 1.0)));
		}
		walls = Walls;
		foreach (Wall wall2 in walls)
		{
			for (int j = 0; j < wall2.Panels; j++)
			{
				list.Add(new Zone(list.Count + 1, wall2.Id, j, RectOf(wall2, (double)j / (double)wall2.Panels, (double)(j + 1) / (double)wall2.Panels)));
			}
		}
		return list;
	}

	private static double[] RectOf(Wall w, double a0, double a1)
	{
		return new double[4]
		{
			Math.Round(((double)w.AtlasX + a0 * (double)w.AtlasWidth) / 8192.0, 6),
			Math.Round((double)w.AtlasY / 4096.0, 6),
			Math.Round(((double)w.AtlasX + a1 * (double)w.AtlasWidth) / 8192.0, 6),
			Math.Round((double)(w.AtlasY + 1280) / 4096.0, 6)
		};
	}

	public static string ZoneKey(int number)
	{
		return $"{"miami_megamall_wall_t0"}@{"miami_megamall_wall"}#{number:00}";
	}

	private static global::System.Numerics.Vector3 ToMall(global::System.Numerics.Vector3 v)
	{
		float num = (float)Math.Cos(Math.PI * -2.0 / 9.0);
		float num2 = (float)Math.Sin(Math.PI * -2.0 / 9.0);
		return new global::System.Numerics.Vector3(v.X * num - v.Y * num2, v.X * num2 + v.Y * num, v.Z);
	}

	private static (float fx, float fy) ToFrame(float x, float y)
	{
		float num = (float)Math.Cos(Math.PI * 2.0 / 9.0);
		float num2 = (float)Math.Sin(Math.PI * 2.0 / 9.0);
		return (fx: x * num - y * num2, fy: x * num2 + y * num);
	}

	public static Dictionary<string, List<double[]>> LetterParts(ArenaBase b)
	{
		Dictionary<string, List<double[]>> dictionary = new Dictionary<string, List<double[]>>(StringComparer.OrdinalIgnoreCase);
		Wall wall = Walls[0];
		string[] letterModels = LetterModels;
		foreach (string text in letterModels)
		{
			uint h = JenkHash.GenHash(text);
			ArenaEntity arenaEntity = b.Outside.FirstOrDefault((ArenaEntity x) => x.ArchetypeHash == h && (double)Math.Abs(Math.Abs(x.Orientation.W) - 1f) < 0.0001);
			if (arenaEntity == null)
			{
				continue;
			}
			DrawableBase drawableBase;
			try
			{
				drawableBase = b.LoadYdr(text)?.Drawable;
			}
			catch
			{
				continue;
			}
			if (drawableBase == null)
			{
				continue;
			}
			global::System.Numerics.Vector3 vector = arenaEntity.Position - Origin;
			List<DrawableGeometry> list = ArenaBuilder.SceneGeometries(drawableBase);
			for (int num = 0; num < list.Count; num++)
			{
				foreach (var item6 in WeldedPieces(list[num]))
				{
					global::System.Numerics.Vector3 item = item6.lo;
					global::System.Numerics.Vector3 item2 = item6.hi;
					global::System.Numerics.Vector3 vector2 = (item + item2) / 2f + vector;
					(float fx, float fy) tuple = ToFrame(vector2.X, vector2.Y);
					float item3 = tuple.fx;
					float item4 = tuple.fy;
					float num2 = (item3 - wall.Plane) * (float)(-wall.Sign);
					if (num2 <= -0.3f || num2 >= 0.45f || item4 < wall.From - 0.3f || item4 > wall.To + 0.3f || vector2.Z < -1.2f || vector2.Z > 11.25f || vector.Z + item.Z < 3.5f || vector.Z + item2.Z > 10.2f)
					{
						continue;
					}
					bool flag = true;
					float[] array = new float[2] { item.X, item2.X };
					foreach (float num4 in array)
					{
						float[] array2 = new float[2] { item.Y, item2.Y };
						foreach (float num6 in array2)
						{
							float item5 = ToFrame(vector.X + num4, vector.Y + num6).fy;
							if (item5 < 22.8f || item5 > 38.3f)
							{
								flag = false;
							}
						}
					}
					if (flag)
					{
						string key = $"{text}#{num}";
						if (!dictionary.TryGetValue(key, out var value))
						{
							value = (dictionary[key] = new List<double[]>());
						}
						value.Add(new double[6] { item.X, item.Y, item.Z, item2.X, item2.Y, item2.Z });
					}
				}
			}
		}
		return dictionary;
	}

	public static int HideLetters(ArenaBase b, string outDir, ArenaBuilder.Report rep)
	{
		Dictionary<string, List<double[]>> parts = LetterParts(b);
		int num = 0;
		string[] letterModels = LetterModels;
		foreach (string text in letterModels)
		{
			string path = Path.Combine(outDir, text + ".ydr");
			if (!File.Exists(path))
			{
				continue;
			}
			try
			{
				byte[] array = File.ReadAllBytes(path);
				byte[] array2 = HideParts(array, text, parts);
				if (array2 != array)
				{
					File.WriteAllBytes(path, array2);
					num++;
				}
			}
			catch (Exception ex)
			{
				rep.Warnings.Add("молл: буквы в " + text + " - " + ex.Message);
			}
		}
		return num;
	}

	private static List<(global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi)> WeldedPieces(DrawableGeometry g)
	{
		VertexData vertexData = g.VertexData;
		int vertexCount = vertexData.VertexCount;
		ushort[] indices = g.IndexBuffer.Indices;
		global::System.Numerics.Vector3[] array = new global::System.Numerics.Vector3[vertexCount];
		int[] array2 = new int[vertexCount];
		Dictionary<(long, long, long), int> dictionary = new Dictionary<(long, long, long), int>();
		for (int i = 0; i < vertexCount; i++)
		{
			SharpDX.Vector3 vector = vertexData.GetVector3(i, 0);
			array[i] = new global::System.Numerics.Vector3(vector.X, vector.Y, vector.Z);
			(long, long, long) key = ((long)Math.Round((double)vector.X * 10000.0), (long)Math.Round((double)vector.Y * 10000.0), (long)Math.Round((double)vector.Z * 10000.0));
			int num = i;
			int num4;
			if (!dictionary.TryGetValue(key, out var value))
			{
				int num2 = (dictionary[key] = i);
				num4 = num2;
			}
			else
			{
				num4 = value;
			}
			array2[num] = num4;
		}
		int[] parent = new int[vertexCount];
		for (int j = 0; j < vertexCount; j++)
		{
			parent[j] = j;
		}
		for (int k = 0; k + 2 < indices.Length; k += 3)
		{
			if (indices[k] < vertexCount && indices[k + 1] < vertexCount && indices[k + 2] < vertexCount)
			{
				int num5 = Find(array2[indices[k]]);
				parent[Find(array2[indices[k + 1]])] = num5;
				parent[Find(array2[indices[k + 2]])] = Find(num5);
			}
		}
		Dictionary<int, (global::System.Numerics.Vector3, global::System.Numerics.Vector3)> dictionary2 = new Dictionary<int, (global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
		for (int l = 0; l + 2 < indices.Length; l += 3)
		{
			if (indices[l] < vertexCount && indices[l + 1] < vertexCount && indices[l + 2] < vertexCount)
			{
				int key2 = Find(array2[indices[l]]);
				global::System.Numerics.Vector3 vector2;
				global::System.Numerics.Vector3 vector3;
				if (dictionary2.TryGetValue(key2, out var value2))
				{
					(vector2, vector3) = value2;
				}
				else
				{
					global::System.Numerics.Vector3 vector4 = new global::System.Numerics.Vector3(float.MaxValue);
					global::System.Numerics.Vector3 vector5 = new global::System.Numerics.Vector3(float.MinValue);
					vector3 = vector5;
					vector2 = vector4;
				}
				for (int m = 0; m < 3; m++)
				{
					vector2 = global::System.Numerics.Vector3.Min(vector2, array[indices[l + m]]);
					vector3 = global::System.Numerics.Vector3.Max(vector3, array[indices[l + m]]);
				}
				dictionary2[key2] = (vector2, vector3);
			}
		}
		return dictionary2.Values.ToList();
		int Find(int x)
		{
			while (parent[x] != x)
			{
				parent[x] = parent[parent[x]];
				x = parent[x];
			}
			return x;
		}
	}

	public static float GameOut(Wall w)
	{
		if (!(w.Id == "front"))
		{
			return 0.17f;
		}
		return 0f;
	}

	public static ArenaBuilder.ModelMesh WallMesh(bool game = false)
	{
		List<float> verts = new List<float>();
		List<uint> list = new List<uint>();
		float z = (game ? 11.1f : 10.95f);
		Wall[] walls = Walls;
		foreach (Wall w in walls)
		{
			bool rightIsPlus = (w.AlongY ? (w.Sign > 0) : (w.Sign < 0));
			global::System.Numerics.Vector3 n = ToMall(w.AlongY ? new global::System.Numerics.Vector3(w.Sign, 0f, 0f) : new global::System.Numerics.Vector3(0f, w.Sign, 0f));
			float plane = PlaneOf(w);
			float from = End(w, w.From);
			float to = End(w, w.To);
			for (int j = 0; j < w.Panels; j++)
			{
				float num = (float)j / (float)w.Panels;
				float num2 = (float)(j + 1) / (float)w.Panels;
				float u = ((float)w.AtlasX + num * (float)w.AtlasWidth) / 8192f;
				float u2 = ((float)w.AtlasX + num2 * (float)w.AtlasWidth) / 8192f;
				float v = (float)w.AtlasY / 4096f;
				float v2 = (float)(w.AtlasY + 1280) / 4096f;
				uint num3 = (uint)(verts.Count / 8);
				V(At(Along(num), -0.9f), u, v2);
				V(At(Along(num2), -0.9f), u2, v2);
				V(At(Along(num2), z), u2, v);
				V(At(Along(num), z), u, v);
				list.AddRange(new uint[6]
				{
					num3,
					num3 + 1,
					num3 + 2,
					num3,
					num3 + 2,
					num3 + 3
				});
			}
			float Along(float t)
			{
				if (!rightIsPlus)
				{
					return to - t * (to - from);
				}
				return from + t * (to - from);
			}
			global::System.Numerics.Vector3 At(float along, float z2)
			{
				return ToMall(w.AlongY ? new global::System.Numerics.Vector3(plane, along, z2) : new global::System.Numerics.Vector3(along, plane, z2));
			}
			void V(global::System.Numerics.Vector3 p, float num4, float num5)
			{
				verts.AddRange(new float[8] { p.X, p.Y, p.Z, n.X, n.Y, n.Z, num4, num5 });
			}
		}
		return new ArenaBuilder.ModelMesh
		{
			Groups = { (verts.ToArray(), list.ToArray()) }
		};
		float End(Wall wall2, float num4)
		{
			if (game)
			{
				Wall[] walls2 = Walls;
				foreach (Wall wall in walls2)
				{
					if (wall.AlongY != wall2.AlongY && Math.Abs(wall.Plane - num4) < 0.001f)
					{
						return PlaneOf(wall);
					}
				}
			}
			return num4;
		}
		float PlaneOf(Wall wall)
		{
			if (!game)
			{
				return wall.Plane;
			}
			return wall.Plane + (float)wall.Sign * GameOut(wall);
		}
	}

	private static byte[] ClearAtlasPng()
	{
		using MagickImage magickImage = new MagickImage(MagickColors.Transparent, 8192u, 4096u);
		magickImage.Format = MagickFormat.Png;
		return magickImage.ToByteArray();
	}

	public static (byte[] ydr, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max) WallYdr()
	{
		byte[] png = ClearAtlasPng();
		return ArenaBuilder.ModelYdr(WallMesh(), "miami_megamall_wall", new List<string> { "atlas" }, global::System.Numerics.Vector3.Zero, global::System.Numerics.Quaternion.Identity, global::System.Numerics.Vector3.One, (string id) => (!(id == "atlas")) ? null : png, decal: true, 8192u);
	}

	public static Dictionary<string, byte[]> WallOverlay()
	{
		return new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase) { ["miami_megamall_wall.ydr"] = WallYdr().ydr };
	}

	public static Dictionary<string, byte[]> BaseFiles()
	{
		(byte[] ydr, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max) tuple = WallYdr();
		byte[] item = tuple.ydr;
		global::System.Numerics.Vector3 item2 = tuple.min;
		global::System.Numerics.Vector3 item3 = tuple.max;
		YtypFile ytypFile = new YtypFile
		{
			Name = MappingWorkBuilder.YtypName("megamall")
		};
		ytypFile._CMapTypes.name = JenkHash.GenHash("miami_megamall");
		AddArchetype(ytypFile, "miami_megamall_wall", item2, item3, 800f, 0u);
		return new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
		{
			["miami_megamall_wall.ydr"] = item,
			[ytypFile.Name] = ytypFile.Save()
		};
	}

	internal static Archetype AddArchetype(YtypFile ytyp, string name, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max, float lodDist, uint txd, CBaseArchetypeDef? like = null)
	{
		Archetype archetype = ytyp.AddArchetype();
		CBaseArchetypeDef arch = archetype._BaseArchetypeDef;
		uint num = JenkHash.GenHash(name.ToLowerInvariant());
		JenkIndex.Ensure(name.ToLowerInvariant());
		arch.name = num;
		arch.assetName = num;
		arch.textureDictionary = txd;
		arch.lodDist = lodDist;
		arch.hdTextureDist = Math.Max(15f, (max - min).Length() / 2f * 6f);
		arch.bbMin = new SharpDX.Vector3(min.X, min.Y, min.Z);
		arch.bbMax = new SharpDX.Vector3(max.X, max.Y, max.Z);
		global::System.Numerics.Vector3 vector = (min + max) / 2f;
		arch.bsCentre = new SharpDX.Vector3(vector.X, vector.Y, vector.Z);
		arch.bsRadius = (max - min).Length() / 2f;
		arch.flags = 0u;
		if (like.HasValue)
		{
			CBaseArchetypeDef valueOrDefault = like.GetValueOrDefault();
			arch.assetType = valueOrDefault.assetType;
			arch.flags = valueOrDefault.flags;
			arch.specialAttribute = valueOrDefault.specialAttribute;
			arch.physicsDictionary = valueOrDefault.physicsDictionary;
			arch.hdTextureDist = valueOrDefault.hdTextureDist;
		}
		archetype.Init(ytyp, ref arch);
		return archetype;
	}

	public static string FarName(int level)
	{
		return $"miami_mm_lod{level}";
	}

	public static int AddFarCopies(string dir, string coreDir, ArenaBuilder.Report rep, Action<string>? log = null, IReadOnlyList<(string model, global::System.Numerics.Vector3 at, global::System.Numerics.Vector3 n)>? stickers = null)
	{
		MappingLodBaker.LodIndex lodIndex = MappingLodBaker.ReadIndex(coreDir);
		string path = Path.Combine(dir, "miami_megamall.ymap");
		string path2 = Path.Combine(dir, MappingWorkBuilder.YtypName("megamall"));
		uint bodyHash = JenkHash.GenHash(CopyName("sc1_22_mall_04bb"));
		if (lodIndex == null || !File.Exists(path) || !File.Exists(path2))
		{
			return 0;
		}
		YmapFile ymapFile = new YmapFile();
		ymapFile.Load(File.ReadAllBytes(path));
		ymapFile.Name = Path.GetFileName(path);
		List<YmapEntityDef> list = (ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>()).Where((YmapEntityDef e) => e._CEntityDef.archetypeName.Hash == bodyHash).ToList();
		if (list.Count == 0)
		{
			return 0;
		}
		MappingLodBaker.LodRef[] array = new MappingLodBaker.LodRef[3];
		foreach (MappingLodBaker.LodRef item7 in lodIndex.Lods.Where((MappingLodBaker.LodRef lodRef) => lodRef.Of.Any((string o) => o.Equals("sc1_22_mall_04bb", StringComparison.OrdinalIgnoreCase))))
		{
			int level = item7.Level;
			if (level >= 1 && level <= 3)
			{
				ref MappingLodBaker.LodRef reference = ref array[item7.Level - 1];
				if (reference == null)
				{
					reference = item7;
				}
			}
		}
		if (array[0] == null)
		{
			return 0;
		}
		Drawable drawable = DrawableOf(array[0]);
		if (drawable == null)
		{
			rep.Warnings.Add("молл: нет LOD корпуса");
			return 0;
		}
		(global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi) tuple = VertexBounds(drawable);
		global::System.Numerics.Vector3 item = tuple.lo;
		global::System.Numerics.Vector3 item2 = tuple.hi;
		global::System.Numerics.Vector3 item3 = PosOf(array[0]) + item - new global::System.Numerics.Vector3(1f);
		global::System.Numerics.Vector3 item4 = PosOf(array[0]) + item2 + new global::System.Numerics.Vector3(1f);
		YtypFile ytypFile = new YtypFile();
		ytypFile.Load(File.ReadAllBytes(path2));
		ytypFile.Name = MappingWorkBuilder.YtypName("megamall");
		HashSet<int> clad = WallPanels(dir);
		List<(int, MappingLodBaker.LodRef, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> list2 = new List<(int, MappingLodBaker.LodRef, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
		for (int num = 3; num >= 1; num--)
		{
			MappingLodBaker.LodRef r = array[num - 1];
			if (r == null)
			{
				continue;
			}
			Drawable drawable2 = ((num == 1) ? drawable : DrawableOf(r));
			if (drawable2 == null)
			{
				continue;
			}
			global::System.Numerics.Vector3 at = PosOf(r);
			List<(byte[], global::System.Numerics.Vector3, global::System.Numerics.Vector3)> stickers2 = (from st in stickers ?? Array.Empty<(string, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>()
				where File.Exists(Path.Combine(dir, st.model + ".ydr"))
				select (File.ReadAllBytes(Path.Combine(dir, st.model + ".ydr")), at: st.at, n: st.n)).ToList();
			byte[] array2;
			try
			{
				array2 = FarYdr(drawable2, FarName(num), at, (num == 1) ? (((global::System.Numerics.Vector3, global::System.Numerics.Vector3)?)null) : new (global::System.Numerics.Vector3, global::System.Numerics.Vector3)?((item3, item4)), FarPush[num - 1], (string t) => FindLodTexture(dir, coreDir, r.Txd, t), stickers2, FarStickerTex[num - 1], log, clad);
			}
			catch (Exception ex)
			{
				rep.Warnings.Add($"молл: дальняя копия {num} - {ex.Message}");
				continue;
			}
			if (array2 != null)
			{
				File.WriteAllBytes(Path.Combine(dir, FarName(num) + ".ydr"), array2);
				if (!rep.Files.Contains(FarName(num) + ".ydr", StringComparer.OrdinalIgnoreCase))
				{
					rep.Files.Add(FarName(num) + ".ydr");
				}
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(array2);
				var (vector, vector2) = VertexBounds(ydrFile.Drawable);
				AddArchetype(ytypFile, FarName(num), vector, vector2, FarLodDist[num - 1], JenkHash.GenHash(r.Txd.ToLowerInvariant()));
				list2.Add((num, r, vector, vector2));
			}
		}
		if (list2.Count == 0)
		{
			return 0;
		}
		YmapEntityDef[] array3 = ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>();
		ymapFile.AllEntities = Array.Empty<YmapEntityDef>();
		ymapFile.RootEntities = Array.Empty<YmapEntityDef>();
		ymapFile._CMapData.parent = 0u;
		for (int num2 = 0; num2 < list2.Count; num2++)
		{
			(int, MappingLodBaker.LodRef, global::System.Numerics.Vector3, global::System.Numerics.Vector3) tuple3 = list2[num2];
			int item5 = tuple3.Item1;
			MappingLodBaker.LodRef item6 = tuple3.Item2;
			SharpDX.Vector4 rotation = new SharpDX.Vector4(item6.Q[0], item6.Q[1], item6.Q[2], item6.Q[3]);
			bool flag = num2 == list2.Count - 1;
			CEntityDef def = new CEntityDef
			{
				archetypeName = JenkHash.GenHash(FarName(item5)),
				flags = (FarFlags[item5 - 1] & 0xFFFFFFF7u),
				position = new SharpDX.Vector3(item6.P[0], item6.P[1], item6.P[2]),
				rotation = rotation,
				scaleXY = 1f,
				scaleZ = 1f,
				parentIndex = num2 - 1,
				lodDist = FarLodDist[item5 - 1],
				childLodDist = (flag ? 134f : FarLodDist[list2[num2 + 1].Item1 - 1]),
				lodLevel = FarLevel[item5 - 1],
				numChildren = ((!flag) ? 1u : ((uint)list.Count)),
				priorityLevel = rage__ePriorityLevel.PRI_REQUIRED,
				ambientOcclusionMultiplier = 255,
				artificialAmbientOcclusion = 255,
				guid = JenkHash.GenHash($"miami_{"megamall"}_far_{item5}")
			};
			YmapEntityDef ent = new YmapEntityDef(ymapFile, num2, ref def);
			ymapFile.AddEntity(ent);
		}
		YmapEntityDef[] array4 = array3;
		for (int level = 0; level < array4.Length; level++)
		{
			CEntityDef def2 = array4[level]._CEntityDef;
			if (def2.archetypeName.Hash == bodyHash)
			{
				def2.parentIndex = list2.Count - 1;
				def2.flags &= 4294967287u;
				def2.lodLevel = rage__eLodType.LODTYPES_DEPTH_HD;
				def2.lodDist = 134f;
			}
			else if (def2.parentIndex >= 0)
			{
				def2.parentIndex += list2.Count;
			}
			YmapEntityDef ent2 = new YmapEntityDef(ymapFile, 0, ref def2);
			ymapFile.AddEntity(ent2);
		}
		Dictionary<uint, Archetype> dictionary = new Dictionary<uint, Archetype>();
		Archetype[] array5 = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
		foreach (Archetype archetype in array5)
		{
			dictionary[archetype._BaseArchetypeDef.name.Hash] = archetype;
		}
		array4 = ymapFile.AllEntities;
		foreach (YmapEntityDef ymapEntityDef in array4)
		{
			if (dictionary.TryGetValue(ymapEntityDef._CEntityDef.archetypeName.Hash, out var value))
			{
				ymapEntityDef.SetArchetype(value);
			}
		}
		ymapFile.CalcExtents();
		ymapFile.CalcFlags();
		File.WriteAllBytes(path, ymapFile.Save());
		File.WriteAllBytes(path2, ytypFile.Save());
		string path3 = Path.Combine(dir, FarYmapName);
		if (File.Exists(path3))
		{
			File.Delete(path3);
		}
		rep.Files.RemoveAll((string f) => f.Equals(FarYmapName, StringComparison.OrdinalIgnoreCase));
		log?.Invoke("молл: дальние копии " + string.Join(", ", list2.Select(((int level, MappingLodBaker.LodRef r, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max) m) => FarName(m.level))));
		return list2.Count;
		Drawable? DrawableOf(MappingLodBaker.LodRef lodRef)
		{
			byte[] array6 = ReadLod(lodRef.Ydd + ".ydd");
			if (array6 == null)
			{
				return null;
			}
			YddFile yddFile = new YddFile();
			yddFile.Load(array6);
			if (yddFile.Dict == null || !yddFile.Dict.TryGetValue(lodRef.Hash, out var value2))
			{
				return null;
			}
			return value2;
		}
		static global::System.Numerics.Vector3 PosOf(MappingLodBaker.LodRef lodRef)
		{
			return new global::System.Numerics.Vector3(lodRef.P[0], lodRef.P[1], lodRef.P[2]);
		}
		byte[]? ReadLod(string file)
		{
			if (!File.Exists(Path.Combine(dir, file)))
			{
				if (!File.Exists(Path.Combine(coreDir, "lod", file)))
				{
					return null;
				}
				return File.ReadAllBytes(Path.Combine(coreDir, "lod", file));
			}
			return File.ReadAllBytes(Path.Combine(dir, file));
		}
	}

	public static byte[] AddFarCopies(byte[] open, string coreDir, ArenaBuilder.Report rep, Action<string>? log = null)
	{
		if (!MappingLodBaker.HasBakedLods(open))
		{
			return open;
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_mall_farpack_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			foreach (var (path, bytes) in ArenaReduxPack.CollectOverlay(new (string, byte[])[1] { ("place.rpf", open) }))
			{
				File.WriteAllBytes(Path.Combine(text, path), bytes);
			}
			return (AddFarCopies(text, coreDir, rep, log) > 0) ? BigMapAnalyzer.RepackFolderToOpenRpf(text) : open;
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

	private static Texture? FindLodTexture(string dir, string coreDir, string txd, string name)
	{
		string[] array = new string[2]
		{
			Path.Combine(dir, txd + ".ytd"),
			Path.Combine(coreDir, "lod", txd + ".ytd")
		};
		foreach (string path in array)
		{
			if (File.Exists(path))
			{
				YtdFile ytdFile = new YtdFile();
				try
				{
					ytdFile.Load(File.ReadAllBytes(path));
				}
				catch
				{
					continue;
				}
				Texture texture = ytdFile.TextureDict?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, name, StringComparison.OrdinalIgnoreCase));
				if (texture != null)
				{
					return texture;
				}
			}
		}
		return null;
	}

	private static byte[]? FarYdr(Drawable d, string name, global::System.Numerics.Vector3 at, (global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi)? region, float push, Func<string, Texture?> findTex, IReadOnlyList<(byte[] ydr, global::System.Numerics.Vector3 at, global::System.Numerics.Vector3 n)>? stickers = null, uint stickerTex = 512u, Action<string>? log = null, ISet<int>? clad = null)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_mall_far_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YdrXml.GetXml(new YdrFile
			{
				Drawable = d
			}, text));
			XmlElement xmlElement = xmlDocument.DocumentElement ?? throw new InvalidDataException("пустая модель");
			CultureInfo invariantCulture = CultureInfo.InvariantCulture;
			XmlNodeList? xmlNodeList = xmlElement.SelectNodes("ShaderGroup/Shaders/Item");
			List<XmlElement> list = ((xmlNodeList != null) ? xmlNodeList.OfType<XmlElement>().ToList() : null) ?? new List<XmlElement>();
			HashSet<int> hashSet = new HashSet<int>();
			int num = 0;
			int dropped = 0;
			string[] array = new string[4] { "DrawableModelsHigh", "DrawableModelsMedium", "DrawableModelsLow", "DrawableModelsVeryLow" };
			foreach (string xpath in array)
			{
				if (!(xmlElement.SelectSingleNode(xpath) is XmlElement xmlElement2))
				{
					continue;
				}
				List<XmlElement> list2 = new List<XmlElement>();
				XmlNodeList? xmlNodeList2 = xmlElement2.SelectNodes("Item");
				foreach (XmlElement item in ((xmlNodeList2 != null) ? xmlNodeList2.OfType<XmlElement>().ToList() : null) ?? new List<XmlElement>())
				{
					XmlElement xmlElement3 = item.SelectSingleNode("Geometries") as XmlElement;
					object obj;
					if (xmlElement3 == null)
					{
						obj = null;
					}
					else
					{
						XmlNodeList? xmlNodeList3 = xmlElement3.SelectNodes("Item");
						obj = ((xmlNodeList3 != null) ? xmlNodeList3.OfType<XmlElement>().ToList() : null);
					}
					if (obj == null)
					{
						obj = new List<XmlElement>();
					}
					foreach (XmlElement item2 in (List<XmlElement>)obj)
					{
						if (!TrimToRegion(item2, at, region, null, ref dropped))
						{
							xmlElement3.RemoveChild(item2);
							continue;
						}
						list2.Add(item2);
						if (int.TryParse((item2.SelectSingleNode("ShaderIndex") as XmlElement)?.GetAttribute("value"), NumberStyles.Integer, invariantCulture, out var result))
						{
							hashSet.Add(result);
						}
						num++;
					}
					if (xmlElement3 == null || !xmlElement3.HasChildNodes)
					{
						xmlElement2.RemoveChild(item);
					}
				}
				OffsetSurface(list2, push, (clad != null && clad.Count > 0) ? ((Func<global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, float?>)((global::System.Numerics.Vector3 pa, global::System.Numerics.Vector3 pb, global::System.Numerics.Vector3 pc, global::System.Numerics.Vector3 n) => PanelCap(at + pa, at + pb, at + pc, n, clad))) : null);
				if (!xmlElement2.HasChildNodes)
				{
					xmlElement.RemoveChild(xmlElement2);
				}
			}
			if (num == 0)
			{
				return null;
			}
			XmlElement xmlElement4 = (xmlElement.SelectSingleNode("ShaderGroup") as XmlElement) ?? throw new InvalidDataException("нет ShaderGroup");
			XmlElement xmlElement5 = xmlElement4.SelectSingleNode("TextureDictionary") as XmlElement;
			if (xmlElement5 == null)
			{
				xmlElement5 = xmlDocument.CreateElement("TextureDictionary");
				xmlElement4.PrependChild(xmlElement5);
			}
			XmlNodeList? xmlNodeList4 = xmlElement5.SelectNodes("Item/Name");
			HashSet<string> hashSet2 = new HashSet<string>(((xmlNodeList4 != null) ? (from e in xmlNodeList4.OfType<XmlElement>()
				select e.InnerText) : null) ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
			foreach (int item3 in hashSet)
			{
				if (item3 < 0 || item3 >= list.Count)
				{
					continue;
				}
				XmlNodeList? xmlNodeList5 = list[item3].SelectNodes("Parameters/Item/Name");
				foreach (string item4 in ((xmlNodeList5 != null) ? (from e in xmlNodeList5.OfType<XmlElement>()
					select e.InnerText) : null) ?? Enumerable.Empty<string>())
				{
					if (!string.IsNullOrEmpty(item4) && !hashSet2.Contains(item4))
					{
						Texture texture = findTex(item4);
						if (texture != null)
						{
							StringBuilder stringBuilder = new StringBuilder();
							texture.WriteXml(stringBuilder, 0, text);
							XmlElement xmlElement6 = xmlDocument.CreateElement("Item");
							xmlElement6.InnerXml = stringBuilder.ToString();
							xmlElement5.AppendChild(xmlElement6);
							hashSet2.Add(item4);
						}
					}
				}
			}
			int num2 = RecolorLetterCards(d, at, xmlElement5, text);
			if (num2 > 0)
			{
				log?.Invoke($"молл: {name} - карточки букв закрашены ({num2})");
			}
			XmlNode xmlNode = xmlElement.SelectSingleNode("Bounds");
			if (xmlNode != null)
			{
				xmlElement.RemoveChild(xmlNode);
			}
			xmlElement.SelectSingleNode("Name").InnerText = name;
			if (stickers != null && stickers.Count > 0)
			{
				List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> lodTris = WorldTris(d, at);
				foreach (var (stickerYdr, sAt, sn) in stickers)
				{
					GraftSticker(xmlDocument, xmlElement, text, stickerYdr, sAt, sn, at, lodTris, push, stickerTex);
				}
				ArenaBuilder.SyncBucketFlags(xmlElement);
			}
			byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("дальняя копия не собралась");
			}
			return data;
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

	private static List<(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c)> WorldTris(DrawableBase d, global::System.Numerics.Vector3 at)
	{
		List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> list = new List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
		DrawableModel[] array = d.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		for (int i = 0; i < array.Length; i++)
		{
			DrawableGeometry[] array2 = array[i].Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array2)
			{
				VertexData vd = drawableGeometry?.VertexData;
				ushort[] array3 = drawableGeometry?.IndexBuffer?.Indices;
				if (vd == null || array3 == null)
				{
					continue;
				}
				for (int k = 0; k + 2 < array3.Length; k += 3)
				{
					if (array3[k] < vd.VertexCount && array3[k + 1] < vd.VertexCount && array3[k + 2] < vd.VertexCount && array3[k] != array3[k + 1] && array3[k + 1] != array3[k + 2] && array3[k] != array3[k + 2])
					{
						list.Add((P(array3[k]), P(array3[k + 1]), P(array3[k + 2])));
					}
				}
				global::System.Numerics.Vector3 P(int v)
				{
					SharpDX.Vector3 vector = vd.GetVector3(v, 0);
					return at + new global::System.Numerics.Vector3(vector.X, vector.Y, vector.Z);
				}
			}
		}
		return list;
	}

	private static void GraftSticker(XmlDocument doc, XmlElement root, string tmp, byte[] stickerYdr, global::System.Numerics.Vector3 sAt, global::System.Numerics.Vector3 sn, global::System.Numerics.Vector3 at, List<(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c)> lodTris, float push, uint maxTex)
	{
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(stickerYdr);
		if (ydrFile.Drawable == null)
		{
			return;
		}
		Texture[] array = ydrFile.Drawable.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();
		foreach (Texture texture in array)
		{
			if (texture != null && Math.Max((uint)texture.Width, (uint)texture.Height) > maxTex)
			{
				byte[] array2 = ArenaBuilder.Pixels(texture);
				int num = texture.Width;
				int num2 = texture.Height;
				while (Math.Max(num, num2) > maxTex)
				{
					(array2, num, num2) = ArenaBuilder.Half(array2, num, num2);
				}
				ArenaBuilder.Encode(texture, array2, num, num2, forceDxt: true, texture.Format == TextureFormat.D3DFMT_DXT1);
			}
		}
		global::System.Numerics.Vector3 vector = ((sn.LengthSquared() > 1E-08f) ? global::System.Numerics.Vector3.Normalize(sn) : global::System.Numerics.Vector3.UnitZ);
		List<float> list = new List<float>();
		foreach (var item in WorldTris(ydrFile.Drawable, sAt))
		{
			global::System.Numerics.Vector3 o = item.a + vector * 1f;
			float num3 = float.MaxValue;
			foreach (var (a, b, c) in lodTris)
			{
				if (RayTri(o, -vector, a, b, c, out var t) && t < 2f && t < num3)
				{
					num3 = t;
				}
			}
			list.Add((num3 < float.MaxValue) ? Math.Max(0f, 1f - num3) : 0f);
		}
		list.Sort();
		float num4 = ((list.Count == 0) ? 0f : list[(int)((double)(list.Count - 1) * 0.9)]);
		global::System.Numerics.Vector3 vector2 = sAt - at + vector * (num4 + push + 0.02f);
		XmlDocument xmlDocument = new XmlDocument();
		xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, tmp));
		XmlElement documentElement = xmlDocument.DocumentElement;
		XmlElement xmlElement = (XmlElement)root.SelectSingleNode("ShaderGroup/Shaders");
		int num5 = xmlElement.ChildNodes.OfType<XmlElement>().Count();
		XmlNodeList? xmlNodeList = documentElement.SelectNodes("ShaderGroup/Shaders/Item");
		foreach (XmlElement item2 in ((xmlNodeList != null) ? xmlNodeList.OfType<XmlElement>() : null) ?? Enumerable.Empty<XmlElement>())
		{
			xmlElement.AppendChild(doc.ImportNode(item2, deep: true));
		}
		XmlElement xmlElement2 = (XmlElement)root.SelectSingleNode("ShaderGroup");
		XmlElement xmlElement3 = xmlElement2.SelectSingleNode("TextureDictionary") as XmlElement;
		if (xmlElement3 == null)
		{
			xmlElement3 = doc.CreateElement("TextureDictionary");
			xmlElement2.PrependChild(xmlElement3);
		}
		XmlNodeList? xmlNodeList2 = documentElement.SelectNodes("ShaderGroup/TextureDictionary/Item");
		foreach (XmlElement item3 in ((xmlNodeList2 != null) ? xmlNodeList2.OfType<XmlElement>() : null) ?? Enumerable.Empty<XmlElement>())
		{
			xmlElement3.AppendChild(doc.ImportNode(item3, deep: true));
		}
		XmlElement xmlElement4 = (root.SelectSingleNode("DrawableModelsHigh/Item/Geometries") as XmlElement) ?? throw new InvalidDataException("у дальней модели нет геометрии");
		CultureInfo inv = CultureInfo.InvariantCulture;
		XmlNodeList? xmlNodeList3 = documentElement.SelectNodes("DrawableModelsHigh/Item/Geometries/Item");
		foreach (XmlElement item4 in ((xmlNodeList3 != null) ? xmlNodeList3.OfType<XmlElement>() : null) ?? Enumerable.Empty<XmlElement>())
		{
			XmlElement xmlElement5 = (XmlElement)doc.ImportNode(item4, deep: true);
			if (xmlElement5.SelectSingleNode("ShaderIndex") is XmlElement xmlElement6 && int.TryParse(xmlElement6.GetAttribute("value"), NumberStyles.Integer, inv, out var result))
			{
				xmlElement6.SetAttribute("value", (result + num5).ToString(inv));
			}
			XmlElement obj = xmlElement5.SelectSingleNode("VertexBuffer") as XmlElement;
			object obj2;
			if (obj == null)
			{
				obj2 = null;
			}
			else
			{
				XmlNode? xmlNode = obj.SelectSingleNode("Layout");
				obj2 = ((xmlNode != null) ? (from e in xmlNode.ChildNodes.OfType<XmlElement>()
					select e.Name).ToList() : null);
			}
			List<string> list2 = (List<string>)obj2;
			if (obj?.SelectSingleNode("Data") is XmlElement xmlElement7 && list2 != null)
			{
				int num6 = list2.IndexOf("Position");
				if (num6 >= 0)
				{
					global::System.Numerics.Vector3 vector3 = new global::System.Numerics.Vector3(float.MaxValue);
					global::System.Numerics.Vector3 vector4 = new global::System.Numerics.Vector3(float.MinValue);
					StringBuilder stringBuilder = new StringBuilder("\n");
					string[] array3 = xmlElement7.InnerText.Split('\n');
					for (int i = 0; i < array3.Length; i++)
					{
						string text = array3[i].Trim();
						if (text.Length != 0)
						{
							string[] array4 = text.Split("   ");
							string[] array5 = ((array4.Length == list2.Count) ? array4[num6].Split(' ', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>());
							if (array5.Length == 3)
							{
								global::System.Numerics.Vector3 value = new global::System.Numerics.Vector3(float.Parse(array5[0], inv) + vector2.X, float.Parse(array5[1], inv) + vector2.Y, float.Parse(array5[2], inv) + vector2.Z);
								vector3 = global::System.Numerics.Vector3.Min(vector3, value);
								vector4 = global::System.Numerics.Vector3.Max(vector4, value);
								array4[num6] = $"{F(value.X)} {F(value.Y)} {F(value.Z)}";
							}
							stringBuilder.Append(string.Join("   ", array4)).Append('\n');
						}
					}
					xmlElement7.InnerText = stringBuilder.ToString();
					if (vector3.X <= vector4.X)
					{
						SetBox(xmlElement5, "BoundingBoxMin", vector3, w: true);
						SetBox(xmlElement5, "BoundingBoxMax", vector4, w: true);
						GrowRootBounds(root, vector3, vector4);
					}
				}
			}
			xmlElement4.AppendChild(xmlElement5);
		}
		string F(float x)
		{
			return x.ToString("0.#######", inv);
		}
	}

	private static void SetBox(XmlElement parent, string name, global::System.Numerics.Vector3 v, bool w)
	{
		if (parent.SelectSingleNode(name) is XmlElement xmlElement)
		{
			CultureInfo invariantCulture = CultureInfo.InvariantCulture;
			xmlElement.SetAttribute("x", v.X.ToString("0.#######", invariantCulture));
			xmlElement.SetAttribute("y", v.Y.ToString("0.#######", invariantCulture));
			xmlElement.SetAttribute("z", v.Z.ToString("0.#######", invariantCulture));
			if (w)
			{
				xmlElement.SetAttribute("w", "0");
			}
		}
	}

	private static global::System.Numerics.Vector3? GetBox(XmlElement parent, string name)
	{
		if (!(parent.SelectSingleNode(name) is XmlElement xmlElement))
		{
			return null;
		}
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		if (!float.TryParse(xmlElement.GetAttribute("x"), NumberStyles.Float, invariantCulture, out var result) || !float.TryParse(xmlElement.GetAttribute("y"), NumberStyles.Float, invariantCulture, out var result2) || !float.TryParse(xmlElement.GetAttribute("z"), NumberStyles.Float, invariantCulture, out var result3))
		{
			return null;
		}
		return new global::System.Numerics.Vector3(result, result2, result3);
	}

	private static void GrowRootBounds(XmlElement root, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max)
	{
		global::System.Numerics.Vector3 value = GetBox(root, "BoundingBoxMin") ?? min;
		global::System.Numerics.Vector3 value2 = GetBox(root, "BoundingBoxMax") ?? max;
		value = global::System.Numerics.Vector3.Min(value, min);
		value2 = global::System.Numerics.Vector3.Max(value2, max);
		SetBox(root, "BoundingBoxMin", value, w: false);
		SetBox(root, "BoundingBoxMax", value2, w: false);
		SetBox(root, "BoundingSphereCenter", (value + value2) / 2f, w: false);
		if (root.SelectSingleNode("BoundingSphereRadius") is XmlElement xmlElement)
		{
			xmlElement.SetAttribute("value", ((value2 - value).Length() / 2f).ToString("0.#######", CultureInfo.InvariantCulture));
		}
	}

	internal static bool BehindPanels(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, ISet<int> panels)
	{
		(global::System.Numerics.Vector3, float)? tuple = PanelDepth(a, b, c, panels);
		if (tuple.HasValue)
		{
			(global::System.Numerics.Vector3, float) valueOrDefault = tuple.GetValueOrDefault();
			global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Cross(b - a, c - a);
			if (value.LengthSquared() > 1E-12f)
			{
				return global::System.Numerics.Vector3.Dot(global::System.Numerics.Vector3.Normalize(value), valueOrDefault.Item1) >= 0.2f;
			}
			return false;
		}
		return false;
	}

	private static List<(float lo, float hi)> PanelRanges(Wall w, int first, ISet<int> panels)
	{
		bool rightIsPlus = (w.AlongY ? (w.Sign > 0) : (w.Sign < 0));
		List<(float, float)> list = new List<(float, float)>();
		for (int i = 0; i < w.Panels; i++)
		{
			if (panels.Contains(first + i))
			{
				float val = Along((float)i / (float)w.Panels);
				float val2 = Along((float)(i + 1) / (float)w.Panels);
				list.Add((Math.Min(val, val2) - 0.02f, Math.Max(val, val2) + 0.02f));
			}
		}
		return list;
		float Along(float t)
		{
			if (!rightIsPlus)
			{
				return w.To - t * (w.To - w.From);
			}
			return w.From + t * (w.To - w.From);
		}
	}

	private static bool InBand(Wall w, List<(float lo, float hi)> ranges, global::System.Numerics.Vector3 p, out float inward)
	{
		global::System.Numerics.Vector3 vector = p - Origin;
		(float fx, float fy) tuple = ToFrame(vector.X, vector.Y);
		float item = tuple.fx;
		float item2 = tuple.fy;
		float num = (w.AlongY ? item : item2);
		float along = (w.AlongY ? item2 : item);
		inward = (num - w.Plane) * (float)(-w.Sign);
		if (inward >= 0.005f && inward <= 1f && vector.Z >= -1f && vector.Z <= 11.099999f)
		{
			return ranges.Any(((float lo, float hi) r) => along >= r.lo && along <= r.hi);
		}
		return false;
	}

	private static global::System.Numerics.Vector3 Outward(Wall w)
	{
		return ToMall(w.AlongY ? new global::System.Numerics.Vector3(w.Sign, 0f, 0f) : new global::System.Numerics.Vector3(0f, w.Sign, 0f));
	}

	private static (global::System.Numerics.Vector3 outward, float depth)? PanelDepth(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, ISet<int> panels)
	{
		int num = 0;
		Wall[] walls = Walls;
		foreach (Wall wall in walls)
		{
			List<(float, float)> list = PanelRanges(wall, num, panels);
			num += wall.Panels;
			if (list.Count == 0)
			{
				continue;
			}
			bool flag = true;
			float num2 = float.MaxValue;
			global::System.Numerics.Vector3[] array = new global::System.Numerics.Vector3[3] { a, b, c };
			foreach (global::System.Numerics.Vector3 p in array)
			{
				if (!InBand(wall, list, p, out var inward))
				{
					flag = false;
					break;
				}
				num2 = Math.Min(num2, inward);
			}
			if (flag)
			{
				return (Outward(wall), num2);
			}
		}
		return null;
	}

	private static float? PanelCap(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, global::System.Numerics.Vector3 n, ISet<int> panels)
	{
		float? num = null;
		global::System.Numerics.Vector3[] array = new global::System.Numerics.Vector3[7]
		{
			a,
			b,
			c,
			(a + b) / 2f,
			(b + c) / 2f,
			(c + a) / 2f,
			(a + b + c) / 3f
		};
		int num2 = 0;
		Wall[] walls = Walls;
		foreach (Wall wall in walls)
		{
			List<(float, float)> list = PanelRanges(wall, num2, panels);
			num2 += wall.Panels;
			if (list.Count == 0)
			{
				continue;
			}
			float num3 = global::System.Numerics.Vector3.Dot(n, Outward(wall));
			if (num3 < 0.2f)
			{
				continue;
			}
			float num4 = float.MaxValue;
			global::System.Numerics.Vector3[] array2 = array;
			foreach (global::System.Numerics.Vector3 p in array2)
			{
				if (InBand(wall, list, p, out var inward))
				{
					num4 = Math.Min(num4, inward);
				}
			}
			if (num4 < float.MaxValue)
			{
				num = Math.Min(num ?? float.MaxValue, (num4 - 0.01f) / num3);
			}
		}
		return num;
	}

	internal static float? CladdingShift(global::System.Numerics.Vector3 c, global::System.Numerics.Vector3 n, ISet<int> panels)
	{
		int num = 0;
		Wall[] walls = Walls;
		foreach (Wall wall in walls)
		{
			List<(float, float)> list = PanelRanges(wall, num, panels);
			num += wall.Panels;
			if (list.Count != 0 && !(global::System.Numerics.Vector3.Dot(n, Outward(wall)) < 0.9f))
			{
				global::System.Numerics.Vector3 vector = c - Origin;
				(float fx, float fy) tuple = ToFrame(vector.X, vector.Y);
				float item = tuple.fx;
				float item2 = tuple.fy;
				float num2 = (wall.AlongY ? item : item2);
				float along = (wall.AlongY ? item2 : item);
				float num3 = (num2 - wall.Plane) * (float)(-wall.Sign);
				if (num3 >= -0.12f && num3 <= 0.02f && vector.Z >= -1f && vector.Z <= 11.099999f && list.Any(((float lo, float hi) r) => along >= r.lo && along <= r.hi))
				{
					return GameOut(wall);
				}
			}
		}
		return null;
	}

	private static Dictionary<int, bool> PanelOpacity(byte[] wallYdr, ISet<int> panels)
	{
		Dictionary<int, bool> dictionary = panels.ToDictionary((int k) => k, (int _) => false);
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(wallYdr);
		Texture texture = ydrFile.Drawable?.ShaderGroup?.TextureDictionary?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, "miami_megamall_wall_t0", StringComparison.OrdinalIgnoreCase));
		if (texture == null)
		{
			return dictionary;
		}
		byte[] array = ArenaBuilder.Pixels(texture);
		int width = texture.Width;
		int height = texture.Height;
		foreach (int panel in panels)
		{
			int num = Walls.Length + panel;
			if (num < 0 || num >= Zones.Count)
			{
				continue;
			}
			double[] rect = Zones[num].Rect;
			int num2 = (int)Math.Ceiling(rect[0] * (double)width);
			int num3 = Math.Min(width, (int)Math.Floor(rect[2] * (double)width));
			int num4 = (int)Math.Ceiling(rect[1] * (double)height);
			int num5 = Math.Min(height, (int)Math.Floor(rect[3] * (double)height));
			bool flag = false;
			bool flag2 = true;
			for (int num6 = num4; (num6 < num5) & flag2; num6++)
			{
				for (int num7 = num2; num7 < num3; num7++)
				{
					flag = true;
					if (array[(num6 * width + num7) * 4 + 3] < 250)
					{
						flag2 = false;
						break;
					}
				}
			}
			dictionary[panel] = flag & flag2;
		}
		return dictionary;
	}

	internal static HashSet<int> WallPanels(string dir)
	{
		HashSet<int> hashSet = new HashSet<int>();
		string path = Path.Combine(dir, "miami_megamall_wall.ydr");
		if (!File.Exists(path))
		{
			return hashSet;
		}
		try
		{
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(File.ReadAllBytes(path));
			DrawableModel[] array = ydrFile.Drawable?.DrawableModels?.High ?? Array.Empty<DrawableModel>();
			for (int i = 0; i < array.Length; i++)
			{
				DrawableGeometry[] array2 = array[i].Geometries ?? Array.Empty<DrawableGeometry>();
				for (int j = 0; j < array2.Length; j++)
				{
					ushort[] array3 = array2[j]?.IndexBuffer?.Indices ?? Array.Empty<ushort>();
					foreach (ushort num in array3)
					{
						hashSet.Add(num / 4);
					}
				}
			}
		}
		catch
		{
		}
		return hashSet;
	}

	private static int RecolorLetterCards(Drawable d, global::System.Numerics.Vector3 at, XmlElement td, string tmp)
	{
		ShaderFX[] array = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		List<(string, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector2, global::System.Numerics.Vector2, global::System.Numerics.Vector2, global::System.Numerics.Vector3, bool)> list = new List<(string, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector2, global::System.Numerics.Vector2, global::System.Numerics.Vector2, global::System.Numerics.Vector3, bool)>();
		DrawableModel[] array2 = d.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		for (int i = 0; i < array2.Length; i++)
		{
			DrawableGeometry[] array3 = array2[i].Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array3)
			{
				string text = ArenaSceneExporter.ShaderParams((drawableGeometry != null && drawableGeometry.ShaderID < array.Length) ? array[drawableGeometry.ShaderID] : null).Tex("DiffuseSampler");
				if (string.IsNullOrEmpty(text) || !MappingLodBaker.ReadGeometry(drawableGeometry, out global::System.Numerics.Vector3[] pos, out global::System.Numerics.Vector2[] uv, out int[] idx, out global::System.Numerics.Vector3[] _))
				{
					continue;
				}
				for (int k = 0; k + 2 < idx.Length; k += 3)
				{
					global::System.Numerics.Vector3 vector = at + pos[idx[k]];
					global::System.Numerics.Vector3 vector2 = at + pos[idx[k + 1]];
					global::System.Numerics.Vector3 vector3 = at + pos[idx[k + 2]];
					global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Cross(vector2 - vector, vector3 - vector);
					if (!(value.LengthSquared() < 1E-12f))
					{
						list.Add((text, vector, vector2, vector3, uv[idx[k]], uv[idx[k + 1]], uv[idx[k + 2]], global::System.Numerics.Vector3.Normalize(value), IsLetterCard(vector, vector2, vector3)));
					}
				}
			}
		}
		Dictionary<string, List<(global::System.Numerics.Vector2, global::System.Numerics.Vector2, global::System.Numerics.Vector2)>> dictionary = new Dictionary<string, List<(global::System.Numerics.Vector2, global::System.Numerics.Vector2, global::System.Numerics.Vector2)>>(StringComparer.OrdinalIgnoreCase);
		foreach (var item8 in list.Where(((string tex, global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, global::System.Numerics.Vector2 ta, global::System.Numerics.Vector2 tb, global::System.Numerics.Vector2 tc, global::System.Numerics.Vector3 n, bool card) x) => x.card))
		{
			global::System.Numerics.Vector3 vector4 = (item8.Item2 + item8.Item3 + item8.Item4) / 3f + item8.Item8 * 0.01f;
			float num = float.MaxValue;
			global::System.Numerics.Vector2 item = default;
			foreach (var item9 in list)
			{
				if (!item9.Item9 && item9.Item1.Equals(item8.Item1, StringComparison.OrdinalIgnoreCase) && !(global::System.Numerics.Vector3.Dot(item9.Item8, item8.Item8) < 0.7f) && RayTri(vector4, -item8.Item8, item9.Item2, item9.Item3, item9.Item4, out var t) && !(t > 1f) && !(t >= num))
				{
					num = t;
					global::System.Numerics.Vector3 vector5 = Bary3(vector4 - item8.Item8 * t, item9.Item2, item9.Item3, item9.Item4);
					item = item9.Item5 * vector5.X + item9.Item6 * vector5.Y + item9.Item7 * vector5.Z;
				}
			}
			if (num != float.MaxValue)
			{
				global::System.Numerics.Vector2 item2 = global::System.Numerics.Vector2.Min(item8.Item5, global::System.Numerics.Vector2.Min(item8.Item6, item8.Item7));
				global::System.Numerics.Vector2 item3 = global::System.Numerics.Vector2.Max(item8.Item5, global::System.Numerics.Vector2.Max(item8.Item6, item8.Item7));
				if (!dictionary.TryGetValue(item8.Item1, out var value2))
				{
					value2 = (dictionary[item8.Item1] = new List<(global::System.Numerics.Vector2, global::System.Numerics.Vector2, global::System.Numerics.Vector2)>());
				}
				value2.Add((item2, item3, item));
			}
		}
		int num2 = 0;
		foreach (KeyValuePair<string, List<(global::System.Numerics.Vector2, global::System.Numerics.Vector2, global::System.Numerics.Vector2)>> item10 in dictionary)
		{
			var (tex, list4) = item10;
			XmlNodeList? xmlNodeList = td.SelectNodes("Item");
			string text3 = ((xmlNodeList != null) ? xmlNodeList.OfType<XmlElement>().FirstOrDefault((XmlElement it) => string.Equals(it.SelectSingleNode("Name")?.InnerText, tex, StringComparison.OrdinalIgnoreCase)) : null)?.SelectSingleNode("FileName")?.InnerText;
			if (string.IsNullOrEmpty(text3) || !File.Exists(Path.Combine(tmp, text3)))
			{
				continue;
			}
			string path = Path.Combine(tmp, text3);
			Texture texture = DDSIO.GetTexture(File.ReadAllBytes(path));
			if (texture == null)
			{
				continue;
			}
			byte[] array4 = ArenaBuilder.Pixels(texture);
			int w = texture.Width;
			int h = texture.Height;
			foreach (var item11 in list4)
			{
				global::System.Numerics.Vector2 item4 = item11.Item1;
				global::System.Numerics.Vector2 item5 = item11.Item2;
				(int, int) tuple = Px(item11.Item3);
				int item6 = tuple.Item1;
				int item7 = tuple.Item2;
				int num3 = 0;
				int num4 = 0;
				int num5 = 0;
				int num6 = 0;
				for (int num7 = -1; num7 <= 1; num7++)
				{
					for (int num8 = -1; num8 <= 1; num8++)
					{
						int num9 = Math.Clamp(item6 + num8, 0, w - 1);
						int num10 = (Math.Clamp(item7 + num7, 0, h - 1) * w + num9) * 4;
						num3 += array4[num10];
						num4 += array4[num10 + 1];
						num5 += array4[num10 + 2];
						num6++;
					}
				}
				int num11 = Math.Max(0, (int)MathF.Floor(item4.X * (float)w) - 1);
				int num12 = Math.Min(w - 1, (int)MathF.Ceiling(item5.X * (float)w) + 1);
				int num13 = Math.Max(0, (int)MathF.Floor(item4.Y * (float)h) - 1);
				int num14 = Math.Min(h - 1, (int)MathF.Ceiling(item5.Y * (float)h) + 1);
				if (item4.X < -0.01f || item4.Y < -0.01f || item5.X > 1.01f || item5.Y > 1.01f || (num12 - num11) * (num14 - num13) > w * h / 4)
				{
					continue;
				}
				for (int num15 = num13; num15 <= num14; num15++)
				{
					for (int num16 = num11; num16 <= num12; num16++)
					{
						int num17 = (num15 * w + num16) * 4;
						array4[num17] = (byte)(num3 / num6);
						array4[num17 + 1] = (byte)(num4 / num6);
						array4[num17 + 2] = (byte)(num5 / num6);
					}
				}
				num2++;
			}
			ArenaBuilder.Encode(texture, array4, w, h, forceDxt: true, texture.Format == TextureFormat.D3DFMT_DXT1);
			File.WriteAllBytes(path, DDSIO.GetDDSFile(texture));
			(int, int) Px(global::System.Numerics.Vector2 vector6)
			{
				return ((int)MathF.Floor((vector6.X - MathF.Floor(vector6.X)) * (float)w), (int)MathF.Floor((vector6.Y - MathF.Floor(vector6.Y)) * (float)h));
			}
		}
		return num2;
	}

	private static (global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi) VertexBounds(DrawableBase d)
	{
		global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(float.MaxValue);
		global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(float.MinValue);
		DrawableModel[] array = d.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		for (int i = 0; i < array.Length; i++)
		{
			DrawableGeometry[] array2 = array[i].Geometries ?? Array.Empty<DrawableGeometry>();
			for (int j = 0; j < array2.Length; j++)
			{
				VertexData vertexData = array2[j]?.VertexData;
				if (vertexData != null)
				{
					for (int k = 0; k < vertexData.VertexCount; k++)
					{
						SharpDX.Vector3 vector3 = vertexData.GetVector3(k, 0);
						global::System.Numerics.Vector3 value = new global::System.Numerics.Vector3(vector3.X, vector3.Y, vector3.Z);
						vector = global::System.Numerics.Vector3.Min(vector, value);
						vector2 = global::System.Numerics.Vector3.Max(vector2, value);
					}
				}
			}
		}
		if (!(vector.X <= vector2.X))
		{
			return (lo: new global::System.Numerics.Vector3(d.BoundingBoxMin.X, d.BoundingBoxMin.Y, d.BoundingBoxMin.Z), hi: new global::System.Numerics.Vector3(d.BoundingBoxMax.X, d.BoundingBoxMax.Y, d.BoundingBoxMax.Z));
		}
		return (lo: vector, hi: vector2);
	}

	private static global::System.Numerics.Vector3 Bary3(global::System.Numerics.Vector3 p, global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c)
	{
		global::System.Numerics.Vector3 vector = b - a;
		global::System.Numerics.Vector3 vector2 = c - a;
		global::System.Numerics.Vector3 vector3 = p - a;
		float num = global::System.Numerics.Vector3.Dot(vector, vector);
		float num2 = global::System.Numerics.Vector3.Dot(vector, vector2);
		float num3 = global::System.Numerics.Vector3.Dot(vector2, vector2);
		float num4 = global::System.Numerics.Vector3.Dot(vector3, vector);
		float num5 = global::System.Numerics.Vector3.Dot(vector3, vector2);
		float num6 = num * num3 - num2 * num2;
		if (MathF.Abs(num6) < 1E-12f)
		{
			return new global::System.Numerics.Vector3(1f, 0f, 0f);
		}
		float num7 = (num3 * num4 - num2 * num5) / num6;
		float num8 = (num * num5 - num2 * num4) / num6;
		return new global::System.Numerics.Vector3(1f - num7 - num8, num7, num8);
	}

	private static bool IsLetterCard(global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c)
	{
		global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Cross(b - a, c - a);
		if (value.LengthSquared() < 1E-12f)
		{
			return false;
		}
		value = global::System.Numerics.Vector3.Normalize(value);
		Wall wall = Walls[0];
		if (ToFrame(value.X, value.Y).fx * (float)wall.Sign < 0.7f)
		{
			return false;
		}
		global::System.Numerics.Vector3[] array = new global::System.Numerics.Vector3[3] { a, b, c };
		for (int i = 0; i < array.Length; i++)
		{
			global::System.Numerics.Vector3 vector = array[i] - Origin;
			(float fx, float fy) tuple = ToFrame(vector.X, vector.Y);
			float item = tuple.fx;
			float item2 = tuple.fy;
			float num = (item - wall.Plane) * (float)(-wall.Sign);
			if (item2 < 22.8f || item2 > 38.3f || vector.Z < 3.5f || vector.Z > 10.2f || num < -0.3f || num > 0.3f)
			{
				return false;
			}
		}
		return true;
	}

	private static bool TrimToRegion(XmlElement g, global::System.Numerics.Vector3 at, (global::System.Numerics.Vector3 lo, global::System.Numerics.Vector3 hi)? region, Func<global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, bool>? drop, ref int dropped)
	{
		XmlElement obj = g.SelectSingleNode("VertexBuffer") as XmlElement;
		object obj2;
		if (obj == null)
		{
			obj2 = null;
		}
		else
		{
			XmlNode? xmlNode = obj.SelectSingleNode("Layout");
			obj2 = ((xmlNode != null) ? (from e in xmlNode.ChildNodes.OfType<XmlElement>()
				select e.Name).ToList() : null);
		}
		List<string> list = (List<string>)obj2;
		XmlElement xmlElement = obj?.SelectSingleNode("Data") as XmlElement;
		XmlElement xmlElement2 = g.SelectSingleNode("IndexBuffer/Data") as XmlElement;
		if (list == null || xmlElement == null || xmlElement2 == null)
		{
			return false;
		}
		int num = list.IndexOf("Position");
		if (num < 0)
		{
			return false;
		}
		CultureInfo inv = CultureInfo.InvariantCulture;
		List<global::System.Numerics.Vector3> list2 = new List<global::System.Numerics.Vector3>();
		string[] array = xmlElement.InnerText.Split('\n');
		for (int num2 = 0; num2 < array.Length; num2++)
		{
			string text = array[num2].Trim();
			if (text.Length != 0)
			{
				string[] array2 = text.Split("   ");
				string[] array3 = ((array2.Length == list.Count) ? array2[num].Split(' ', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>());
				list2.Add((array3.Length == 3 && float.TryParse(array3[0], NumberStyles.Float, inv, out var result) && float.TryParse(array3[1], NumberStyles.Float, inv, out var result2) && float.TryParse(array3[2], NumberStyles.Float, inv, out var result3)) ? new global::System.Numerics.Vector3(result, result2, result3) : new global::System.Numerics.Vector3(float.NaN));
			}
		}
		int[] array4 = (from s in xmlElement2.InnerText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
			select (!int.TryParse(s, NumberStyles.Integer, inv, out var result4)) ? (-1) : result4).ToArray();
		StringBuilder stringBuilder = new StringBuilder();
		int num3 = 0;
		int num4 = 0;
		for (int num5 = 0; num5 + 2 < array4.Length; num5 += 3)
		{
			num4++;
			if (array4[num5] < 0 || array4[num5 + 1] < 0 || array4[num5 + 2] < 0 || array4[num5] >= list2.Count || array4[num5 + 1] >= list2.Count || array4[num5 + 2] >= list2.Count)
			{
				continue;
			}
			global::System.Numerics.Vector3 vector = at + list2[array4[num5]];
			global::System.Numerics.Vector3 vector2 = at + list2[array4[num5 + 1]];
			global::System.Numerics.Vector3 vector3 = at + list2[array4[num5 + 2]];
			global::System.Numerics.Vector3 vector4 = (vector + vector2 + vector3) / 3f;
			if (region.HasValue)
			{
				(global::System.Numerics.Vector3, global::System.Numerics.Vector3) valueOrDefault = region.GetValueOrDefault();
				if (!(vector4.X >= valueOrDefault.Item1.X) || !(vector4.Y >= valueOrDefault.Item1.Y) || !(vector4.Z >= valueOrDefault.Item1.Z) || !(vector4.X <= valueOrDefault.Item2.X) || !(vector4.Y <= valueOrDefault.Item2.Y) || !(vector4.Z <= valueOrDefault.Item2.Z))
				{
					continue;
				}
			}
			if (drop != null && drop(vector, vector2, vector3))
			{
				dropped++;
				continue;
			}
			if (stringBuilder.Length > 0)
			{
				stringBuilder.Append(' ');
			}
			stringBuilder.Append(array4[num5]).Append(' ').Append(array4[num5 + 1])
				.Append(' ')
				.Append(array4[num5 + 2]);
			num3++;
		}
		if (num3 == 0)
		{
			return false;
		}
		if (num3 != num4)
		{
			xmlElement2.InnerText = stringBuilder.ToString();
		}
		return true;
	}

	public static List<Placed> Finish(ArenaBase b, ArenaRecipe r, string outDir, ArenaBuilder.Report rep, Dictionary<string, List<string>>? texIndex = null)
	{
		List<Placed> list = new List<Placed>();
		string path = Path.Combine(outDir, "miami_megamall_wall.ydr");
		HashSet<int> hashSet = new HashSet<int>();
		bool value2;
		foreach (KeyValuePair<string, ArenaTexEdit> texture in r.Textures)
		{
			texture.Deconstruct(out var key, out var value);
			string key2 = key;
			ArenaTexEdit arenaTexEdit = value;
			key = arenaTexEdit.Mode;
			value2 = ((key == "fill" || key == "image") ? true : false);
			if (!value2)
			{
				continue;
			}
			Zone z = ZoneOfKey(key2);
			if ((object)z == null)
			{
				continue;
			}
			foreach (Zone item4 in Zones.Where((Zone x) => x.Panel >= 0 && x.WallId == z.WallId && (z.Panel < 0 || x.Panel == z.Panel)))
			{
				hashSet.Add(item4.Number - Walls.Length - 1);
			}
		}
		if (File.Exists(path) && hashSet.Count == 0)
		{
			File.Delete(path);
			rep.Files.RemoveAll((string f) => f.Equals("miami_megamall_wall.ydr", StringComparison.OrdinalIgnoreCase));
		}
		if (File.Exists(path))
		{
			try
			{
				File.WriteAllBytes(path, TrimWall(File.ReadAllBytes(path), hashSet));
			}
			catch (Exception ex)
			{
				rep.Warnings.Add("молл: обшивка без пустых панелей - " + ex.Message);
			}
		}
		HashSet<int> hashSet2 = new HashSet<int>();
		if (File.Exists(path))
		{
			try
			{
				foreach (KeyValuePair<int, bool> item5 in PanelOpacity(File.ReadAllBytes(path), hashSet))
				{
					item5.Deconstruct(out var key3, out value2);
					int item = key3;
					if (value2)
					{
						hashSet2.Add(item);
					}
				}
			}
			catch (Exception ex2)
			{
				rep.Warnings.Add("молл: прозрачность обшивки - " + ex2.Message);
			}
			try
			{
				File.WriteAllBytes(path, SolidWall(File.ReadAllBytes(path), !hashSet.All(hashSet2.Contains)));
			}
			catch (Exception ex3)
			{
				rep.Warnings.Add("молл: обшивка шейдером default - " + ex3.Message);
			}
			(bool ok, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max) tuple = BoundsOf(File.ReadAllBytes(path));
			global::System.Numerics.Vector3 item2 = tuple.min;
			global::System.Numerics.Vector3 item3 = tuple.max;
			Placed placed = new Placed
			{
				Name = "miami_megamall_wall",
				Min = item2,
				Max = item3,
				LodDist = 800f
			};
			placed.At.Add((Origin, global::System.Numerics.Quaternion.Identity));
			list.Add(placed);
		}
		try
		{
			list.AddRange(SurfaceCopies(b, r, outDir, rep, hashSet2, File.Exists(path) ? hashSet : null));
		}
		catch (Exception ex4)
		{
			rep.Warnings.Add("молл: копии поверхностей - " + ex4.Message);
		}
		try
		{
			list.AddRange(ClothCopies(b, r, outDir, rep, texIndex ?? ArenaBuilder.TextureIndex(b)));
		}
		catch (Exception ex5)
		{
			rep.Warnings.Add("молл: копии навесов - " + ex5.Message);
		}
		return list;
	}

	public static List<Placed> ClothCopies(ArenaBase b, ArenaRecipe r, string outDir, ArenaBuilder.Report rep, Dictionary<string, List<string>> texIndex)
	{
		List<Placed> list = new List<Placed>();
		List<Texture> list2 = new List<Texture>();
		Dictionary<string, YtdFile?> ytds = new Dictionary<string, YtdFile>(StringComparer.OrdinalIgnoreCase);
		string[] core = MappingLocations.MegaMall.Core;
		foreach (string text in core)
		{
			string text2 = text + ".yft";
			if (!b.Has(text2) || r.Hidden.Contains(text, StringComparer.OrdinalIgnoreCase))
			{
				continue;
			}
			HashSet<string> edited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var (key, e) in r.Textures)
			{
				if (VisibleEdit(e))
				{
					var (item, text4) = ArenaBuilder.SplitKey(ArenaBuilder.BaseName(key));
					if (text4 == null || text4.Equals(text, StringComparison.OrdinalIgnoreCase))
					{
						edited.Add(item);
					}
				}
			}
			if (edited.Count == 0)
			{
				continue;
			}
			string path = Path.Combine(outDir, text2);
			byte[] array = (File.Exists(path) ? File.ReadAllBytes(path) : b.Read(text2));
			if (array == null)
			{
				continue;
			}
			YftFile yftFile = new YftFile();
			yftFile.Load(array);
			if (!ArenaBuilder.IsCloth(yftFile.Fragment))
			{
				continue;
			}
			List<DrawableBase> list3 = ArenaBuilder.FragmentDrawables(yftFile.Fragment);
			EnvironmentCloth[] array2 = yftFile.Fragment.Cloths?.data_items ?? Array.Empty<EnvironmentCloth>();
			for (int j = 0; j < array2.Length; j++)
			{
				FragDrawable fragDrawable = array2[j]?.Drawable;
				if (fragDrawable != null && !list3.Contains(fragDrawable))
				{
					list3.Add(fragDrawable);
				}
			}
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			HashSet<string> own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (DrawableBase item2 in list3)
			{
				ShaderFX[] array3 = item2.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
				for (int j = 0; j < array3.Length; j++)
				{
					ShaderParameter[] array4 = array3[j]?.ParametersList?.Parameters ?? Array.Empty<ShaderParameter>();
					for (int k = 0; k < array4.Length; k++)
					{
						if (array4[k]?.Data is TextureBase { Name: not null } textureBase)
						{
							hashSet.Add(textureBase.Name);
						}
					}
				}
				Texture[] array5 = item2.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();
				foreach (Texture texture in array5)
				{
					if (texture != null && texture.Name != null)
					{
						own.Add(texture.Name);
					}
				}
			}
			List<string> list4 = hashSet.Where((string tn) => !own.Contains(tn)).ToList();
			if (!list4.Any((string tn) => edited.Contains(tn) && Find(tn, built: true) != null))
			{
				continue;
			}
			List<Texture> list5 = new List<Texture>();
			foreach (string item3 in list4)
			{
				Texture texture2 = Find(item3, built: true) ?? Find(item3, built: false);
				if (texture2 != null)
				{
					list5.Add(texture2);
					continue;
				}
				rep.Warnings.Add("молл: копия навеса " + text + " - нет текстуры " + item3);
				list5 = null;
				break;
			}
			if (list5 == null)
			{
				continue;
			}
			uint h = JenkHash.GenHash(text.ToLowerInvariant());
			if (!b.Archetypes.TryGetValue(h, out Archetype value))
			{
				rep.Warnings.Add("молл: копия навеса " + text + " - нет архетипа");
				continue;
			}
			CBaseArchetypeDef baseArchetypeDef = value._BaseArchetypeDef;
			string text5 = CopyName(text);
			Placed placed = new Placed
			{
				Name = text5,
				Min = new global::System.Numerics.Vector3(baseArchetypeDef.bbMin.X, baseArchetypeDef.bbMin.Y, baseArchetypeDef.bbMin.Z),
				Max = new global::System.Numerics.Vector3(baseArchetypeDef.bbMax.X, baseArchetypeDef.bbMax.Y, baseArchetypeDef.bbMax.Z),
				LodDist = ((baseArchetypeDef.lodDist > 0f) ? baseArchetypeDef.lodDist : 134f),
				Txd = JenkHash.GenHash("miami_mm_cloth"),
				Like = baseArchetypeDef,
				Replaces = text
			};
			foreach (ArenaEntity item4 in b.Outside.Where((ArenaEntity arenaEntity) => arenaEntity.ArchetypeHash == h))
			{
				placed.At.Add((item4.Position, (item4.Orientation == global::System.Numerics.Quaternion.Identity) ? global::System.Numerics.Quaternion.Identity : global::System.Numerics.Quaternion.Inverse(item4.Orientation)));
			}
			if (placed.At.Count == 0)
			{
				rep.Warnings.Add("молл: нет экземпляров " + text);
				continue;
			}
			foreach (Texture t in list5)
			{
				if (!list2.Any((Texture x) => x.Name.Equals(t.Name, StringComparison.OrdinalIgnoreCase)))
				{
					list2.Add(t);
				}
			}
			File.WriteAllBytes(Path.Combine(outDir, text5 + ".yft"), array);
			if (!rep.Files.Contains(text5 + ".yft", StringComparer.OrdinalIgnoreCase))
			{
				rep.Files.Add(text5 + ".yft");
			}
			list.Add(placed);
		}
		if (list.Count == 0)
		{
			return list;
		}
		TextureDictionary textureDictionary = new TextureDictionary();
		textureDictionary.BuildFromTextureList(list2);
		File.WriteAllBytes(Path.Combine(outDir, "miami_mm_cloth.ytd"), new YtdFile
		{
			TextureDict = textureDictionary
		}.Save());
		if (!rep.Files.Contains("miami_mm_cloth.ytd", StringComparer.OrdinalIgnoreCase))
		{
			rep.Files.Add("miami_mm_cloth.ytd");
		}
		return list;
		Texture? Find(string tn, bool built)
		{
			if (!texIndex.TryGetValue(tn, out List<string> value2))
			{
				return null;
			}
			foreach (string item5 in from f in value2
				where f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)
				orderby (!f.Contains("+hi", StringComparison.OrdinalIgnoreCase)) ? 1 : 0
				select f)
			{
				string path2 = Path.Combine(outDir, item5);
				if (!built || File.Exists(path2))
				{
					if (!ytds.TryGetValue(item5, out YtdFile value3))
					{
						byte[] array6 = (File.Exists(path2) ? File.ReadAllBytes(path2) : b.Read(item5));
						if (array6 != null)
						{
							value3 = new YtdFile();
							value3.Load(array6);
						}
						ytds[item5] = value3;
					}
					Texture texture3 = value3?.TextureDict?.Textures?.data_items?.FirstOrDefault((Texture texture4) => texture4 != null && texture4.Name != null && texture4.Name.Equals(tn, StringComparison.OrdinalIgnoreCase));
					if (texture3 != null)
					{
						return texture3;
					}
				}
			}
			return null;
		}
	}

	public static List<Placed> HideReplaced(ArenaBase b, string outDir, List<Placed> placed, ArenaBuilder.Report rep)
	{
		HashSet<string> failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in placed.Select((Placed placed2) => placed2.Replaces).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
		{
			string text = item + ".yft";
			string path = Path.Combine(outDir, text);
			try
			{
				byte[] src = (File.Exists(path) ? File.ReadAllBytes(path) : (b.Read(text) ?? throw new InvalidDataException("нет файла")));
				File.WriteAllBytes(path, ArenaBuilder.HiddenYft(src));
				if (!rep.Files.Contains(text, StringComparer.OrdinalIgnoreCase))
				{
					rep.Files.Add(text);
				}
			}
			catch (Exception ex)
			{
				rep.Warnings.Add("молл: навес " + item + " не спрятан, копия снята - " + ex.Message);
				failed.Add(item);
			}
		}
		if (failed.Count == 0)
		{
			return placed;
		}
		foreach (Placed p in placed.Where((Placed placed2) => placed2.Replaces != null && failed.Contains(placed2.Replaces)))
		{
			try
			{
				File.Delete(Path.Combine(outDir, p.Name + ".yft"));
			}
			catch
			{
			}
			rep.Files.RemoveAll((string f) => f.Equals(p.Name + ".yft", StringComparison.OrdinalIgnoreCase));
		}
		return placed.Where((Placed placed2) => placed2.Replaces == null || !failed.Contains(placed2.Replaces)).ToList();
	}

	public static Dictionary<string, byte[]> ForMajestic(string baseFilesDir, IReadOnlyDictionary<string, byte[]> kept, Dictionary<string, byte[]> mod, Action<string>? log = null)
	{
		ArenaBase plain = ArenaBase.OpenFolder(baseFilesDir);
		ArenaBase arenaBase = ArenaBase.OpenFolder(baseFilesDir, kept);
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(mod, StringComparer.OrdinalIgnoreCase);
		YtypFile ytypFile = new YtypFile
		{
			Name = MappingWorkBuilder.YtypName("megamall")
		};
		ytypFile._CMapTypes.name = JenkHash.GenHash("miami_megamall");
		int num = 0;
		Dictionary<uint, Archetype> dictionary2 = new Dictionary<uint, Archetype>();
		foreach (string item2 in mod.Keys.Where((string n) => n.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase) && !plain.Has(n)).ToList())
		{
			YtypFile ytypFile2 = new YtypFile();
			try
			{
				ytypFile2.Load(mod[item2]);
			}
			catch
			{
				continue;
			}
			HashSet<uint> hashSet = new HashSet<uint>(from n in mod.Keys
				where n.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".yft", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase)
				select JenkHash.GenHash(Path.GetFileNameWithoutExtension(n).ToLowerInvariant()));
			Archetype[] array = ytypFile2.AllArchetypes ?? Array.Empty<Archetype>();
			foreach (Archetype archetype in array)
			{
				if (!(archetype is MloArchetype))
				{
					CBaseArchetypeDef baseArchetypeDef = archetype._BaseArchetypeDef;
					if (baseArchetypeDef.assetName.Hash != baseArchetypeDef.name.Hash && hashSet.Contains(baseArchetypeDef.name.Hash) && !hashSet.Contains(baseArchetypeDef.assetName.Hash))
					{
						baseArchetypeDef.assetName = baseArchetypeDef.name;
					}
					Archetype archetype2 = ytypFile.AddArchetype();
					archetype2._BaseArchetypeDef = baseArchetypeDef;
					dictionary2[baseArchetypeDef.name.Hash] = archetype2;
					num++;
				}
			}
			dictionary.Remove(item2);
			log?.Invoke("молл: " + item2 + " -> " + ytypFile.Name);
		}
		YmapFile ymapFile = new YmapFile
		{
			Name = "miami_megamall.ymap"
		};
		ymapFile._CMapData.name = JenkHash.GenHash("miami_megamall");
		int num3 = 0;
		foreach (string item3 in mod.Keys.Where((string n) => n.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase) && plain.Has(n)).ToList())
		{
			YmapFile ymapFile2 = new YmapFile();
			try
			{
				ymapFile2.Load(mod[item3]);
			}
			catch
			{
				continue;
			}
			YmapEntityDef[] array2 = ymapFile2.AllEntities ?? Array.Empty<YmapEntityDef>();
			foreach (YmapEntityDef obj3 in array2)
			{
				CEntityDef def = obj3._CEntityDef;
				if (obj3.MloInstance == null && dictionary2.TryGetValue(def.archetypeName.Hash, out var value))
				{
					def.parentIndex = -1;
					def.numChildren = 0u;
					def.guid = JenkHash.GenHash($"miami_{"megamall"}_{item3}_{num3}");
					if (def.lodLevel != rage__eLodType.LODTYPES_DEPTH_ORPHANHD)
					{
						def.lodLevel = rage__eLodType.LODTYPES_DEPTH_ORPHANHD;
					}
					YmapEntityDef ymapEntityDef = new YmapEntityDef(ymapFile, ymapFile.AllEntities?.Length ?? 0, ref def);
					ymapEntityDef.SetArchetype(value);
					ymapFile.AddEntity(ymapEntityDef);
					num3++;
				}
			}
			if (num3 > 0)
			{
				log?.Invoke("молл: свои модели из " + item3 + " -> " + ymapFile.Name);
			}
		}
		Dictionary<string, List<double[]>> letters = LetterParts(arenaBase);
		string[] core = MappingLocations.MegaMall.Core;
		foreach (string text in core)
		{
			if (text.Equals("miami_megamall_wall", StringComparison.OrdinalIgnoreCase) || NoCopyModels.Contains(text))
			{
				continue;
			}
			try
			{
				(byte[], uint)? tuple = RedrawnCopy(plain, arenaBase, kept, text, letters, log);
				if (!tuple.HasValue)
				{
					continue;
				}
				(byte[], uint) value2 = tuple.Value;
				byte[] item = value2.Item1;
				uint h = value2.Item2;
				string text2 = CopyName(text);
				dictionary[text2 + ".ydr"] = item;
				plain.Archetypes.TryGetValue(h, out Archetype value3);
				CBaseArchetypeDef? cBaseArchetypeDef = value3?._BaseArchetypeDef;
				(bool ok, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max) tuple2 = BoundsOf(item);
				global::System.Numerics.Vector3 min = tuple2.min;
				global::System.Numerics.Vector3 max = tuple2.max;
				if (cBaseArchetypeDef.HasValue)
				{
					CBaseArchetypeDef valueOrDefault = cBaseArchetypeDef.GetValueOrDefault();
					min = new global::System.Numerics.Vector3(valueOrDefault.bbMin.X, valueOrDefault.bbMin.Y, valueOrDefault.bbMin.Z) - new global::System.Numerics.Vector3(0.1f);
					max = new global::System.Numerics.Vector3(valueOrDefault.bbMax.X, valueOrDefault.bbMax.Y, valueOrDefault.bbMax.Z) + new global::System.Numerics.Vector3(0.1f);
				}
				float? num4 = cBaseArchetypeDef?.lodDist;
				float lodDist = ((num4.HasValue && num4.GetValueOrDefault() > 0f) ? cBaseArchetypeDef.Value.lodDist : ArenaBuilder.ModelLodDist(min, max));
				Archetype archetype3 = AddArchetype(ytypFile, text2, min, max, lodDist, cBaseArchetypeDef?.textureDictionary.Hash ?? 0);
				num++;
				int num5 = 0;
				foreach (ArenaEntity item4 in arenaBase.Outside.Where((ArenaEntity e) => e.ArchetypeHash == h))
				{
					global::System.Numerics.Quaternion quaternion = ((item4.Orientation == global::System.Numerics.Quaternion.Identity) ? global::System.Numerics.Quaternion.Identity : global::System.Numerics.Quaternion.Inverse(item4.Orientation));
					CEntityDef def2 = new CEntityDef
					{
						archetypeName = JenkHash.GenHash(text2),
						position = new SharpDX.Vector3(item4.Position.X, item4.Position.Y, item4.Position.Z),
						rotation = new SharpDX.Vector4(quaternion.X, quaternion.Y, quaternion.Z, quaternion.W),
						scaleXY = 1f,
						scaleZ = 1f,
						parentIndex = -1,
						lodDist = lodDist,
						lodLevel = rage__eLodType.LODTYPES_DEPTH_ORPHANHD,
						priorityLevel = rage__ePriorityLevel.PRI_REQUIRED,
						ambientOcclusionMultiplier = 255,
						artificialAmbientOcclusion = 255,
						guid = JenkHash.GenHash($"miami_{"megamall"}_{text2}_{num5++}")
					};
					YmapEntityDef ymapEntityDef2 = new YmapEntityDef(ymapFile, ymapFile.AllEntities?.Length ?? 0, ref def2);
					ymapEntityDef2.SetArchetype(archetype3);
					ymapFile.AddEntity(ymapEntityDef2);
					num3++;
				}
			}
			catch (Exception ex)
			{
				log?.Invoke("молл: копия " + text + " - " + ex.Message);
			}
		}
		if (num > 0)
		{
			dictionary[ytypFile.Name] = ytypFile.Save();
		}
		if (num3 > 0)
		{
			ymapFile.CalcExtents();
			ymapFile.CalcFlags();
			dictionary[ymapFile.Name] = ymapFile.Save();
		}
		return dictionary;
	}

	private static (byte[] ydr, uint hash)? RedrawnCopy(ArenaBase plain, ArenaBase over, IReadOnlyDictionary<string, byte[]> kept, string model, Dictionary<string, List<double[]>> letters, Action<string>? log)
	{
		uint item = JenkHash.GenHash(model.ToLowerInvariant());
		List<string> source = TxdChain(over, model);
		if (kept.ContainsKey(model + ".ydr") || kept.ContainsKey(model + "+hidr.ytd") || source.Any((string t) => kept.ContainsKey(t + ".ytd") || kept.ContainsKey(t + "+hi.ytd")))
		{
			byte[] array = over.Read(model + ".ydr");
			if (array != null)
			{
				byte[] array2 = plain.Read(model + ".ydr");
				if (array2 != null)
				{
					array = HideParts(array, model, letters);
					YdrFile ydrFile = new YdrFile();
					ydrFile.Load(array);
					YdrFile ydrFile2 = new YdrFile();
					ydrFile2.Load(array2);
					if (ydrFile.Drawable == null || ydrFile2.Drawable == null)
					{
						return null;
					}
					bool flag = Verts(ydrFile.Drawable) != Verts(ydrFile2.Drawable);
					HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
					List<Texture> list = new List<Texture>();
					foreach (string tn in DiffuseNames(ydrFile.Drawable))
					{
						Texture texture = ResolveTexture(over, ydrFile.Drawable, model, tn);
						if (texture == null)
						{
							continue;
						}
						Texture texture2 = ResolveTexture(plain, ydrFile2.Drawable, model, tn);
						if (!flag && texture2 != null)
						{
							byte[] array3 = texture2.Data?.FullData;
							if (array3 != null)
							{
								byte[] array4 = texture.Data?.FullData;
								if (array4 != null && array3.AsSpan().SequenceEqual(array4))
								{
									continue;
								}
							}
						}
						hashSet.Add(tn);
						ShaderGroup shaderGroup = ydrFile.Drawable.ShaderGroup;
						if (shaderGroup == null || shaderGroup.TextureDictionary?.Textures?.data_items?.Any((Texture t) => string.Equals(t?.Name, tn, StringComparison.OrdinalIgnoreCase)) != true)
						{
							list.Add(texture);
						}
					}
					if (hashSet.Count == 0)
					{
						return null;
					}
					byte[] array5 = CopyYdr((list.Count > 0) ? EmbedTextures(array, list) : array, CopyName(model), hashSet, CopyPushOf(model));
					if (array5 == null)
					{
						return null;
					}
					log?.Invoke($"молл: копия {model} - {hashSet.Count} текстур ({string.Join(", ", hashSet.Take(6))}){(flag ? ", своя геометрия" : "")}");
					return (array5, item);
				}
			}
		}
		return null;
		static long Verts(DrawableBase d)
		{
			return (d.DrawableModels?.High?.Sum((DrawableModel m) => m.Geometries?.Sum((Func<DrawableGeometry, long>)((DrawableGeometry g) => g.VerticesCount)) ?? 0)).GetValueOrDefault();
		}
	}

	private static IEnumerable<string> DiffuseNames(DrawableBase d)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		ShaderFX[] array = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		for (int i = 0; i < array.Length; i++)
		{
			ShaderParametersBlock shaderParametersBlock = array[i]?.ParametersList;
			for (int j = 0; j < (shaderParametersBlock?.Parameters?.Length).GetValueOrDefault(); j++)
			{
				if (shaderParametersBlock.Hashes[j] == (MetaName)JenkHash.GenHash("diffusesampler") && shaderParametersBlock.Parameters[j].Data is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name))
				{
					hashSet.Add(textureBase.Name);
				}
			}
		}
		return hashSet;
	}

	private static List<string> TxdChain(ArenaBase b, string model)
	{
		List<string> list = new List<string>();
		if (!b.Archetypes.TryGetValue(JenkHash.GenHash(model.ToLowerInvariant()), out Archetype value))
		{
			return list;
		}
		string text = b.NameOf(value._BaseArchetypeDef.textureDictionary.Hash);
		int num = 0;
		while (!string.IsNullOrEmpty(text) && !text.StartsWith("0x") && num < 8)
		{
			list.Add(text);
			if (!b.TxdParents.TryGetValue(text, out string value2))
			{
				break;
			}
			text = value2;
			num++;
		}
		return list;
	}

	private static Texture? ResolveTexture(ArenaBase b, DrawableBase d, string model, string tn)
	{
		Texture texture = d.ShaderGroup?.TextureDictionary?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, tn, StringComparison.OrdinalIgnoreCase));
		if (texture != null)
		{
			return texture;
		}
		List<string> list = new List<string> { model + "+hidr.ytd" };
		foreach (string item in TxdChain(b, model))
		{
			list.Add(item + "+hi.ytd");
			list.Add(item + ".ytd");
		}
		foreach (string item2 in list)
		{
			byte[] array = b.Read(item2);
			if (array != null)
			{
				YtdFile ytdFile = new YtdFile();
				try
				{
					ytdFile.Load(array);
				}
				catch
				{
					continue;
				}
				Texture texture2 = ytdFile.TextureDict?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, tn, StringComparison.OrdinalIgnoreCase));
				if (texture2 != null)
				{
					return texture2;
				}
			}
		}
		return null;
	}

	private static byte[] HideParts(byte[] ydrBytes, string model, Dictionary<string, List<double[]>> parts)
	{
		List<KeyValuePair<string, List<double[]>>> list = parts.Where((KeyValuePair<string, List<double[]>> kv) => kv.Key.StartsWith(model + "#", StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count == 0)
		{
			return ydrBytes;
		}
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(ydrBytes);
		if (ydrFile.Drawable == null)
		{
			return ydrBytes;
		}
		int num = 0;
		foreach (KeyValuePair<string, List<double[]>> item in list)
		{
			item.Deconstruct(out var key, out var value);
			string text = key;
			List<double[]> boxes = value;
			key = text;
			int num2 = text.LastIndexOf('#') + 1;
			if (int.TryParse(key.Substring(num2, key.Length - num2), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
			{
				num += ArenaBuilder.HideParts(ydrFile.Drawable, result, boxes);
			}
		}
		if (num <= 0)
		{
			return ydrBytes;
		}
		return ydrFile.Save();
	}

	private static byte[] EmbedTextures(byte[] ydrBytes, List<Texture> textures)
	{
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(ydrBytes);
		string text = Path.Combine(Path.GetTempPath(), "mg_mall_embed_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			XmlElement xmlElement = (xmlDocument.DocumentElement.SelectSingleNode("ShaderGroup") as XmlElement) ?? throw new InvalidDataException("нет ShaderGroup");
			XmlElement xmlElement2 = xmlElement.SelectSingleNode("TextureDictionary") as XmlElement;
			if (xmlElement2 == null)
			{
				xmlElement2 = xmlDocument.CreateElement("TextureDictionary");
				xmlElement.PrependChild(xmlElement2);
			}
			foreach (Texture texture in textures)
			{
				StringBuilder stringBuilder = new StringBuilder();
				texture.WriteXml(stringBuilder, 0, text);
				XmlElement xmlElement3 = xmlDocument.CreateElement("Item");
				xmlElement3.InnerXml = stringBuilder.ToString();
				xmlElement2.AppendChild(xmlElement3);
			}
			byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydr, text);
			if (data == null || data.Length <= 0)
			{
				throw new InvalidOperationException("модель не собралась");
			}
			return data;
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

	public static Zone? ZoneOfKey(string key)
	{
		int num = key.LastIndexOf('#');
		if (num < 0 || !key.Substring(0, num).Equals("miami_megamall_wall_t0@miami_megamall_wall", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		int num2 = num + 1;
		if (!int.TryParse(key.Substring(num2, key.Length - num2), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) || result < 1 || result > Zones.Count)
		{
			return null;
		}
		return Zones[result - 1];
	}

	public static byte[] TrimWall(byte[] ydrBytes, ISet<int> keep)
	{
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(ydrBytes);
		string text = Path.Combine(Path.GetTempPath(), "mg_mall_wall_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			XmlElement xmlElement = (xmlDocument.DocumentElement?.SelectSingleNode("DrawableModelsHigh/Item/Geometries/Item/IndexBuffer/Data") as XmlElement) ?? throw new InvalidDataException("у обшивки нет геометрии");
			string[] array = xmlElement.InnerText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
			StringBuilder stringBuilder = new StringBuilder();
			for (int i = 0; i + 2 < array.Length; i += 3)
			{
				if (keep.Contains(i / 6))
				{
					if (stringBuilder.Length > 0)
					{
						stringBuilder.Append(' ');
					}
					stringBuilder.Append(array[i]).Append(' ').Append(array[i + 1])
						.Append(' ')
						.Append(array[i + 2]);
				}
			}
			xmlElement.InnerText = stringBuilder.ToString();
			byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("обшивка не собралась");
			}
			return data;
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

	internal static byte[] SolidWall(byte[] ydrBytes, bool cutout)
	{
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(ydrBytes);
		string text = Path.Combine(Path.GetTempPath(), "mg_mall_solid_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			CultureInfo inv = CultureInfo.InvariantCulture;
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			XmlElement xmlElement = xmlDocument.DocumentElement ?? throw new InvalidDataException("пустая обшивка");
			XmlElement obj = (xmlElement.SelectSingleNode("ShaderGroup/Shaders/Item") as XmlElement) ?? throw new InvalidDataException("у обшивки нет шейдера");
			string innerText = obj.SelectSingleNode("Parameters/Item[@name='DiffuseSampler']/Name")?.InnerText ?? "miami_megamall_wall_t0";
			int num = (cutout ? 3 : 0);
			((XmlElement)obj.SelectSingleNode("Name")).InnerText = "default";
			((XmlElement)obj.SelectSingleNode("FileName")).InnerText = (cutout ? "cutout.sps" : "default.sps");
			((XmlElement)obj.SelectSingleNode("RenderBucket")).SetAttribute("value", num.ToString(inv));
			XmlElement xmlElement2 = (XmlElement)obj.SelectSingleNode("Parameters");
			xmlElement2.RemoveAll();
			XmlElement xmlElement3 = xmlDocument.CreateElement("Item");
			xmlElement3.SetAttribute("name", "DiffuseSampler");
			xmlElement3.SetAttribute("type", "Texture");
			XmlElement xmlElement4 = xmlDocument.CreateElement("Name");
			xmlElement4.InnerText = innerText;
			xmlElement3.AppendChild(xmlElement4);
			xmlElement2.AppendChild(xmlElement3);
			(string, string, string, string)[] array = new (string, string, string, string)[6]
			{
				("matMaterialColorScale", "1", "0", "1"),
				("HardAlphaBlend", "1", "0", "0"),
				("useTessellation", "0", "0", "0"),
				("wetnessMultiplier", "1", "0", "0"),
				("globalAnimUV1", "0", "1", "0"),
				("globalAnimUV0", "1", "0", "0")
			};
			for (int i = 0; i < array.Length; i++)
			{
				(string, string, string, string) tuple = array[i];
				string item = tuple.Item1;
				string item2 = tuple.Item2;
				string item3 = tuple.Item3;
				string item4 = tuple.Item4;
				XmlElement xmlElement5 = xmlDocument.CreateElement("Item");
				xmlElement5.SetAttribute("name", item);
				xmlElement5.SetAttribute("type", "Vector");
				xmlElement5.SetAttribute("x", item2);
				xmlElement5.SetAttribute("y", item3);
				xmlElement5.SetAttribute("z", "0");
				xmlElement5.SetAttribute("w", item4);
				xmlElement2.AppendChild(xmlElement5);
			}
			if (xmlElement.SelectSingleNode("FlagsHigh") is XmlElement xmlElement6)
			{
				int num2 = (int.TryParse(xmlElement6.GetAttribute("value"), NumberStyles.Integer, inv, out var result) ? result : 0);
				xmlElement6.SetAttribute("value", ((num2 & -256) | 1 | (1 << num)).ToString(inv));
			}
			XmlElement xmlElement7 = (xmlElement.SelectSingleNode("DrawableModelsHigh/Item/Geometries/Item") as XmlElement) ?? throw new InvalidDataException("у обшивки нет геометрии");
			XmlElement xmlElement8 = (xmlElement7.SelectSingleNode("VertexBuffer/Data") as XmlElement) ?? throw new InvalidDataException("у обшивки нет вершин");
			string[] array2 = xmlElement8.InnerText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			float[] item5 = WallMesh(game: true).Groups[0].Verts;
			if (array2.Length != item5.Length / 8)
			{
				throw new InvalidDataException($"у обшивки {array2.Length} вершин, ожидалось {item5.Length / 8}");
			}
			StringBuilder stringBuilder = new StringBuilder("\n");
			global::System.Numerics.Vector3 min = new global::System.Numerics.Vector3(float.MaxValue);
			global::System.Numerics.Vector3 max = new global::System.Numerics.Vector3(float.MinValue);
			for (int j = 0; j < array2.Length; j++)
			{
				string[] array3 = array2[j].Split(' ', 4, StringSplitOptions.RemoveEmptyEntries);
				if (array3.Length < 4)
				{
					throw new InvalidDataException("вершина обшивки без нормали");
				}
				global::System.Numerics.Vector3 value = new global::System.Numerics.Vector3(item5[j * 8], item5[j * 8 + 1], item5[j * 8 + 2]);
				min = global::System.Numerics.Vector3.Min(min, value);
				max = global::System.Numerics.Vector3.Max(max, value);
				stringBuilder.Append(F(value.X)).Append(' ').Append(F(value.Y))
					.Append(' ')
					.Append(F(value.Z))
					.Append("   ")
					.Append(array3[3].Trim())
					.Append('\n');
			}
			xmlElement8.InnerText = stringBuilder.ToString();
			Box(xmlElement7, w4: true);
			Box(xmlElement, w4: false);
			global::System.Numerics.Vector3 vector = (min + max) / 2f;
			if (xmlElement.SelectSingleNode("BoundingSphereCenter") is XmlElement xmlElement9)
			{
				xmlElement9.SetAttribute("x", F(vector.X));
				xmlElement9.SetAttribute("y", F(vector.Y));
				xmlElement9.SetAttribute("z", F(vector.Z));
			}
			if (xmlElement.SelectSingleNode("BoundingSphereRadius") is XmlElement xmlElement10)
			{
				xmlElement10.SetAttribute("value", F((max - min).Length() / 2f));
			}
			byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("обшивка не собралась");
			}
			return data;
			void Box(XmlElement parent, bool w4)
			{
				(string, global::System.Numerics.Vector3)[] array4 = new (string, global::System.Numerics.Vector3)[2]
				{
					("BoundingBoxMin", min),
					("BoundingBoxMax", max)
				};
				for (int k = 0; k < array4.Length; k++)
				{
					var (xpath, vector2) = array4[k];
					if (parent.SelectSingleNode(xpath) is XmlElement xmlElement11)
					{
						xmlElement11.SetAttribute("x", F(vector2.X));
						xmlElement11.SetAttribute("y", F(vector2.Y));
						xmlElement11.SetAttribute("z", F(vector2.Z));
						if (w4)
						{
							xmlElement11.SetAttribute("w", "0");
						}
					}
				}
			}
			string F(float v)
			{
				return v.ToString("0.#####", inv);
			}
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

	private static (bool ok, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max) BoundsOf(byte[] ydrBytes)
	{
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(ydrBytes);
		Drawable drawable = ydrFile.Drawable;
		if (drawable == null)
		{
			return (ok: false, min: global::System.Numerics.Vector3.Zero, max: global::System.Numerics.Vector3.Zero);
		}
		return (ok: true, min: new global::System.Numerics.Vector3(drawable.BoundingBoxMin.X, drawable.BoundingBoxMin.Y, drawable.BoundingBoxMin.Z), max: new global::System.Numerics.Vector3(drawable.BoundingBoxMax.X, drawable.BoundingBoxMax.Y, drawable.BoundingBoxMax.Z));
	}

	private static bool VisibleEdit(ArenaTexEdit e)
	{
		switch (e.Mode)
		{
		case "tint":
		case "fill":
		case "image":
		case "derust":
		case "rustcolor":
			return true;
		default:
			return false;
		}
	}

	public static string CopyName(string model)
	{
		string text = model.ToLowerInvariant();
		if (text.StartsWith("sc1_22_", StringComparison.Ordinal))
		{
			string text2 = text;
			text = text2.Substring(7, text2.Length - 7);
		}
		return "miami_mm_" + text;
	}

	public static int LiftStickers(List<ArenaAdd> adds, IEnumerable<ArenaSticker>? stickers, IReadOnlyList<Placed> placed, string outDir, Func<string, byte[]?>? image = null)
	{
		List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, float)> list = new List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, float)>();
		foreach (Placed item3 in placed)
		{
			if (item3.Name.Equals("miami_megamall_wall", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			float item = CopyPushOf(item3.Name);
			string path = Path.Combine(outDir, item3.Name + ".ydr");
			if (!File.Exists(path))
			{
				continue;
			}
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(File.ReadAllBytes(path));
			DrawableModel[] array = ydrFile.Drawable?.DrawableModels?.High ?? Array.Empty<DrawableModel>();
			for (int i = 0; i < array.Length; i++)
			{
				DrawableGeometry[] array2 = array[i].Geometries ?? Array.Empty<DrawableGeometry>();
				foreach (DrawableGeometry obj in array2)
				{
					VertexData vertexData = obj?.VertexData;
					ushort[] array3 = obj?.IndexBuffer?.Indices;
					if (vertexData == null || array3 == null)
					{
						continue;
					}
					global::System.Numerics.Vector3[] pos = new global::System.Numerics.Vector3[vertexData.VertexCount];
					for (int k = 0; k < pos.Length; k++)
					{
						SharpDX.Vector3 vector = vertexData.GetVector3(k, 0);
						pos[k] = new global::System.Numerics.Vector3(vector.X, vector.Y, vector.Z);
					}
					foreach (var item4 in item3.At)
					{
						global::System.Numerics.Vector3 at = item4.p;
						global::System.Numerics.Quaternion item2 = item4.stored;
						global::System.Numerics.Quaternion q = ((item2 == global::System.Numerics.Quaternion.Identity) ? global::System.Numerics.Quaternion.Identity : global::System.Numerics.Quaternion.Inverse(item2));
						for (int l = 0; l + 2 < array3.Length; l += 3)
						{
							if (array3[l] < pos.Length && array3[l + 1] < pos.Length && array3[l + 2] < pos.Length && array3[l] != array3[l + 1] && array3[l + 1] != array3[l + 2] && array3[l] != array3[l + 2])
							{
								list.Add((W(array3[l]), W(array3[l + 1]), W(array3[l + 2]), item));
							}
						}
						global::System.Numerics.Vector3 W(int num7)
						{
							return at + global::System.Numerics.Vector3.Transform(pos[num7], q);
						}
					}
				}
			}
		}
		HashSet<int> hashSet = WallPanels(outDir);
		if (list.Count == 0 && hashSet.Count == 0)
		{
			return 0;
		}
		int num = 0;
		foreach (ArenaSticker s in stickers ?? Enumerable.Empty<ArenaSticker>())
		{
			double[] n = s.N;
			if (n == null || n.Length != 3)
			{
				continue;
			}
			n = s.At;
			if (n == null || n.Length != 3 || !string.IsNullOrEmpty(s.Host))
			{
				continue;
			}
			global::System.Numerics.Vector3 value = new global::System.Numerics.Vector3((float)s.N[0], (float)s.N[1], (float)s.N[2]);
			if (value.LengthSquared() < 1E-08f)
			{
				continue;
			}
			value = global::System.Numerics.Vector3.Normalize(value);
			global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3((float)s.At[0], (float)s.At[1], (float)s.At[2]);
			if (hashSet.Count > 0)
			{
				float? num2 = CladdingShift(vector2, value, hashSet);
				if (num2.HasValue)
				{
					float valueOrDefault = num2.GetValueOrDefault();
					if (valueOrDefault <= 0f)
					{
						continue;
					}
					foreach (ArenaAdd item5 in adds.Where((ArenaAdd arenaAdd) => arenaAdd.Id == s.Id || arenaAdd.Id == s.Id + "_f"))
					{
						double[] at2 = item5.At;
						if (at2 != null && at2.Length == 3)
						{
							item5.At = new double[3]
							{
								at2[0] + (double)(value.X * valueOrDefault),
								at2[1] + (double)(value.Y * valueOrDefault),
								at2[2] + (double)(value.Z * valueOrDefault)
							};
						}
					}
					num++;
					continue;
				}
			}
			n = s.Up;
			global::System.Numerics.Vector3 vector3 = ((n != null && n.Length == 3) ? new global::System.Numerics.Vector3((float)s.Up[0], (float)s.Up[1], (float)s.Up[2]) : global::System.Numerics.Vector3.UnitZ);
			global::System.Numerics.Vector3 value2 = global::System.Numerics.Vector3.Cross(vector3, value);
			if (value2.LengthSquared() < 1E-08f)
			{
				value2 = global::System.Numerics.Vector3.Cross(global::System.Numerics.Vector3.UnitX, value);
			}
			value2 = global::System.Numerics.Vector3.Normalize(value2);
			vector3 = global::System.Numerics.Vector3.Normalize(global::System.Numerics.Vector3.Cross(value, value2));
			List<ArenaAdd> list2 = adds.Where((ArenaAdd arenaAdd) => arenaAdd.Id == s.Id || arenaAdd.Id == s.Id + "_f").ToList();
			if (hashSet.Count > 0)
			{
				float? num2 = FrontOfCladding(StickerPoints(s, vector2, value2, vector3, list2, image), value, hashSet);
				if (num2.HasValue)
				{
					float valueOrDefault2 = num2.GetValueOrDefault();
					if (valueOrDefault2 <= 0f)
					{
						continue;
					}
					foreach (ArenaAdd item6 in list2)
					{
						double[] at3 = item6.At;
						if (at3 != null && at3.Length == 3)
						{
							item6.At = new double[3]
							{
								at3[0] + (double)(value.X * valueOrDefault2),
								at3[1] + (double)(value.Y * valueOrDefault2),
								at3[2] + (double)(value.Z * valueOrDefault2)
							};
						}
					}
					num++;
					continue;
				}
			}
			if (list.Count == 0)
			{
				continue;
			}
			float num3 = 0f;
			for (int num4 = -2; num4 <= 2; num4++)
			{
				for (int num5 = -2; num5 <= 2; num5++)
				{
					global::System.Numerics.Vector3 o = vector2 + value2 * (float)((double)num4 * 0.22 * s.W) + vector3 * (float)((double)num5 * 0.22 * s.H) + value * 0.5f;
					foreach (var (a, b, c, num6) in list)
					{
						if (num6 > num3 && RayTri(o, -value, a, b, c, out var t) && t > 0.25f && t < 0.51f)
						{
							num3 = num6;
						}
					}
				}
			}
			if (num3 <= 0f)
			{
				continue;
			}
			foreach (ArenaAdd item7 in list2)
			{
				double[] at4 = item7.At;
				if (at4 != null && at4.Length == 3)
				{
					item7.At = new double[3]
					{
						at4[0] + (double)(value.X * num3),
						at4[1] + (double)(value.Y * num3),
						at4[2] + (double)(value.Z * num3)
					};
				}
			}
			num++;
		}
		return num;
	}

	internal static float? FrontOfCladding(IReadOnlyList<global::System.Numerics.Vector3> pts, global::System.Numerics.Vector3 n, ISet<int> panels)
	{
		float? result = null;
		int num = 0;
		Wall[] walls = Walls;
		foreach (Wall w in walls)
		{
			List<(float lo, float hi)> ranges = PanelRanges(w, num, panels);
			num += w.Panels;
			if (ranges.Count == 0)
			{
				continue;
			}
			float num2 = global::System.Numerics.Vector3.Dot(n, Outward(w));
			if (num2 < 0.2f || !pts.Any((global::System.Numerics.Vector3 p) => InBand(w, ranges, p, out var _)))
			{
				continue;
			}
			float num3 = 0f;
			foreach (global::System.Numerics.Vector3 pt in pts)
			{
				InBand(w, ranges, pt, out var inward);
				num3 = Math.Max(num3, (inward + GameOut(w) + 0.004f) / num2);
			}
			result = Math.Max(result.GetValueOrDefault(), num3);
		}
		return result;
	}

	private static List<global::System.Numerics.Vector3> StickerPoints(ArenaSticker s, global::System.Numerics.Vector3 c, global::System.Numerics.Vector3 right, global::System.Numerics.Vector3 up, IEnumerable<ArenaAdd> mine, Func<string, byte[]?>? image)
	{
		List<global::System.Numerics.Vector3> pts = new List<global::System.Numerics.Vector3> { c };
		int count = pts.Count;
		foreach (ArenaAdd item2 in mine)
		{
			double[] at = item2.At;
			if (at == null || at.Length != 3)
			{
				continue;
			}
			global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3((float)item2.At[0], (float)item2.At[1], (float)item2.At[2]);
			Mesh(item2.Mesh, vector);
			foreach (ArenaAdd item3 in item2.Layers ?? new List<ArenaAdd>())
			{
				at = item3.At;
				if (at != null && at.Length == 3)
				{
					Mesh(item3.Mesh, vector + new global::System.Numerics.Vector3((float)item3.At[0], (float)item3.At[1], (float)item3.At[2]));
				}
			}
		}
		if (pts.Count == count)
		{
			(int, int)[] array = new (int, int)[4]
			{
				(-1, -1),
				(1, -1),
				(1, 1),
				(-1, 1)
			};
			for (int i = 0; i < array.Length; i++)
			{
				var (num, num2) = array[i];
				pts.Add(c + right * (float)((double)num * s.W / 2.0) + up * (float)((double)num2 * s.H / 2.0));
			}
		}
		return pts;
		void Mesh(string? id, global::System.Numerics.Vector3 vector2)
		{
			if (image != null && !string.IsNullOrEmpty(id))
			{
				byte[] array2 = image(id);
				if (array2 != null)
				{
					try
					{
						foreach (var group in ArenaBuilder.ReadModelMesh(array2).Groups)
						{
							float[] item = group.Verts;
							for (int j = 0; j + 7 < item.Length; j += 8)
							{
								pts.Add(vector2 + new global::System.Numerics.Vector3(item[j], item[j + 1], item[j + 2]));
							}
						}
					}
					catch
					{
					}
				}
			}
		}
	}

	private static bool RayTri(global::System.Numerics.Vector3 o, global::System.Numerics.Vector3 d, global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, out float t)
	{
		t = 0f;
		global::System.Numerics.Vector3 vector = b - a;
		global::System.Numerics.Vector3 vector2 = c - a;
		global::System.Numerics.Vector3 vector3 = global::System.Numerics.Vector3.Cross(d, vector2);
		float num = global::System.Numerics.Vector3.Dot(vector, vector3);
		if (Math.Abs(num) < 1E-09f)
		{
			return false;
		}
		float num2 = 1f / num;
		global::System.Numerics.Vector3 vector4 = o - a;
		float num3 = global::System.Numerics.Vector3.Dot(vector4, vector3) * num2;
		if (num3 < 0f || num3 > 1f)
		{
			return false;
		}
		global::System.Numerics.Vector3 vector5 = global::System.Numerics.Vector3.Cross(vector4, vector);
		float num4 = global::System.Numerics.Vector3.Dot(d, vector5) * num2;
		if (num4 < 0f || num3 + num4 > 1f)
		{
			return false;
		}
		t = global::System.Numerics.Vector3.Dot(vector2, vector5) * num2;
		return t > 0f;
	}

	public static List<Placed> SurfaceCopies(ArenaBase b, ArenaRecipe r, string outDir, ArenaBuilder.Report rep, ISet<int>? coveredPanels = null, ISet<int>? seeThroughPanels = null)
	{
		List<Placed> list = new List<Placed>();
		string[] core = MappingLocations.MegaMall.Core;
		foreach (string model in core)
		{
			if (model.Equals("miami_megamall_wall", StringComparison.OrdinalIgnoreCase) || NoCopyModels.Contains(model))
			{
				continue;
			}
			string path = Path.Combine(outDir, model + ".ydr");
			if (!File.Exists(path))
			{
				continue;
			}
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var (key, e) in r.Textures)
			{
				if (VisibleEdit(e))
				{
					var (item, text2) = ArenaBuilder.SplitKey(ArenaBuilder.BaseName(key));
					if (text2 == null || text2.Equals(model, StringComparison.OrdinalIgnoreCase))
					{
						hashSet.Add(item);
					}
				}
			}
			if (hashSet.Count == 0)
			{
				continue;
			}
			string text3 = CopyName(model);
			ArenaEntity arenaEntity = b.Outside.FirstOrDefault((ArenaEntity arenaEntity2) => arenaEntity2.ArchetypeHash == JenkHash.GenHash(model.ToLowerInvariant()));
			bool flag = arenaEntity != null && (double)Math.Abs(Math.Abs(arenaEntity.Orientation.W) - 1f) < 0.0001;
			global::System.Numerics.Vector3 at = arenaEntity?.Position ?? global::System.Numerics.Vector3.Zero;
			(global::System.Numerics.Vector3, Func<global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, bool>)? dropBehind = (((coveredPanels != null && coveredPanels.Count > 0) & flag) ? new (global::System.Numerics.Vector3, Func<global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, bool>)?((at, (global::System.Numerics.Vector3 pa, global::System.Numerics.Vector3 pb, global::System.Numerics.Vector3 pc) => BehindPanels(pa, pb, pc, coveredPanels))) : (((global::System.Numerics.Vector3, Func<global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, bool>)?)null));
			Func<global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, float?> cap = (((seeThroughPanels != null && seeThroughPanels.Count > 0) & flag) ? ((Func<global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, float?>)((global::System.Numerics.Vector3 pa, global::System.Numerics.Vector3 pb, global::System.Numerics.Vector3 pc, global::System.Numerics.Vector3 n) => PanelCap(at + pa, at + pb, at + pc, n, seeThroughPanels))) : null);
			byte[] array;
			try
			{
				array = CopyYdr(File.ReadAllBytes(path), text3, hashSet, CopyPushOf(model), dropBehind, cap);
			}
			catch (Exception ex)
			{
				rep.Warnings.Add("молл: копия " + model + " - " + ex.Message);
				continue;
			}
			if (array == null)
			{
				continue;
			}
			uint h = JenkHash.GenHash(model.ToLowerInvariant());
			b.Archetypes.TryGetValue(h, out Archetype value);
			CBaseArchetypeDef? cBaseArchetypeDef = value?._BaseArchetypeDef;
			(bool ok, global::System.Numerics.Vector3 min, global::System.Numerics.Vector3 max) tuple2 = BoundsOf(array);
			global::System.Numerics.Vector3 min = tuple2.min;
			global::System.Numerics.Vector3 max = tuple2.max;
			if (cBaseArchetypeDef.HasValue)
			{
				CBaseArchetypeDef valueOrDefault = cBaseArchetypeDef.GetValueOrDefault();
				min = new global::System.Numerics.Vector3(valueOrDefault.bbMin.X, valueOrDefault.bbMin.Y, valueOrDefault.bbMin.Z) - new global::System.Numerics.Vector3(0.1f);
				max = new global::System.Numerics.Vector3(valueOrDefault.bbMax.X, valueOrDefault.bbMax.Y, valueOrDefault.bbMax.Z) + new global::System.Numerics.Vector3(0.1f);
			}
			Placed placed = new Placed
			{
				Name = text3,
				Min = min,
				Max = max
			};
			float? num = cBaseArchetypeDef?.lodDist;
			placed.LodDist = ((num.HasValue && num.GetValueOrDefault() > 0f) ? cBaseArchetypeDef.Value.lodDist : ArenaBuilder.ModelLodDist(min, max));
			placed.Txd = cBaseArchetypeDef?.textureDictionary.Hash ?? 0;
			Placed placed2 = placed;
			foreach (ArenaEntity item2 in b.Outside.Where((ArenaEntity arenaEntity2) => arenaEntity2.ArchetypeHash == h))
			{
				placed2.At.Add((item2.Position, (item2.Orientation == global::System.Numerics.Quaternion.Identity) ? global::System.Numerics.Quaternion.Identity : global::System.Numerics.Quaternion.Inverse(item2.Orientation)));
			}
			if (placed2.At.Count == 0)
			{
				rep.Warnings.Add("молл: нет экземпляров " + model);
				continue;
			}
			File.WriteAllBytes(Path.Combine(outDir, text3 + ".ydr"), array);
			if (!rep.Files.Contains(text3 + ".ydr", StringComparer.OrdinalIgnoreCase))
			{
				rep.Files.Add(text3 + ".ydr");
			}
			list.Add(placed2);
		}
		return list;
	}

	public static byte[]? CopyYdr(byte[] ydrBytes, string name, ISet<string> keep, float push, (global::System.Numerics.Vector3 at, Func<global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, bool> drop)? dropBehind = null, Func<global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, float?>? cap = null)
	{
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(ydrBytes);
		if (ydrFile.Drawable == null)
		{
			return null;
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_mall_copy_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			XmlElement xmlElement = xmlDocument.DocumentElement ?? throw new InvalidDataException("пустая модель");
			List<string> list = new List<string>();
			XmlNodeList? xmlNodeList = xmlElement.SelectNodes("ShaderGroup/Shaders/Item");
			foreach (XmlElement item2 in ((xmlNodeList != null) ? xmlNodeList.OfType<XmlElement>() : null) ?? Enumerable.Empty<XmlElement>())
			{
				string item = null;
				XmlNodeList? xmlNodeList2 = item2.SelectNodes("Parameters/Item");
				foreach (XmlElement item3 in ((xmlNodeList2 != null) ? xmlNodeList2.OfType<XmlElement>() : null) ?? Enumerable.Empty<XmlElement>())
				{
					if (item3.GetAttribute("name").Equals("DiffuseSampler", StringComparison.OrdinalIgnoreCase))
					{
						item = item3.SelectSingleNode("Name")?.InnerText;
					}
				}
				list.Add(item);
			}
			keep = WithInFront(ydrFile.Drawable, list, keep, push);
			int num = 0;
			int dropped = 0;
			string[] array = new string[4] { "DrawableModelsHigh", "DrawableModelsMedium", "DrawableModelsLow", "DrawableModelsVeryLow" };
			foreach (string xpath in array)
			{
				if (!(xmlElement.SelectSingleNode(xpath) is XmlElement xmlElement2))
				{
					continue;
				}
				List<XmlElement> list2 = new List<XmlElement>();
				XmlNodeList? xmlNodeList3 = xmlElement2.SelectNodes("Item");
				foreach (XmlElement item4 in ((xmlNodeList3 != null) ? xmlNodeList3.OfType<XmlElement>().ToList() : null) ?? new List<XmlElement>())
				{
					XmlElement xmlElement3 = item4.SelectSingleNode("Geometries") as XmlElement;
					object obj;
					if (xmlElement3 == null)
					{
						obj = null;
					}
					else
					{
						XmlNodeList? xmlNodeList4 = xmlElement3.SelectNodes("Item");
						obj = ((xmlNodeList4 != null) ? xmlNodeList4.OfType<XmlElement>().ToList() : null);
					}
					if (obj == null)
					{
						obj = new List<XmlElement>();
					}
					foreach (XmlElement item5 in (List<XmlElement>)obj)
					{
						int num2 = (int.TryParse((item5.SelectSingleNode("ShaderIndex") as XmlElement)?.GetAttribute("value"), out var result) ? result : (-1));
						string text2 = ((num2 >= 0 && num2 < list.Count) ? list[num2] : null);
						if (text2 == null || !keep.Contains(text2))
						{
							xmlElement3.RemoveChild(item5);
							continue;
						}
						if (dropBehind.HasValue)
						{
							(global::System.Numerics.Vector3, Func<global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, bool>) valueOrDefault = dropBehind.GetValueOrDefault();
							if (!TrimToRegion(item5, valueOrDefault.Item1, null, valueOrDefault.Item2, ref dropped))
							{
								xmlElement3.RemoveChild(item5);
								continue;
							}
						}
						list2.Add(item5);
						num++;
					}
					if (xmlElement3 == null || !xmlElement3.HasChildNodes)
					{
						xmlElement2.RemoveChild(item4);
					}
				}
				OffsetSurface(list2, push, cap);
				if (!xmlElement2.HasChildNodes)
				{
					xmlElement.RemoveChild(xmlElement2);
				}
			}
			if (num == 0)
			{
				return null;
			}
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			XmlNodeList? xmlNodeList5 = xmlElement.SelectNodes("ShaderGroup/Shaders/Item");
			List<XmlElement> list3 = ((xmlNodeList5 != null) ? xmlNodeList5.OfType<XmlElement>().ToList() : null) ?? new List<XmlElement>();
			XmlNodeList? xmlNodeList6 = xmlElement.SelectNodes("*/Item/Geometries/Item");
			foreach (XmlElement item6 in ((xmlNodeList6 != null) ? xmlNodeList6.OfType<XmlElement>() : null) ?? Enumerable.Empty<XmlElement>())
			{
				if (!int.TryParse((item6.SelectSingleNode("ShaderIndex") as XmlElement)?.GetAttribute("value"), out var result2) || result2 < 0 || result2 >= list3.Count)
				{
					continue;
				}
				XmlNodeList? xmlNodeList7 = list3[result2].SelectNodes("Parameters/Item/Name");
				foreach (XmlElement item7 in ((xmlNodeList7 != null) ? xmlNodeList7.OfType<XmlElement>() : null) ?? Enumerable.Empty<XmlElement>())
				{
					hashSet.Add(item7.InnerText);
				}
			}
			if (xmlElement.SelectSingleNode("ShaderGroup/TextureDictionary") is XmlElement xmlElement4)
			{
				XmlNodeList? xmlNodeList8 = xmlElement4.SelectNodes("Item");
				foreach (XmlElement item8 in ((xmlNodeList8 != null) ? xmlNodeList8.OfType<XmlElement>().ToList() : null) ?? new List<XmlElement>())
				{
					if (!hashSet.Contains(item8.SelectSingleNode("Name")?.InnerText ?? ""))
					{
						xmlElement4.RemoveChild(item8);
					}
				}
			}
			XmlNode xmlNode = xmlElement.SelectSingleNode("Bounds");
			if (xmlNode != null)
			{
				xmlElement.RemoveChild(xmlNode);
			}
			xmlElement.SelectSingleNode("Name").InnerText = name;
			byte[] data = XmlMeta.GetData(xmlDocument, MetaFormat.Ydr, text);
			if (data == null || data.Length == 0)
			{
				throw new InvalidOperationException("копия не собралась");
			}
			return data;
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

	private static ISet<string> WithInFront(DrawableBase d, IReadOnlyList<string?> diffuse, ISet<string> keep, float push)
	{
		List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> list = new List<(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
		List<(string, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)> list2 = new List<(string, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
		DrawableModel[] array = d.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		for (int i = 0; i < array.Length; i++)
		{
			DrawableGeometry[] array2 = array[i].Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array2)
			{
				string text = ((drawableGeometry?.ShaderID < diffuse.Count) ? diffuse[drawableGeometry.ShaderID] : null);
				VertexData vertexData = drawableGeometry?.VertexData;
				ushort[] array3 = drawableGeometry?.IndexBuffer?.Indices;
				if (text == null || vertexData == null || array3 == null)
				{
					continue;
				}
				bool flag = keep.Contains(text);
				global::System.Numerics.Vector3[] array4 = new global::System.Numerics.Vector3[vertexData.VertexCount];
				for (int k = 0; k < array4.Length; k++)
				{
					SharpDX.Vector3 vector = vertexData.GetVector3(k, 0);
					array4[k] = new global::System.Numerics.Vector3(vector.X, vector.Y, vector.Z);
				}
				for (int l = 0; l + 2 < array3.Length; l += 3)
				{
					int num = array3[l];
					int num2 = array3[l + 1];
					int num3 = array3[l + 2];
					if (num >= array4.Length || num2 >= array4.Length || num3 >= array4.Length || num == num2 || num2 == num3 || num == num3)
					{
						continue;
					}
					global::System.Numerics.Vector3 value = global::System.Numerics.Vector3.Cross(array4[num2] - array4[num], array4[num3] - array4[num]);
					if (!(value.LengthSquared() < 1E-14f))
					{
						value = global::System.Numerics.Vector3.Normalize(value);
						if (flag)
						{
							list.Add((array4[num], array4[num2], array4[num3], value));
						}
						else
						{
							list2.Add((text, array4[num], array4[num2], array4[num3], value));
						}
					}
				}
			}
		}
		if (list.Count == 0 || list2.Count == 0)
		{
			return keep;
		}
		Dictionary<(int, int, int), List<int>> dictionary = new Dictionary<(int, int, int), List<int>>();
		for (int m = 0; m < list.Count; m++)
		{
			(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3) tuple = list[m];
			global::System.Numerics.Vector3 item = tuple.Item1;
			global::System.Numerics.Vector3 item2 = tuple.Item2;
			global::System.Numerics.Vector3 item3 = tuple.Item3;
			(int, int, int) tuple2 = C(global::System.Numerics.Vector3.Min(item, global::System.Numerics.Vector3.Min(item2, item3)));
			int item4 = tuple2.Item1;
			int item5 = tuple2.Item2;
			int item6 = tuple2.Item3;
			(int, int, int) tuple3 = C(global::System.Numerics.Vector3.Max(item, global::System.Numerics.Vector3.Max(item2, item3)));
			int item7 = tuple3.Item1;
			int item8 = tuple3.Item2;
			int item9 = tuple3.Item3;
			for (int n = item4; n <= item7; n++)
			{
				for (int num4 = item5; num4 <= item8; num4++)
				{
					for (int num5 = item6; num5 <= item9; num5++)
					{
						if (!dictionary.TryGetValue((n, num4, num5), out var value2))
						{
							value2 = (dictionary[(n, num4, num5)] = new List<int>());
						}
						value2.Add(m);
					}
				}
			}
		}
		HashSet<string> hashSet = new HashSet<string>(keep, StringComparer.OrdinalIgnoreCase);
		float num6 = push + 0.01f;
		foreach (var (item10, vector2, vector3, vector4, vector5) in list2)
		{
			if (hashSet.Contains(item10))
			{
				continue;
			}
			global::System.Numerics.Vector3 vector6 = (vector2 + vector3 + vector4) / 3f + vector5 * 0.001f;
			foreach (var item11 in new HashSet<(int, int, int)>
			{
				C(vector6),
				C(vector6 - vector5 * num6)
			})
			{
				if (!dictionary.TryGetValue(item11, out var value3))
				{
					continue;
				}
				foreach (int item12 in value3)
				{
					(global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3) tuple5 = list[item12];
					var (a, b, c, _) = tuple5;
					if (global::System.Numerics.Vector3.Dot(tuple5.Item4, vector5) > 0.5f && RayTri(vector6, -vector5, a, b, c, out var t) && t <= num6)
					{
						hashSet.Add(item10);
						break;
					}
				}
				if (hashSet.Contains(item10))
				{
					break;
				}
			}
		}
		return hashSet;
		static (int, int, int) C(global::System.Numerics.Vector3 p)
		{
			return ((int)MathF.Floor(p.X / 1f), (int)MathF.Floor(p.Y / 1f), (int)MathF.Floor(p.Z / 1f));
		}
	}

	private static void OffsetSurface(List<XmlElement> geoms, float push, Func<global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, float?>? cap = null)
	{
		CultureInfo inv = CultureInfo.InvariantCulture;
		List<(XmlElement, List<string[]>, int, global::System.Numerics.Vector3[], bool[], int[])> list = new List<(XmlElement, List<string[]>, int, global::System.Numerics.Vector3[], bool[], int[])>();
		foreach (XmlElement geom in geoms)
		{
			XmlElement obj = geom.SelectSingleNode("VertexBuffer") as XmlElement;
			object obj2;
			if (obj == null)
			{
				obj2 = null;
			}
			else
			{
				XmlNode? xmlNode = obj.SelectSingleNode("Layout");
				obj2 = ((xmlNode != null) ? (from xmlElement3 in xmlNode.ChildNodes.OfType<XmlElement>()
					select xmlElement3.Name).ToList() : null);
			}
			List<string> list2 = (List<string>)obj2;
			XmlElement xmlElement = obj?.SelectSingleNode("Data") as XmlElement;
			XmlElement xmlElement2 = geom.SelectSingleNode("IndexBuffer/Data") as XmlElement;
			if (list2 == null || xmlElement == null || xmlElement2 == null)
			{
				continue;
			}
			int num = list2.IndexOf("Position");
			if (num < 0)
			{
				continue;
			}
			List<string[]> list3 = new List<string[]>();
			string[] array = xmlElement.InnerText.Split('\n');
			for (int num2 = 0; num2 < array.Length; num2++)
			{
				string text = array[num2].Trim();
				if (text.Length > 0)
				{
					list3.Add(text.Split("   "));
				}
			}
			global::System.Numerics.Vector3[] array2 = new global::System.Numerics.Vector3[list3.Count];
			bool[] array3 = new bool[list3.Count];
			for (int num3 = 0; num3 < list3.Count; num3++)
			{
				if (list3[num3].Length == list2.Count)
				{
					string[] array4 = list3[num3][num].Split(' ', StringSplitOptions.RemoveEmptyEntries);
					if (array4.Length == 3 && float.TryParse(array4[0], NumberStyles.Float, inv, out var result) && float.TryParse(array4[1], NumberStyles.Float, inv, out var result2) && float.TryParse(array4[2], NumberStyles.Float, inv, out var result3) && float.IsFinite(result) && float.IsFinite(result2) && float.IsFinite(result3))
					{
						array2[num3] = new global::System.Numerics.Vector3(result, result2, result3);
						array3[num3] = true;
					}
				}
			}
			int[] item = (from s in xmlElement2.InnerText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
				select (!int.TryParse(s, NumberStyles.Integer, inv, out var result4)) ? (-1) : result4).ToArray();
			list.Add((xmlElement, list3, num, array2, array3, item));
		}
		List<(int mi, int ia, int ib, int ic, global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, global::System.Numerics.Vector3 n)> faces = new List<(int, int, int, int, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)>();
		for (int num4 = 0; num4 < list.Count; num4++)
		{
			(XmlElement, List<string[]>, int, global::System.Numerics.Vector3[], bool[], int[]) tuple = list[num4];
			global::System.Numerics.Vector3[] item2 = tuple.Item4;
			bool[] item3 = tuple.Item5;
			int[] item4 = tuple.Item6;
			for (int num5 = 0; num5 + 2 < item4.Length; num5 += 3)
			{
				int num6 = item4[num5];
				int num7 = item4[num5 + 1];
				int num8 = item4[num5 + 2];
				if (num6 >= 0 && num7 >= 0 && num8 >= 0 && num6 < item2.Length && num7 < item2.Length && num8 < item2.Length && item3[num6] && item3[num7] && item3[num8] && num6 != num7 && num7 != num8 && num6 != num8)
				{
					global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Cross(item2[num7] - item2[num6], item2[num8] - item2[num6]);
					float num9 = vector.Length();
					float num10 = MathF.Max(global::System.Numerics.Vector3.Distance(item2[num6], item2[num7]), MathF.Max(global::System.Numerics.Vector3.Distance(item2[num7], item2[num8]), global::System.Numerics.Vector3.Distance(item2[num8], item2[num6])));
					if (!(num9 < 2E-06f) && !(num10 <= 0f) && !(num9 / num10 < 0.001f))
					{
						faces.Add((num4, num6, num7, num8, item2[num6], item2[num7], item2[num8], vector / num9));
					}
				}
			}
		}
		Dictionary<(int, int, int), List<int>> dictionary = new Dictionary<(int, int, int), List<int>>();
		for (int num11 = 0; num11 < faces.Count; num11++)
		{
			(int mi, int ia, int ib, int ic, global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, global::System.Numerics.Vector3 n) tuple2 = faces[num11];
			global::System.Numerics.Vector3 item5 = tuple2.a;
			global::System.Numerics.Vector3 item6 = tuple2.b;
			global::System.Numerics.Vector3 item7 = tuple2.c;
			(int, int, int) tuple3 = Cell(global::System.Numerics.Vector3.Min(item5, global::System.Numerics.Vector3.Min(item6, item7)) - new global::System.Numerics.Vector3(0.001f));
			int item8 = tuple3.Item1;
			int item9 = tuple3.Item2;
			int item10 = tuple3.Item3;
			(int, int, int) tuple4 = Cell(global::System.Numerics.Vector3.Max(item5, global::System.Numerics.Vector3.Max(item6, item7)) + new global::System.Numerics.Vector3(0.001f));
			int item11 = tuple4.Item1;
			int item12 = tuple4.Item2;
			int item13 = tuple4.Item3;
			for (int num12 = item8; num12 <= item11; num12++)
			{
				for (int num13 = item9; num13 <= item12; num13++)
				{
					for (int num14 = item10; num14 <= item13; num14++)
					{
						if (!dictionary.TryGetValue((num12, num13, num14), out var value))
						{
							value = (dictionary[(num12, num13, num14)] = new List<int>());
						}
						value.Add(num11);
					}
				}
			}
		}
		float[] array5 = new float[faces.Count];
		for (int num15 = 0; num15 < faces.Count; num15++)
		{
			(int mi, int ia, int ib, int ic, global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, global::System.Numerics.Vector3 n) tuple5 = faces[num15];
			global::System.Numerics.Vector3 item14 = tuple5.a;
			global::System.Numerics.Vector3 item15 = tuple5.b;
			global::System.Numerics.Vector3 item16 = tuple5.c;
			global::System.Numerics.Vector3 item17 = tuple5.n;
			float num16 = 2f * push + 0.02f;
			global::System.Numerics.Vector3 vector2 = (item14 + item15 + item16) / 3f;
			List<float> list5 = new List<float>(4);
			global::System.Numerics.Vector3[] array6 = new global::System.Numerics.Vector3[4]
			{
				vector2,
				vector2 + (item14 - vector2) * 0.6f,
				vector2 + (item15 - vector2) * 0.6f,
				vector2 + (item16 - vector2) * 0.6f
			};
			for (int num2 = 0; num2 < array6.Length; num2++)
			{
				global::System.Numerics.Vector3 vector3 = array6[num2] + item17 * 0.001f;
				float num17 = num16;
				foreach (var item36 in new HashSet<(int, int, int)>
				{
					Cell(vector3),
					Cell(vector3 + item17 * (num16 * 0.5f)),
					Cell(vector3 + item17 * num16)
				})
				{
					if (!dictionary.TryGetValue(item36, out var value2))
					{
						continue;
					}
					foreach (int item37 in value2)
					{
						if (item37 != num15 && !(global::System.Numerics.Vector3.Dot(faces[item37].n, item17) > -0.5f) && RayTri(vector3, item17, faces[item37].a, faces[item37].b, faces[item37].c, out var t) && !(t < 0f) && !(t >= num17) && !(t < 0.002f) && (!(t < 0.02f) || (!(global::System.Numerics.Vector3.Dot(faces[item37].a - item14, item17) < -0.0001f) && !(global::System.Numerics.Vector3.Dot(faces[item37].b - item14, item17) < -0.0001f) && !(global::System.Numerics.Vector3.Dot(faces[item37].c - item14, item17) < -0.0001f))))
						{
							num17 = t;
						}
					}
				}
				if (num17 < num16)
				{
					list5.Add(num17);
				}
			}
			list5.Sort();
			array5[num15] = ((list5.Count >= 2) ? Math.Clamp(list5[(list5.Count - 1) / 2] / 2f - 0.01f, 0.003f, push) : push);
			float? num18 = cap?.Invoke(item14, item15, item16, item17);
			if (num18.HasValue)
			{
				float valueOrDefault = num18.GetValueOrDefault();
				array5[num15] = Math.Min(array5[num15], Math.Max(0.003f, valueOrDefault));
			}
		}
		List<global::System.Numerics.Vector3> reps = new List<global::System.Numerics.Vector3>();
		Dictionary<(int, int, int), List<int>> weldGrid = new Dictionary<(int, int, int), List<int>>();
		List<int[]> list6 = list.Select(((XmlElement data, List<string[]> lines, int pi, global::System.Numerics.Vector3[] pos, bool[] ok, int[] idx) m) => m.pos.Select((global::System.Numerics.Vector3 p4, int i) => (!m.ok[i]) ? (-1) : Weld(p4)).ToArray()).ToList();
		List<List<(global::System.Numerics.Vector3, float)>[]> list7 = list.Select(((XmlElement data, List<string[]> lines, int pi, global::System.Numerics.Vector3[] pos, bool[] ok, int[] idx) m) => new List<(global::System.Numerics.Vector3, float)>[m.pos.Length]).ToList();
		Dictionary<int, List<(global::System.Numerics.Vector3 n, float d, int votes, global::System.Numerics.Vector3 e)>> support = new Dictionary<int, List<(global::System.Numerics.Vector3, float, int, global::System.Numerics.Vector3)>>();
		for (int num19 = 0; num19 < faces.Count; num19++)
		{
			(int, int, int, int, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3) tuple6 = faces[num19];
			int item18 = tuple6.Item1;
			int item19 = tuple6.Item2;
			int item20 = tuple6.Item3;
			int item21 = tuple6.Item4;
			global::System.Numerics.Vector3 item22 = tuple6.Item5;
			global::System.Numerics.Vector3 item23 = tuple6.Item6;
			global::System.Numerics.Vector3 item24 = tuple6.Item7;
			global::System.Numerics.Vector3 n = tuple6.Item8;
			(int, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)[] array7 = new (int, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3)[3]
			{
				(item19, item22, item23, item24),
				(item20, item23, item24, item22),
				(item21, item24, item22, item23)
			};
			for (int num2 = 0; num2 < array7.Length; num2++)
			{
				(int, global::System.Numerics.Vector3, global::System.Numerics.Vector3, global::System.Numerics.Vector3) tuple7 = array7[num2];
				int item25 = tuple7.Item1;
				global::System.Numerics.Vector3 p = tuple7.Item2;
				global::System.Numerics.Vector3 item26 = tuple7.Item3;
				global::System.Numerics.Vector3 item27 = tuple7.Item4;
				List<(global::System.Numerics.Vector3, float)>[] array8 = list7[item18];
				int num20 = item25;
				List<(global::System.Numerics.Vector3, float)> list8 = array8[num20] ?? (array8[num20] = new List<(global::System.Numerics.Vector3, float)>());
				if (!list8.Any(((global::System.Numerics.Vector3 n, float d) x) => global::System.Numerics.Vector3.Dot(x.n, n) > 0.995f))
				{
					list8.Add((n, array5[num19]));
				}
				int point = list6[item18][item25];
				global::System.Numerics.Vector3 p2 = Probe(item26);
				global::System.Numerics.Vector3 p3 = Probe(item27);
				List<int> list9 = new List<int> { num19 };
				if (dictionary.TryGetValue(Cell(p), out var value3))
				{
					foreach (int item38 in value3)
					{
						if (item38 != num19 && On(item38, p) && (On(item38, p2) || On(item38, p3)))
						{
							list9.Add(item38);
						}
					}
				}
				foreach (int item39 in list9)
				{
					global::System.Numerics.Vector3 value4 = (faces[item39].a + faces[item39].b + faces[item39].c) / 3f - p;
					Vote(point, faces[item39].n, array5[item39], (value4.LengthSquared() > 1E-12f) ? global::System.Numerics.Vector3.Normalize(value4) : global::System.Numerics.Vector3.Zero);
				}
				global::System.Numerics.Vector3 Probe(global::System.Numerics.Vector3 to)
				{
					global::System.Numerics.Vector3 vector5 = to - p;
					float num23 = vector5.Length();
					return p + vector5 / num23 * Math.Min(0.01f, num23 * 0.25f);
				}
			}
		}
		Dictionary<int, List<(global::System.Numerics.Vector3 n, float d, int votes, global::System.Numerics.Vector3 e)>> ordered = new Dictionary<int, List<(global::System.Numerics.Vector3, float, int, global::System.Numerics.Vector3)>>();
		for (int num21 = 0; num21 < list.Count; num21++)
		{
			(XmlElement, List<string[]>, int, global::System.Numerics.Vector3[], bool[], int[]) tuple8 = list[num21];
			XmlElement item28 = tuple8.Item1;
			List<string[]> item29 = tuple8.Item2;
			int item30 = tuple8.Item3;
			global::System.Numerics.Vector3[] item31 = tuple8.Item4;
			bool[] item32 = tuple8.Item5;
			StringBuilder stringBuilder = new StringBuilder("\n");
			for (int num22 = 0; num22 < item29.Count; num22++)
			{
				string[] array9 = item29[num22];
				List<(global::System.Numerics.Vector3, float)> list10 = list7[num21][num22];
				List<(global::System.Numerics.Vector3 n, float d, int votes, global::System.Numerics.Vector3 e)> pts = ((item32[num22] && list6[num21][num22] >= 0) ? Ordered(list6[num21][num22]) : new List<(global::System.Numerics.Vector3, float, int, global::System.Numerics.Vector3)>());
				List<(global::System.Numerics.Vector3 n, float d, global::System.Numerics.Vector3 e)> take;
				if (item32[num22] && pts.Count > 0)
				{
					take = new List<(global::System.Numerics.Vector3, float, global::System.Numerics.Vector3)>();
					foreach (var (n2, d, e, _, _) in (from x in (list10 ?? new List<(global::System.Numerics.Vector3, float)>()).Select(((global::System.Numerics.Vector3 n, float d) o) =>
						{
							int num23 = pts.FindIndex(((global::System.Numerics.Vector3 n, float d, int votes, global::System.Numerics.Vector3 e) x) => global::System.Numerics.Vector3.Dot(x.n, o.n) > 0.995f);
							return (num23 < 0) ? (n: o.n, d: o.d, global::System.Numerics.Vector3.Zero, 0, int.MaxValue) : (n: pts[num23].n, d: pts[num23].d, pts[num23].e, pts[num23].votes, num23);
						})
						orderby x.Item4 descending, x.Item5
						select x).ToList())
					{
						Take(n2, d, e);
					}
					foreach (var (n3, d2, _, e2) in pts)
					{
						Take(n3, d2, e2);
					}
					global::System.Numerics.Vector3 vector4 = item31[num22] + MiterOffset(take.Select(((global::System.Numerics.Vector3 n, float d, global::System.Numerics.Vector3 e) x) => (n: x.n, d: x.d)), push);
					array9[item30] = $"{F(vector4.X)} {F(vector4.Y)} {F(vector4.Z)}";
				}
				stringBuilder.Append(string.Join("   ", array9)).Append('\n');
				void Take(global::System.Numerics.Vector3 vector5, float item33, global::System.Numerics.Vector3 vector6)
				{
					if (!take.Any(((global::System.Numerics.Vector3 n, float d, global::System.Numerics.Vector3 e) x) => global::System.Numerics.Vector3.Dot(x.n, vector5) > 0.995f || OtherSheet(x.n, x.e, vector5, vector6)))
					{
						take.Add((vector5, item33, vector6));
					}
				}
			}
			item28.InnerText = stringBuilder.ToString();
		}
		static (int, int, int) Cell(global::System.Numerics.Vector3 vector5)
		{
			return ((int)MathF.Floor(vector5.X / 1f), (int)MathF.Floor(vector5.Y / 1f), (int)MathF.Floor(vector5.Z / 1f));
		}
		string F(float x)
		{
			return x.ToString("0.#######", inv);
		}
		bool On(int f, global::System.Numerics.Vector3 vector5)
		{
			(int mi, int ia, int ib, int ic, global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c, global::System.Numerics.Vector3 n) tuple11 = faces[f];
			global::System.Numerics.Vector3 item33 = tuple11.a;
			global::System.Numerics.Vector3 item34 = tuple11.b;
			global::System.Numerics.Vector3 item35 = tuple11.c;
			return global::System.Numerics.Vector3.DistanceSquared(ClosestOnTriangle(vector5, item33, item34, item35), vector5) <= 1.0000001E-06f;
		}
		List<(global::System.Numerics.Vector3 n, float d, int votes, global::System.Numerics.Vector3 e)> Ordered(int key)
		{
			if (ordered.TryGetValue(key, out List<(global::System.Numerics.Vector3, float, int, global::System.Numerics.Vector3)> value5))
			{
				return value5;
			}
			value5 = (support.TryGetValue(key, out List<(global::System.Numerics.Vector3, float, int, global::System.Numerics.Vector3)> value6) ? (from x in value6.Select(((global::System.Numerics.Vector3 n, float d, int votes, global::System.Numerics.Vector3 e) x) => (n: x.n, d: x.d, votes: x.votes, x.e / x.votes))
				orderby x.votes descending, x.n.X, x.n.Y, x.n.Z
				select x).ToList() : new List<(global::System.Numerics.Vector3, float, int, global::System.Numerics.Vector3)>());
			return ordered[key] = value5;
		}
		void Vote(int key, global::System.Numerics.Vector3 vector5, float num23, global::System.Numerics.Vector3 vector6)
		{
			if (!support.TryGetValue(key, out List<(global::System.Numerics.Vector3, float, int, global::System.Numerics.Vector3)> value5))
			{
				value5 = (support[key] = new List<(global::System.Numerics.Vector3, float, int, global::System.Numerics.Vector3)>());
			}
			for (int i = 0; i < value5.Count; i++)
			{
				if (global::System.Numerics.Vector3.Dot(value5[i].Item1, vector5) > 0.995f)
				{
					value5[i] = (value5[i].Item1, Math.Min(value5[i].Item2, num23), value5[i].Item3 + 1, value5[i].Item4 + vector6);
					return;
				}
			}
			value5.Add((vector5, num23, 1, vector6));
		}
		static (int, int, int) WCell(global::System.Numerics.Vector3 vector5)
		{
			return ((int)Math.Floor(vector5.X / 0.001f), (int)Math.Floor(vector5.Y / 0.001f), (int)Math.Floor(vector5.Z / 0.001f));
		}
		int Weld(global::System.Numerics.Vector3 vector5)
		{
			(int, int, int) tuple11 = WCell(vector5);
			int item33 = tuple11.Item1;
			int item34 = tuple11.Item2;
			int item35 = tuple11.Item3;
			for (int i = -1; i <= 1; i++)
			{
				for (int j = -1; j <= 1; j++)
				{
					for (int k = -1; k <= 1; k++)
					{
						if (weldGrid.TryGetValue((item33 + i, item34 + j, item35 + k), out List<int> value5))
						{
							foreach (int item40 in value5)
							{
								if (global::System.Numerics.Vector3.DistanceSquared(reps[item40], vector5) <= 1.0000001E-06f)
								{
									return item40;
								}
							}
						}
					}
				}
			}
			reps.Add(vector5);
			if (!weldGrid.TryGetValue((item33, item34, item35), out List<int> value6))
			{
				value6 = (weldGrid[(item33, item34, item35)] = new List<int>());
			}
			value6.Add(reps.Count - 1);
			return reps.Count - 1;
		}
	}

	private static bool OtherSheet(global::System.Numerics.Vector3 n1, global::System.Numerics.Vector3 e1, global::System.Numerics.Vector3 n2, global::System.Numerics.Vector3 e2)
	{
		float num = global::System.Numerics.Vector3.Dot(n1, n2);
		if (num <= -0.9f)
		{
			return true;
		}
		if (num > -0.2f)
		{
			return false;
		}
		if (e1.LengthSquared() < 0.09f || e2.LengthSquared() < 0.09f)
		{
			return true;
		}
		float num2 = global::System.Numerics.Vector3.Dot(n1, e2);
		float num3 = global::System.Numerics.Vector3.Dot(n2, e1);
		if (num2 * num3 < 0f && Math.Abs(num2) > 0.1f)
		{
			return Math.Abs(num3) > 0.1f;
		}
		return false;
	}

	private static global::System.Numerics.Vector3 ClosestOnTriangle(global::System.Numerics.Vector3 p, global::System.Numerics.Vector3 a, global::System.Numerics.Vector3 b, global::System.Numerics.Vector3 c)
	{
		global::System.Numerics.Vector3 vector = b - a;
		global::System.Numerics.Vector3 vector2 = c - a;
		global::System.Numerics.Vector3 vector3 = p - a;
		float num = global::System.Numerics.Vector3.Dot(vector, vector3);
		float num2 = global::System.Numerics.Vector3.Dot(vector2, vector3);
		if (num <= 0f && num2 <= 0f)
		{
			return a;
		}
		global::System.Numerics.Vector3 vector4 = p - b;
		float num3 = global::System.Numerics.Vector3.Dot(vector, vector4);
		float num4 = global::System.Numerics.Vector3.Dot(vector2, vector4);
		if (num3 >= 0f && num4 <= num3)
		{
			return b;
		}
		float num5 = num * num4 - num3 * num2;
		if (num5 <= 0f && num >= 0f && num3 <= 0f)
		{
			return a + vector * (num / (num - num3));
		}
		global::System.Numerics.Vector3 vector5 = p - c;
		float num6 = global::System.Numerics.Vector3.Dot(vector, vector5);
		float num7 = global::System.Numerics.Vector3.Dot(vector2, vector5);
		if (num7 >= 0f && num6 <= num7)
		{
			return c;
		}
		float num8 = num6 * num2 - num * num7;
		if (num8 <= 0f && num2 >= 0f && num7 <= 0f)
		{
			return a + vector2 * (num2 / (num2 - num7));
		}
		float num9 = num3 * num7 - num6 * num4;
		if (num9 <= 0f && num4 - num3 >= 0f && num6 - num7 >= 0f)
		{
			return b + (c - b) * ((num4 - num3) / (num4 - num3 + (num6 - num7)));
		}
		float num10 = 1f / (num9 + num8 + num5);
		return a + vector * (num8 * num10) + vector2 * (num5 * num10);
	}

	private static global::System.Numerics.Vector3 MiterOffset(IEnumerable<(global::System.Numerics.Vector3 n, float d)> planes, float push)
	{
		List<(global::System.Numerics.Vector3, float, int)> list = new List<(global::System.Numerics.Vector3, float, int)>();
		foreach (var plane in planes)
		{
			global::System.Numerics.Vector3 n = plane.n;
			float item = plane.d;
			int num = list.FindIndex(((global::System.Numerics.Vector3 n, float d, int k) x) => global::System.Numerics.Vector3.Dot(global::System.Numerics.Vector3.Normalize(x.n), n) > 0.97f);
			if (num < 0)
			{
				list.Add((n, item, 1));
			}
			else
			{
				list[num] = (list[num].Item1 + n, Math.Min(list[num].Item2, item), list[num].Item3 + 1);
			}
		}
		double[,] array = new double[3, 3];
		double[] array2 = new double[3];
		foreach (var item8 in list)
		{
			global::System.Numerics.Vector3 item2 = item8.Item1;
			float item3 = item8.Item2;
			global::System.Numerics.Vector3 vector = global::System.Numerics.Vector3.Normalize(item2);
			double[] array3 = new double[3] { vector.X, vector.Y, vector.Z };
			for (int num2 = 0; num2 < 3; num2++)
			{
				array2[num2] += (double)item3 * array3[num2];
				for (int num3 = 0; num3 < 3; num3++)
				{
					array[num2, num3] += array3[num2] * array3[num3];
				}
			}
		}
		if (array.Cast<double>().Concat(array2).Any((double v) => !double.IsFinite(v)))
		{
			return global::System.Numerics.Vector3.Zero;
		}
		(double[] vals, double[,] vecs) tuple = Eigen3(array);
		double[] item4 = tuple.vals;
		double[,] item5 = tuple.vecs;
		double num4 = 0.0;
		double num5 = 0.0;
		double num6 = 0.0;
		for (int num7 = 0; num7 < 3; num7++)
		{
			if (!(item4[num7] < 0.1))
			{
				double num8 = (item5[0, num7] * array2[0] + item5[1, num7] * array2[1] + item5[2, num7] * array2[2]) / item4[num7];
				num4 += num8 * item5[0, num7];
				num5 += num8 * item5[1, num7];
				num6 += num8 * item5[2, num7];
			}
		}
		global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3((float)num4, (float)num5, (float)num6);
		float num9 = 1f;
		foreach (var item9 in list)
		{
			global::System.Numerics.Vector3 item6 = item9.Item1;
			float item7 = item9.Item2;
			float num10 = global::System.Numerics.Vector3.Dot(global::System.Numerics.Vector3.Normalize(item6), vector2);
			if (num10 > item7 + 0.001f)
			{
				num9 = Math.Min(num9, (item7 + 0.001f) / num10);
			}
		}
		vector2 *= Math.Max(0f, num9);
		float num11 = vector2.Length();
		if (!(num11 > 3f * push))
		{
			return vector2;
		}
		return vector2 * (3f * push / num11);
	}

	private static (double[] vals, double[,] vecs) Eigen3(double[,] a)
	{
		double[,] array = (double[,])a.Clone();
		double[,] array2 = new double[3, 3]
		{
			{ 1.0, 0.0, 0.0 },
			{ 0.0, 1.0, 0.0 },
			{ 0.0, 0.0, 1.0 }
		};
		for (int i = 0; i < 50; i++)
		{
			if (Math.Abs(array[0, 1]) + Math.Abs(array[0, 2]) + Math.Abs(array[1, 2]) < 1E-12)
			{
				break;
			}
			for (int j = 0; j < 2; j++)
			{
				for (int k = j + 1; k < 3; k++)
				{
					if (!(Math.Abs(array[j, k]) < 1E-15))
					{
						double num = (array[k, k] - array[j, j]) / (2.0 * array[j, k]);
						double num2 = (double)Math.Sign(num) / (Math.Abs(num) + Math.Sqrt(num * num + 1.0));
						if (num == 0.0)
						{
							num2 = 1.0;
						}
						double num3 = 1.0 / Math.Sqrt(num2 * num2 + 1.0);
						double num4 = num2 * num3;
						for (int l = 0; l < 3; l++)
						{
							double num5 = array[l, j];
							double num6 = array[l, k];
							array[l, j] = num3 * num5 - num4 * num6;
							array[l, k] = num4 * num5 + num3 * num6;
						}
						for (int m = 0; m < 3; m++)
						{
							double num7 = array[j, m];
							double num8 = array[k, m];
							array[j, m] = num3 * num7 - num4 * num8;
							array[k, m] = num4 * num7 + num3 * num8;
						}
						for (int n = 0; n < 3; n++)
						{
							double num9 = array2[n, j];
							double num10 = array2[n, k];
							array2[n, j] = num3 * num9 - num4 * num10;
							array2[n, k] = num4 * num9 + num3 * num10;
						}
					}
				}
			}
		}
		return (vals: new double[3]
		{
			array[0, 0],
			array[1, 1],
			array[2, 2]
		}, vecs: array2);
	}
}
