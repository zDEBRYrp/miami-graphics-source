using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using ImageMagick;
using MiamiGraphics.Core.Services.Arena;
using MiamiGraphics.Core.Services.Vegetation.Build;
using MiamiGraphics.Core.Services.Vegetation.Contract;
using MiamiGraphics.Core.Services.Vegetation.Data;
using MiamiGraphics.Core.Services.Vegetation.Formats;
using MiamiGraphics.Core.Services.Vegetation.Index;
using MiamiGraphics.Core.System;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;
using SharpGLTF.Materials;
using SharpGLTF.Scenes;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public static class VegetationSceneExporter
{
	private sealed class EntOut
	{
		public string A = "";

		public Vector3 P;

		public Quaternion Q = Quaternion.Identity;

		public Vector3 S = Vector3.One;

		public string? Ymap;

		public uint Tint;

		public uint Flags;

		public bool Horizon;
	}

	private sealed record KeyInfo(string TexName, string? File, string Shader, bool Layer, string Archetype, int W, int H);

	private sealed class MaterialRefs
	{
		private sealed class Sets
		{
			public required HashSet<string> Leaves;

			public required HashSet<string> Cards;

			public required HashSet<string> Hedge;

			public required HashSet<string> HedgePal;

			public required HashSet<string> Lawns;

			public required HashSet<string> Palettes;

			public required HashSet<string> Plants;

			public required HashSet<string> Green;
		}

		private readonly IReadOnlyDictionary<string, byte[]> _plain;

		private readonly VegetationInventory _inv;

		private readonly Dictionary<string, ResourceTextures?> _rt = new Dictionary<string, ResourceTextures>(StringComparer.OrdinalIgnoreCase);

		private readonly Dictionary<string, Sets> _sets = new Dictionary<string, Sets>(StringComparer.OrdinalIgnoreCase);

		public MaterialRefs(IReadOnlyDictionary<string, byte[]> plain, VegetationInventory inv)
		{
			_plain = plain;
			_inv = inv;
		}

		private static HashSet<string> H(IEnumerable<string> s)
		{
			return new HashSet<string>(s, StringComparer.OrdinalIgnoreCase);
		}

		private Sets SetsOf(VegFile f)
		{
			if (_sets.TryGetValue(f.Name, out Sets value))
			{
				return value;
			}
			return _sets[f.Name] = new Sets
			{
				Leaves = H(f.Leaves),
				Cards = H(f.Cards),
				Hedge = H(f.Hedge),
				HedgePal = H(f.HedgePalettes),
				Lawns = H(f.Lawns),
				Palettes = H(f.Palettes),
				Plants = H(f.Plants),
				Green = H(f.Green.Select((VegGreenTexture g) => g.Texture))
			};
		}

		public VegFile? FileOf(string? file)
		{
			if (file == null)
			{
				return null;
			}
			VegFile vegFile = _inv.Find(file);
			if (vegFile != null)
			{
				return vegFile;
			}
			string text = file.ToLowerInvariant();
			(string, string)[] array = new (string, string)[3]
			{
				("+hidr.ytd", ".ydr"),
				("+hifr.ytd", ".yft"),
				("+hi.ytd", ".ytd")
			};
			for (int i = 0; i < array.Length; i++)
			{
				var (text2, text3) = array[i];
				if (text.EndsWith(text2, StringComparison.Ordinal))
				{
					VegetationInventory inv = _inv;
					string text4 = text;
					int length = text2.Length;
					return inv.Find(text4.Substring(0, text4.Length - length) + text3);
				}
			}
			return null;
		}

		public VegPaletteJson PaletteOf(string texName, string? file)
		{
			VegFile vegFile = FileOf(file);
			string text = texName.ToLowerInvariant();
			if (vegFile == null)
			{
				return new VegPaletteJson
				{
					Role = "none"
				};
			}
			Sets sets = SetsOf(vegFile);
			if ((vegFile.Has(VegKind.Hedge) || vegFile.Has(VegKind.HedgePalette)) && sets.HedgePal.Contains(text))
			{
				return new VegPaletteJson
				{
					Role = "hedge"
				};
			}
			if (vegFile.Has(VegKind.GroundPalette) && sets.Palettes.Contains(text))
			{
				return new VegPaletteJson
				{
					Role = "ground",
					District = vegFile.District
				};
			}
			if (vegFile.Has(VegKind.Leaves) && VegetationPaint.IsTintPalette(text))
			{
				bool flag = VegetationWorld.IsBushFile(vegFile.Name);
				bool flag2 = VegetationWorld.IsGroundCover(vegFile.Name);
				return new VegPaletteJson
				{
					Role = (flag ? "bushes" : "trees"),
					Species = (flag ? null : (vegFile.Species ?? VegetationWorld.SpeciesOf(vegFile.Name))),
					District = (flag2 ? vegFile.District : null),
					Cover = (flag2 ? new bool?(true) : ((bool?)null))
				};
			}
			return new VegPaletteJson
			{
				Role = "none"
			};
		}

		public VegMaterialJson? Describe(string texName, string? file, string shader, bool layer, string archetype)
		{
			VegFile vegFile = FileOf(file);
			string t = texName.ToLowerInvariant();
			string text = null;
			string species = null;
			string text2 = null;
			if (vegFile != null)
			{
				Sets sets = SetsOf(vegFile);
				if (sets.Leaves.Contains(t))
				{
					bool flag = VegetationWorld.IsBushFile(vegFile.Name);
					if (VegetationWorld.IsGroundCover(vegFile.Name))
					{
						text = "groundPlant";
						text2 = "leaves";
					}
					else
					{
						text = (flag ? "bush" : "leaf");
					}
					species = (flag ? "bush" : (vegFile.Species ?? VegetationWorld.SpeciesOf(vegFile.Name)));
				}
				else if (sets.Cards.Contains(t))
				{
					if (VegetationWorld.IsGroundCover(t))
					{
						text = "groundPlant";
						text2 = "cards";
					}
					else
					{
						text = "card";
					}
					species = (VegetationWorld.IsBushCard(t) ? "bush" : VegetationWorld.SpeciesOf(t));
				}
				else if (sets.Hedge.Contains(t))
				{
					text = "hedge";
				}
				else if (sets.HedgePal.Contains(t) || sets.Palettes.Contains(t))
				{
					text = "palette";
				}
				else if (sets.Lawns.Contains(t))
				{
					text = "lawn";
				}
				else if (sets.Green.Contains(t))
				{
					text = (vegFile.Green.Any((VegGreenTexture g) => g.Tint && string.Equals(g.Texture, t, StringComparison.OrdinalIgnoreCase)) ? "lawn" : null);
				}
				else if (sets.Plants.Contains(t))
				{
					text = "groundPlant";
				}
				else if (vegFile.Has(VegKind.Distant) && FileJobRunner.IsDistantAtlas(t))
				{
					text = "terrain";
				}
			}
			if (text == null)
			{
				if (layer || shader.StartsWith("terrain_cb", StringComparison.OrdinalIgnoreCase))
				{
					return null;
				}
				if (!VegetationPaint.IsTintPalette(t))
				{
					return null;
				}
				text = "palette";
			}
			VegMaterialJson vegMaterialJson = new VegMaterialJson
			{
				Role = text,
				Species = species,
				File = (vegFile?.Name ?? file),
				District = vegFile?.District
			};
			if (text2 != null)
			{
				vegMaterialJson.Plant = "cover";
				if (text2 == "cards")
				{
					vegMaterialJson.Card = true;
				}
			}
			VegPlace? vegPlace = vegFile?.Place;
			VegPlace valueOrDefault = default;
			int num;
			if (vegPlace.HasValue)
			{
				valueOrDefault = vegPlace.GetValueOrDefault();
				num = 1;
			}
			else
			{
				num = 0;
			}
			bool flag2 = (byte)num != 0;
			if (flag2)
			{
				bool flag3;
				switch (text)
				{
				case "lawn":
				case "groundPlant":
				case "terrain":
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				flag2 = flag3;
			}
			if (flag2)
			{
				vegMaterialJson.Centre = new float[2] { valueOrDefault.Cx, valueOrDefault.Cy };
			}
			if (text == "palette")
			{
				return vegMaterialJson;
			}
			(byte[], int, int)? tuple = Pixels(file, texName);
			if (tuple.HasValue)
			{
				vegMaterialJson.W = tuple.Value.Item2;
				vegMaterialJson.H = tuple.Value.Item3;
			}
			switch (text)
			{
			case "bush":
			case "leaf":
			case "card":
			case "hedge":
				vegMaterialJson.Salt = VegetationColour.LeafSalt(t);
				if (tuple.HasValue)
				{
					vegMaterialJson.Ref = LeafRef(tuple.Value.Item1, text == "card", text == "hedge");
				}
				break;
			case "lawn":
				if (tuple.HasValue)
				{
					vegMaterialJson.GrassRef = RefJson(GrassRef(tuple.Value.Item1, 0));
				}
				break;
			case "groundPlant":
				if (tuple.HasValue)
				{
					vegMaterialJson.GrassRef = RefJson(GrassRef(tuple.Value.Item1, 64));
				}
				if (text2 != null)
				{
					vegMaterialJson.Salt = VegetationColour.LeafSalt(t);
					if (tuple.HasValue)
					{
						vegMaterialJson.Ref = LeafRef(tuple.Value.Item1, text2 == "cards", leafOnly: false);
					}
				}
				break;
			case "terrain":
				if (tuple.HasValue)
				{
					(VegGrassRef? Grass, VegGrassRef? Sand) tuple2 = DistantRefs(tuple.Value.Item1);
					VegGrassRef? item = tuple2.Grass;
					VegGrassRef? item2 = tuple2.Sand;
					vegMaterialJson.GrassRef = RefJson(item);
					vegMaterialJson.SandRef = RefJson(item2);
				}
				break;
			}
			return vegMaterialJson;
		}

		private (byte[] Rgba, int W, int H)? Pixels(string? file, string texName)
		{
			if (file == null || !_plain.TryGetValue(file, out byte[] value))
			{
				return null;
			}
			if (!_rt.TryGetValue(file, out ResourceTextures value2))
			{
				try
				{
					value2 = ResourceTextures.Open(value, file);
				}
				catch
				{
					value2 = null;
				}
				_rt[file] = value2;
			}
			TexRef texRef = value2?.FindAll(texName).FirstOrDefault((TexRef x) => TextureCodec.CanDecode(x.Format));
			if (value2 == null || texRef == null)
			{
				return null;
			}
			try
			{
				return VegetationSheets.DecodeLevel(value2, texRef, 0);
			}
			catch
			{
				return null;
			}
		}

		public static double? LeafRef(byte[] rgba, bool card, bool leafOnly)
		{
			double num = 0.0;
			long num2 = 0L;
			for (int i = 0; i + 3 < rgba.Length; i += 4)
			{
				if (rgba[i + 3] >= 8)
				{
					double r = (int)rgba[i];
					double g = (int)rgba[i + 1];
					double b = (int)rgba[i + 2];
					if ((!card || !(VegetationColour.LeafWeight(r, g, b) < 0.5)) && (!leafOnly || !(VegetationColour.WallLeafWeight(r, g, b) < 0.5)))
					{
						num += VegetationColour.Luma709(r, g, b) / 255.0;
						num2++;
					}
				}
			}
			if (num2 == 0L)
			{
				return null;
			}
			return Math.Round(Math.Clamp(num / (double)num2, 0.0001, 1.0), 5);
		}

		public static VegGrassRef? GrassRef(byte[] rgba, int alphaMin)
		{
			GrassReference grassReference = new GrassReference();
			for (int i = 0; i + 3 < rgba.Length; i += 4)
			{
				if (rgba[i + 3] >= alphaMin)
				{
					double r = (double)(int)rgba[i] / 255.0;
					double g = (double)(int)rgba[i + 1] / 255.0;
					double b = (double)(int)rgba[i + 2] / 255.0;
					var (h, s, _) = VegetationColour.RgbToHsl(r, g, b);
					grassReference.Add(r, g, b, GrassColour.GrassWeight(h, s));
				}
			}
			return grassReference.Result();
		}

		public static (VegGrassRef? Grass, VegGrassRef? Sand) DistantRefs(byte[] rgba)
		{
			GrassReference grassReference = new GrassReference();
			GrassReference grassReference2 = new GrassReference();
			for (int i = 0; i + 3 < rgba.Length; i += 4)
			{
				double r = (double)(int)rgba[i] / 255.0;
				double g = (double)(int)rgba[i + 1] / 255.0;
				double b = (double)(int)rgba[i + 2] / 255.0;
				(double H, double S, double L) tuple = VegetationColour.RgbToHsl(r, g, b);
				double item = tuple.H;
				double item2 = tuple.S;
				double item3 = tuple.L;
				double num = GrassColour.GrassWeight(item, item2);
				double num2 = GrassColour.SandWeight(item, item2, item3);
				if (num >= num2 && num > 0.0)
				{
					grassReference.Add(r, g, b, num);
				}
				else if (num2 > 0.0)
				{
					grassReference2.Add(r, g, b, num2);
				}
			}
			return (Grass: grassReference.Result(), Sand: grassReference2.Result());
		}

		private static VegRefJson? RefJson(VegGrassRef? r)
		{
			if (r.HasValue)
			{
				VegGrassRef valueOrDefault = r.GetValueOrDefault();
				return new VegRefJson
				{
					Y = Math.Round(valueOrDefault.Y, 5),
					Angle = Math.Round(valueOrDefault.Angle, 5),
					Sat = Math.Round(valueOrDefault.Saturation, 5)
				};
			}
			return null;
		}
	}

	public const int ExportVersion = 2;

	public const int VegTextureSize = 1024;

	public const int OtherTextureSize = 512;

	public const int HorizonTextureSize = 256;

	public const long TextureVramBudget = 209715200L;

	private static readonly HashSet<string> LeafRoles = new HashSet<string>(StringComparer.Ordinal) { "leaf", "card", "bush", "hedge", "groundPlant" };

	private const float MarkerZ = -9999f;

	public const string GroundArchetype = "veg_nursery_ground";

	private const string DoneFile = "done.json";

	private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

	public static string CacheKey(VegLocation location, VegetationGameIndex index, GreenPack? green)
	{
		string value = ((green != null && File.Exists(green.Path)) ? new FileInfo(green.Path).Length.ToString() : "-");
		string s = $"{index.Fingerprint}|v{2}|ex{3}|veg{2}|{VegetationLocations.HashOf(location)}|{value}";
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant().Substring(0, 20);
	}

	public static string CacheRoot(string locationId)
	{
		return AppDataRoot.Dir("vegetation", "scenes", locationId);
	}

	public static VegSceneResult? TryLoadDone(string dir, string? key = null)
	{
		try
		{
			string path = Path.Combine(dir, "done.json");
			if (!File.Exists(path) || !File.Exists(Path.Combine(dir, "scene.json")))
			{
				return null;
			}
			VegSceneResult vegSceneResult = JsonSerializer.Deserialize<VegSceneResult>(File.ReadAllText(path));
			if (vegSceneResult == null || (key != null && vegSceneResult.Key != key))
			{
				return null;
			}
			vegSceneResult.Dir = dir;
			return vegSceneResult;
		}
		catch
		{
			return null;
		}
	}

	public static async Task<VegSceneResult> GetOrExportAsync(VegLocation location, VegetationGameIndex index, VegetationInventory inventory, GreenPack? green, IProgress<VegProgress>? progress = null, CancellationToken ct = default(CancellationToken), string? root = null)
	{
		if (root == null)
		{
			root = CacheRoot(location.Id);
		}
		Directory.CreateDirectory(root);
		string key = CacheKey(location, index, green);
		string dir = Path.Combine(root, key);
		SemaphoreSlim gate = Locks.GetOrAdd(Path.GetFullPath(root), (string _) => new SemaphoreSlim(1, 1));
		await gate.WaitAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			VegSceneResult vegSceneResult = TryLoadDone(dir, key);
			if (vegSceneResult != null)
			{
				vegSceneResult.FromCache = true;
				try
				{
					Directory.SetLastWriteTimeUtc(dir, DateTime.UtcNow);
				}
				catch
				{
				}
				progress?.Report(new VegProgress("scene", "done", 1, 1, location.Id));
				return vegSceneResult;
			}
			VegSceneResult result = await ExportAsync(location, index, inventory, green, dir, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
			Prune(root, dir);
			return result;
		}
		finally
		{
			gate.Release();
		}
	}

	public static void Prune(string root, string keep)
	{
		try
		{
			List<DirectoryInfo> list = (from d in Directory.GetDirectories(root)
				where !string.Equals(Path.GetFullPath(d), Path.GetFullPath(keep), StringComparison.OrdinalIgnoreCase)
				select new DirectoryInfo(d) into d
				orderby d.LastWriteTimeUtc descending
				select d).ToList();
			bool flag = false;
			foreach (DirectoryInfo item in list)
			{
				bool flag2 = item.Name.Contains(".copy-", StringComparison.Ordinal);
				if (flag2 && DateTime.UtcNow - item.LastWriteTimeUtc < TimeSpan.FromHours(1.0))
				{
					continue;
				}
				if (!flag2 && !flag && File.Exists(Path.Combine(item.FullName, "done.json")))
				{
					flag = true;
					continue;
				}
				try
				{
					item.Delete(recursive: true);
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
	}

	public static Task<VegSceneResult> ExportAsync(VegLocation location, VegetationGameIndex index, VegetationInventory inventory, GreenPack? green, string outDir, IProgress<VegProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return Task.Run(() => Export(location, index, inventory, green, outDir, progress, ct), ct);
	}

	private static void EnsureNames(VegLocation loc)
	{
		foreach (VegLocationFile file in loc.Files)
		{
			Name(Path.GetFileNameWithoutExtension(file.Name));
		}
		foreach (string archetype in loc.Archetypes)
		{
			Name(archetype);
		}
		foreach (FlowerKindInfo flowerKind in VegetationWorld.FlowerKinds)
		{
			Name(flowerKind.Model);
			Name(flowerKind.Dictionary);
		}
		foreach (string smallGrassModel in VegetationWorld.SmallGrassModels)
		{
			Name(smallGrassModel);
		}
		foreach (TreeKindInfo treeKind in VegetationWorld.TreeKinds)
		{
			foreach (string model in treeKind.Models)
			{
				Name(model);
			}
		}
		VegNursery nursery = loc.Nursery;
		if (nursery == null)
		{
			return;
		}
		foreach (VegNurseryTree tree in nursery.Trees)
		{
			Name(tree.Model);
		}
		foreach (string item in nursery.Grass)
		{
			Name(item);
		}
		if (nursery.Bush != null)
		{
			Name(nursery.Bush);
		}
		if (nursery.Hedge != null)
		{
			Name(nursery.Hedge);
		}
		static void Name(string n)
		{
			if (!string.IsNullOrWhiteSpace(n))
			{
				string text = n.ToLowerInvariant();
				JenkIndex.Ensure(text);
				int num = text.IndexOf('+');
				if (num > 0)
				{
					JenkIndex.Ensure(text.Substring(0, num));
				}
			}
		}
	}

	private static string NameOf(uint hash)
	{
		string text = JenkIndex.TryGetString(hash);
		if (!string.IsNullOrEmpty(text))
		{
			return text.ToLowerInvariant();
		}
		return $"0x{hash:X8}";
	}

	private static VegSceneResult Export(VegLocation loc, VegetationGameIndex index, VegetationInventory inventory, GreenPack? green, string outDir, IProgress<VegProgress>? progress, CancellationToken ct)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		List<string> list = new List<string>();
		List<string> log = new List<string>();
		EnsureNames(loc);
		P("collect", 0, loc.Files.Count);
		Dictionary<string, byte[]> plain = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		List<(string, YmapFile)> list2 = new List<(string, YmapFile)>();
		List<(string, byte[], string)> list3 = new List<(string, byte[], string)>();
		long num = 0L;
		int num2 = 0;
		int num3 = 0;
		string key;
		foreach (VegLocationFile file in loc.Files)
		{
			ct.ThrowIfCancellationRequested();
			P("collect", ++num3, loc.Files.Count);
			VegSource vegSource = index.Find(file.Name);
			if (vegSource == null)
			{
				list.Add("нет в игре: " + file.Name);
				continue;
			}
			byte[] array;
			try
			{
				array = index.Read(vegSource, ct);
			}
			catch (Exception ex) when (!(ex is OperationCanceledException) && !(ex is VegIndexStaleException))
			{
				list.Add(file.Name + ": " + ex.Message);
				continue;
			}
			num += array.Length;
			num2++;
			key = file.Role;
			if (!(key == "map"))
			{
				if (key == "grass")
				{
					list3.Add((file.Name.ToLowerInvariant(), array, inventory.FindGrassMap(file.Name)?.District ?? VegetationWorld.AreaOfMapName(file.Name)));
				}
				else
				{
					plain[file.Name.ToLowerInvariant()] = array;
				}
				continue;
			}
			try
			{
				YmapFile ymapFile = new YmapFile();
				ymapFile.Load(array);
				list2.Add((file.Name.ToLowerInvariant(), ymapFile));
			}
			catch (Exception ex2)
			{
				list.Add(file.Name + ": " + ex2.Message);
			}
		}
		Dictionary<uint, Archetype> archs = new Dictionary<uint, Archetype>();
		foreach (KeyValuePair<string, byte[]> item3 in plain.Where((KeyValuePair<string, byte[]> kv) => kv.Key.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase)).ToList())
		{
			item3.Deconstruct(out key, out var value);
			string text = key;
			byte[] data = value;
			try
			{
				YtypFile ytypFile = new YtypFile();
				ytypFile.Load(data);
				Archetype[] array2 = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
				foreach (Archetype archetype in array2)
				{
					archs[archetype.Hash] = archetype;
					uint hash = archetype._BaseArchetypeDef.name.Hash;
					if (hash != 0 && hash != (uint)archetype.Hash)
					{
						archs.TryAdd(hash, archetype);
					}
				}
			}
			catch (Exception ex3)
			{
				list.Add(text + ": " + ex3.Message);
			}
		}
		List<EntOut> list4 = new List<EntOut>();
		List<VegCamera> cameras;
		uint value2;
		if (loc.Synthetic)
		{
			var (list5, list6) = VegetationLocations.NurseryLayout(loc, RadiusOf);
			foreach (VegetationLocations.NurserySpot item4 in list5)
			{
				if (!archs.ContainsKey(JenkHash.GenHash(item4.Model)))
				{
					list.Add("архетип " + item4.Model);
					continue;
				}
				list4.Add(new EntOut
				{
					A = item4.Model,
					P = item4.Position,
					Q = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, item4.Yaw)
				});
			}
			cameras = list6;
		}
		else
		{
			foreach (VegPickedEntity item5 in VegetationLocations.PickEntities(loc, list2, (uint num14) => (!archs.TryGetValue(num14, out Archetype value6)) ? (((float, bool)?)null) : new (float, bool)?((value6._BaseArchetypeDef.bsRadius, VegetationLocations.IsPlant(NameOf(num14), inventory)))))
			{
				string text2 = NameOf(item5.Archetype);
				if (text2.StartsWith("0x", StringComparison.Ordinal))
				{
					value2 = item5.Archetype;
					text2 = "h_" + value2.ToString("x8");
				}
				CEntityDef def = item5.Def;
				list4.Add(new EntOut
				{
					A = text2,
					P = new Vector3(def.position.X, def.position.Y, def.position.Z),
					Q = new Quaternion(def.rotation.X, def.rotation.Y, def.rotation.Z, def.rotation.W),
					S = new Vector3(def.scaleXY, def.scaleXY, def.scaleZ),
					Ymap = item5.Ymap,
					Tint = def.tintValue,
					Flags = def.flags,
					Horizon = (item5.Pick == VegPick.Horizon)
				});
			}
			cameras = loc.Cameras;
		}
		HashSet<string> hashSet = new HashSet<string>(from e in list4
			where e.Horizon
			select e.A, StringComparer.OrdinalIgnoreCase);
		HashSet<string> placeNames = new HashSet<string>(from e in list4
			where !e.Horizon
			select e.A, StringComparer.OrdinalIgnoreCase);
		hashSet.ExceptWith(placeNames);
		P("grass", 0, 1);
		GrassCollection grassCollection = (loc.Synthetic ? GrassBatchesExport.Synthetic(loc, inventory) : GrassBatchesExport.Collect(loc, list3, inventory, ct));
		list.AddRange(grassCollection.Missing);
		Vector3 centreV = loc.CentreV;
		List<ArenaEntity> list7 = new List<ArenaEntity>();
		SortedSet<string> markerModels = new SortedSet<string>(grassCollection.Models.Keys, StringComparer.Ordinal);
		foreach (FlowerKindInfo flowerKind in VegetationWorld.FlowerKinds)
		{
			markerModels.Add(flowerKind.Model);
		}
		foreach (string item6 in markerModels)
		{
			if (!plain.ContainsKey(item6 + ".ydr") && !plain.ContainsKey(item6 + ".yft"))
			{
				list.Add("модель травы " + item6);
				continue;
			}
			list7.Add(new ArenaEntity
			{
				ArchetypeHash = JenkHash.GenHash(item6),
				Archetype = item6,
				Room = "exterior",
				Mlo = "exterior",
				Position = new Vector3(centreV.X, centreV.Y, -9999f),
				Orientation = Quaternion.Identity,
				Scale = Vector3.One
			});
		}
		List<ArenaEntity> first = list4.Select((EntOut e) =>
		{
			ArenaEntity arenaEntity = new ArenaEntity();
			uint archetypeHash;
			if (!e.A.StartsWith("h_", StringComparison.Ordinal))
			{
				archetypeHash = JenkHash.GenHash(e.A);
			}
			else
			{
				string a = e.A;
				archetypeHash = Convert.ToUInt32(a.Substring(2, a.Length - 2), 16);
			}
			arenaEntity.ArchetypeHash = archetypeHash;
			arenaEntity.Archetype = e.A;
			arenaEntity.Room = "exterior";
			arenaEntity.Mlo = "exterior";
			arenaEntity.Position = e.P;
			arenaEntity.Orientation = ((e.Q == Quaternion.Identity) ? e.Q : Quaternion.Normalize(Quaternion.Inverse(e.Q)));
			arenaEntity.Scale = e.S;
			arenaEntity.Tint = e.Tint;
			arenaEntity.Flags = e.Flags;
			return arenaEntity;
		}).ToList();
		var value3 = new
		{
			v = 1,
			location = "veg:" + loc.Id,
			entities = Array.Empty<object>(),
			mlos = Array.Empty<object>()
		};
		Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(plain, StringComparer.OrdinalIgnoreCase)
		{
			["entities.json"] = JsonSerializer.SerializeToUtf8Bytes(value3),
			["gtxd.meta"] = Encoding.UTF8.GetBytes(GtxdMeta(loc.Parents))
		};
		string text3 = Path.Combine(Path.GetTempPath(), "mgveg", Guid.NewGuid().ToString("N").Substring(0, 8));
		try
		{
			if (Directory.Exists(text3))
			{
				Directory.Delete(text3, recursive: true);
			}
			Directory.CreateDirectory(text3);
			ArenaBase b = ArenaBase.OpenFiles("veg:" + loc.Id, files);
			Dictionary<string, YddFile?> ydds = new Dictionary<string, YddFile>(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, string> extFile = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			HashSet<string> vegModels = new HashSet<string>(markerModels, StringComparer.OrdinalIgnoreCase);
			foreach (string item7 in placeNames)
			{
				if (VegetationLocations.IsPlant(item7, inventory) || IsGrassModel(item7, inventory))
				{
					vegModels.Add(item7);
				}
			}
			HashSet<string> near = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, float> dictionary = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
			foreach (EntOut item8 in list4)
			{
				uint num5;
				if (!item8.A.StartsWith("h_", StringComparison.Ordinal))
				{
					num5 = JenkHash.GenHash(item8.A);
				}
				else
				{
					key = item8.A;
					num5 = Convert.ToUInt32(key.Substring(2, key.Length - 2), 16);
				}
				uint key2 = num5;
				float num6 = (archs.TryGetValue(key2, out Archetype value4) ? (value4._BaseArchetypeDef.bsRadius * Math.Max(Math.Abs(item8.S.X), Math.Abs(item8.S.Z))) : 0f);
				float num7 = (loc.Synthetic ? 0f : Math.Max(0f, new Vector2(item8.P.X - centreV.X, item8.P.Y - centreV.Y).Length() - num6));
				dictionary[item8.A] = Math.Min(dictionary.GetValueOrDefault(item8.A, float.MaxValue), num7);
				if (!item8.Horizon && num7 <= loc.Radius)
				{
					near.Add(item8.A);
				}
			}
			P("models", 0, 1);
			ArenaSceneExporter.Export(b, text3, new ArenaSceneExporter.Options
			{
				HdTextures = true,
				MaxTextureSize = 512,
				MaxTextureFor = CapOf,
				ResolveExternal = Resolve,
				ExtraEntities = first.Concat(list7).ToList(),
				Log = (string l) =>
				{
					log.Add(l);
				}
			});
			P("models", 1, 1);
			ct.ThrowIfCancellationRequested();
			string path = Path.Combine(text3, "scene.json");
			JsonObject jsonObject = JsonNode.Parse(File.ReadAllBytes(path)).AsObject();
			JsonArray jsonArray = jsonObject["entities"].AsArray();
			for (int num8 = jsonArray.Count - 1; num8 >= 0; num8--)
			{
				float? num9 = jsonArray[num8]?["p"]?[2]?.GetValue<float>();
				if (num9.HasValue)
				{
					float valueOrDefault = num9.GetValueOrDefault();
					if (valueOrDefault <= -9998f)
					{
						jsonArray.RemoveAt(num8);
					}
				}
			}
			JsonObject jsonObject2 = jsonObject["archetypes"].AsObject();
			JsonObject textures = jsonObject["textures"].AsObject();
			SceneVegBlock sceneVegBlock = new SceneVegBlock
			{
				Location = new VegLocationJson
				{
					Id = loc.Id,
					Centre = F(centreV),
					Radius = loc.Radius
				},
				Cameras = cameras,
				Albedo = Math.Round(inventory.Albedo.Y, 5),
				GreenColour = $"#{inventory.Albedo.R:x2}{inventory.Albedo.G:x2}{inventory.Albedo.B:x2}"
			};
			MaterialRefs materialRefs = new MaterialRefs(plain, inventory);
			int num10 = 0;
			List<(string, KeyInfo)> list8 = CollectKeys(jsonObject2, textures, extFile);
			foreach (KeyValuePair<string, JsonNode> item9 in jsonObject2)
			{
				item9.Deconstruct(out key, out var value5);
				foreach (JsonNode item10 in value5?["meshes"]?.AsArray() ?? new JsonArray())
				{
					string text4 = item10?["key"]?.GetValue<string>();
					if (text4 != null && !textures.ContainsKey(text4))
					{
						list.Add("лист " + text4);
					}
				}
			}
			foreach (var (key3, keyInfo) in list8)
			{
				ct.ThrowIfCancellationRequested();
				P("textures", ++num10, list8.Count);
				VegMaterialJson vegMaterialJson = materialRefs.Describe(keyInfo.TexName, keyInfo.File, keyInfo.Shader, keyInfo.Layer, keyInfo.Archetype);
				if (vegMaterialJson != null)
				{
					if (vegMaterialJson.Role == "palette")
					{
						sceneVegBlock.Palettes[key3] = materialRefs.PaletteOf(keyInfo.TexName, keyInfo.File);
					}
					else
					{
						sceneVegBlock.Materials[key3] = vegMaterialJson;
					}
				}
			}
			foreach (var (key4, keyInfo2) in CollectPalettes(jsonObject2, textures, extFile))
			{
				sceneVegBlock.Palettes.TryAdd(key4, materialRefs.PaletteOf(keyInfo2.TexName, keyInfo2.File));
			}
			List<(string, KeyInfo, VegFile, int)> list9 = new List<(string, KeyInfo, VegFile, int)>();
			if (green != null)
			{
				foreach (var item11 in list8)
				{
					string item = item11.Item1;
					KeyInfo item2 = item11.Item2;
					VegFile vegFile = materialRefs.FileOf(item2.File);
					if (vegFile == null || vegFile.Green.Count == 0)
					{
						continue;
					}
					int num11 = -1;
					for (int num12 = 0; num12 < vegFile.Green.Count; num12++)
					{
						if (num11 >= 0)
						{
							break;
						}
						if (string.Equals(vegFile.Green[num12].Texture, item2.TexName, StringComparison.OrdinalIgnoreCase))
						{
							num11 = num12;
						}
					}
					if (num11 >= 0)
					{
						list9.Add((item, item2, vegFile, vegFile.Green[num11].Image));
					}
				}
			}
			HashSet<string> leafKeys = new HashSet<string>(from kv in sceneVegBlock.Materials
				where LeafRoles.Contains(kv.Value.Role)
				select kv.Key, StringComparer.Ordinal);
			FitTextures(textures, jsonObject2, text3, leafKeys, new HashSet<string>(sceneVegBlock.Palettes.Keys, StringComparer.Ordinal), dictionary, list9.GroupBy(((string Key, KeyInfo Info, VegFile File, int Image) sp) => sp.Image).Sum((IGrouping<int, (string Key, KeyInfo Info, VegFile File, int Image)> g) => g.Max(((string Key, KeyInfo Info, VegFile File, int Image) sp) => TextureCost(textures[sp.Key] as JsonObject))), log);
			foreach (var (text5, keyInfo3, vegFile2, num13) in list9)
			{
				try
				{
					int w = textures[text5]?["pw"]?.GetValue<int>() ?? keyInfo3.W;
					int h = textures[text5]?["ph"]?.GetValue<int>() ?? keyInfo3.H;
					string text6 = WriteGreen(green, num13, w, h, text3, textures, keyInfo3.TexName);
					if (text6 != null)
					{
						sceneVegBlock.Swaps[text5] = new VegSwapJson
						{
							Key = text6,
							District = vegFile2.District
						};
					}
				}
				catch (Exception ex4)
				{
					list.Add($"лист мода {num13}: {ex4.Message}");
				}
			}
			VegNursery nursery = loc.Nursery;
			if (nursery != null)
			{
				string lawnFile = nursery.LawnFile;
				if (lawnFile != null)
				{
					string lawnTexture = nursery.LawnTexture;
					if (lawnTexture != null)
					{
						(string, VegMaterialJson)? tuple5 = WriteLawn(loc, nursery, lawnFile.ToLowerInvariant(), lawnTexture, plain, text3, jsonObject2, textures, jsonArray, materialRefs);
						if (tuple5.HasValue)
						{
							sceneVegBlock.Ground = new VegGroundJson
							{
								Key = tuple5.Value.Item1,
								Size = nursery.Size
							};
							sceneVegBlock.Materials[tuple5.Value.Item1] = tuple5.Value.Item2;
						}
						else
						{
							list.Add("газон " + lawnFile + ":" + lawnTexture);
						}
					}
				}
			}
			if (grassCollection.Batches.Count > 0)
			{
				P("grass", 0, 1);
				GrassBatchesExport.WriteBin(grassCollection, text3);
				sceneVegBlock.Grass = new VegGrassJson
				{
					Batches = grassCollection.Batches
				};
				foreach (KeyValuePair<string, uint> model in grassCollection.Models)
				{
					model.Deconstruct(out key, out value2);
					string text7 = key;
					uint hash2 = value2;
					VegBlade vegBlade = inventory.Blade(hash2);
					if (!(vegBlade == null))
					{
						sceneVegBlock.Blades[text7] = new VegBladeJson
						{
							Model = text7,
							Sheet = (from v in vegBlade.Sheet.Take(3)
								select Math.Round(v, 4)).ToArray(),
							Mean = (from v in vegBlade.Mean.Take(3)
								select Math.Round(v, 4)).ToArray()
						};
					}
				}
				P("grass", 1, 1);
			}
			foreach (FlowerKindInfo flowerKind2 in VegetationWorld.FlowerKinds)
			{
				if (jsonObject2.ContainsKey(flowerKind2.Model))
				{
					sceneVegBlock.Flowers[flowerKind2.Id] = new VegFlowerJson
					{
						Model = flowerKind2.Model,
						Scale = flowerKind2.Scale.ToArray(),
						Tint = ((IEnumerable<byte>)flowerKind2.Tint).Select((Func<byte, int>)((byte x) => x)).ToArray()
					};
				}
				else
				{
					list.Add("цветы " + flowerKind2.Id);
				}
			}
			sceneVegBlock.Missing = list.Distinct(StringComparer.Ordinal).ToList();
			jsonObject["veg"] = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(sceneVegBlock, SceneVegBlock.JsonOptions));
			File.WriteAllText(path, jsonObject.ToJsonString(new JsonSerializerOptions
			{
				WriteIndented = false
			}));
			if (log.Count > 0)
			{
				File.WriteAllLines(Path.Combine(text3, "export.log"), log);
			}
			VegSceneResult vegSceneResult = new VegSceneResult();
			vegSceneResult.Id = loc.Id;
			vegSceneResult.Key = Path.GetFileName(outDir.TrimEnd('\\', '/'));
			vegSceneResult.SourceFiles = num2;
			vegSceneResult.SourceBytes = num;
			vegSceneResult.Entities = jsonArray.Count;
			vegSceneResult.PlaceEntities = Enumerable.Count(list4, (EntOut e) => !e.Horizon);
			vegSceneResult.HorizonEntities = Enumerable.Count(list4, (EntOut e) => e.Horizon);
			vegSceneResult.Archetypes = jsonObject2.Count;
			vegSceneResult.Textures = textures.Count;
			vegSceneResult.Batches = grassCollection.Batches.Count;
			vegSceneResult.Instances = grassCollection.Count;
			vegSceneResult.Swaps = sceneVegBlock.Swaps.Count;
			vegSceneResult.TextureVram = TextureVramOf(textures);
			vegSceneResult.Missing = sceneVegBlock.Missing.Concat(((jsonObject["missing"] as JsonArray) ?? new JsonArray()).Select((JsonNode n) => "модель " + n)).ToList();
			VegSceneResult vegSceneResult2 = vegSceneResult;
			foreach (VegMaterialJson value10 in sceneVegBlock.Materials.Values)
			{
				vegSceneResult2.Roles[value10.Role] = vegSceneResult2.Roles.GetValueOrDefault(value10.Role) + 1;
			}
			if (sceneVegBlock.Palettes.Count > 0)
			{
				vegSceneResult2.Roles["palette"] = sceneVegBlock.Palettes.Count;
			}
			List<FileInfo> list10 = (from p in Directory.EnumerateFiles(text3, "*", SearchOption.AllDirectories)
				select new FileInfo(p)).ToList();
			vegSceneResult2.Files = list10.Count + 1;
			vegSceneResult2.Bytes = list10.Sum((FileInfo f) => f.Length);
			vegSceneResult2.Seconds = Math.Round(stopwatch.Elapsed.TotalSeconds, 2);
			File.WriteAllText(Path.Combine(text3, "done.json"), JsonSerializer.Serialize(vegSceneResult2, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
			MoveInto(text3, outDir);
			vegSceneResult2.Dir = outDir;
			P("done", 1, 1);
			return vegSceneResult2;
			int CapOf(string name)
			{
				if (!markerModels.Contains(name))
				{
					if (!near.Contains(name))
					{
						if (!placeNames.Contains(name) || !vegModels.Contains(name))
						{
							return 256;
						}
						return 512;
					}
					if (!vegModels.Contains(name))
					{
						return 512;
					}
					return 1024;
				}
				return 1024;
			}
			ArenaSceneExporter.ExternalModel? Resolve(uint key5, string name)
			{
				if (!archs.TryGetValue(key5, out Archetype value6))
				{
					return null;
				}
				CBaseArchetypeDef baseArchetypeDef = value6._BaseArchetypeDef;
				if (baseArchetypeDef.drawableDictionary.Hash == 0)
				{
					return null;
				}
				string text8 = NameOf(baseArchetypeDef.drawableDictionary.Hash) + ".ydd";
				if (!ydds.TryGetValue(text8, out YddFile value7))
				{
					value7 = null;
					if (plain.TryGetValue(text8, out byte[] value8))
					{
						try
						{
							value7 = new YddFile();
							value7.Load(value8);
						}
						catch (Exception ex5)
						{
							log.Add(text8 + ": " + ex5.Message);
							value7 = null;
						}
					}
					ydds[text8] = value7;
				}
				if (value7?.Dict == null)
				{
					return null;
				}
				if (!value7.Dict.TryGetValue(baseArchetypeDef.assetName.Hash, out var value9) && !value7.Dict.TryGetValue(key5, out value9))
				{
					return null;
				}
				extFile[name] = text8;
				string text9 = ((baseArchetypeDef.textureDictionary.Hash != 0) ? NameOf(baseArchetypeDef.textureDictionary.Hash) : null);
				return new ArenaSceneExporter.ExternalModel
				{
					Name = name,
					TxdName = ((text9 != null && !text9.StartsWith("0x", StringComparison.Ordinal)) ? text9 : null),
					Drawable = value9
				};
			}
		}
		catch
		{
			try
			{
				if (Directory.Exists(text3))
				{
					Directory.Delete(text3, recursive: true);
				}
			}
			catch
			{
			}
			throw;
		}
		static float[] F(Vector3 v)
		{
			return new float[3] { v.X, v.Y, v.Z };
		}
		void P(string phase, int done, int total)
		{
			progress?.Report(new VegProgress("scene", phase, done, total, loc.Id));
		}
		float? RadiusOf(string model)
		{
			if (!archs.TryGetValue(JenkHash.GenHash(model.ToLowerInvariant()), out Archetype value6))
			{
				return null;
			}
			return value6._BaseArchetypeDef.bsRadius;
		}
	}

	private static void MoveInto(string tmp, string outDir)
	{
		outDir = Path.GetFullPath(outDir);
		Directory.CreateDirectory(Path.GetDirectoryName(outDir));
		if (Directory.Exists(outDir))
		{
			Directory.Delete(outDir, recursive: true);
		}
		if (string.Equals(Path.GetPathRoot(Path.GetFullPath(tmp)), Path.GetPathRoot(outDir), StringComparison.OrdinalIgnoreCase))
		{
			Directory.Move(tmp, outDir);
			return;
		}
		string text = outDir + ".copy-" + Guid.NewGuid().ToString("N").Substring(0, 6);
		foreach (string item in Directory.EnumerateFiles(tmp, "*", SearchOption.AllDirectories))
		{
			string text2 = Path.Combine(text, Path.GetRelativePath(tmp, item));
			Directory.CreateDirectory(Path.GetDirectoryName(text2));
			File.Copy(item, text2, overwrite: true);
		}
		Directory.Move(text, outDir);
		try
		{
			Directory.Delete(tmp, recursive: true);
		}
		catch
		{
		}
	}

	private static void FitTextures(JsonObject textures, JsonObject archetypes, string dir, HashSet<string> leafKeys, HashSet<string> palettes, IReadOnlyDictionary<string, float> archDist, long reserve, List<string> log)
	{
		Dictionary<string, float> dist = new Dictionary<string, float>(StringComparer.Ordinal);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		string key;
		JsonNode value;
		foreach (KeyValuePair<string, JsonNode> archetype in archetypes)
		{
			archetype.Deconstruct(out key, out value);
			string key2 = key;
			JsonNode jsonNode = value;
			float d = (archDist.TryGetValue(key2, out var value2) ? value2 : 0f);
			foreach (JsonNode item3 in jsonNode?["meshes"]?.AsArray() ?? new JsonArray())
			{
				Use(item3?["key"]?.GetValue<string>(), d);
				if (!(item3?["terr"] is JsonObject jsonObject))
				{
					continue;
				}
				foreach (JsonNode item4 in jsonObject["l"]?.AsArray() ?? new JsonArray())
				{
					Use(item4?.GetValue<string>(), d);
				}
				string text = jsonObject["m"]?.GetValue<string>();
				if (text != null)
				{
					Use(text, d);
					hashSet.Add(text);
				}
			}
		}
		Dictionary<string, (JsonObject T, int Size, int Now)> plan = new Dictionary<string, (JsonObject, int, int)>(StringComparer.Ordinal);
		foreach (KeyValuePair<string, JsonNode> texture in textures)
		{
			texture.Deconstruct(out key, out value);
			string text2 = key;
			if (!(value is JsonObject jsonObject2) || palettes.Contains(text2))
			{
				continue;
			}
			string text3 = jsonObject2["file"]?.GetValue<string>();
			if (text3 != null && (text3.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) || hashSet.Contains(text2)))
			{
				int num = Math.Max(jsonObject2["pw"]?.GetValue<int>() ?? 0, jsonObject2["ph"]?.GetValue<int>() ?? 0);
				if (num > 0)
				{
					int val = (leafKeys.Contains(text2) ? 1024 : 512);
					plan[text2] = (jsonObject2, Math.Min(num, val), num);
				}
			}
		}
		long num2 = TextureVramOf(textures) + reserve;
		(JsonObject, int, int) value3;
		foreach (KeyValuePair<string, (JsonObject, int, int)> item5 in plan)
		{
			item5.Deconstruct(out key, out value3);
			string key3 = key;
			(JsonObject, int, int) tuple = value3;
			num2 -= TextureCost(tuple.Item1) - Cost(key3, tuple.Item2);
		}
		List<string> list = plan.Keys.OrderByDescending((string k) => dist.GetValueOrDefault(k, 0f)).ThenBy((string k) => k, StringComparer.Ordinal).ToList();
		(bool, int)[] array = new (bool, int)[4]
		{
			(false, 256),
			(false, 128),
			(true, 512),
			(true, 256)
		};
		for (int num3 = 0; num3 < array.Length; num3++)
		{
			var (flag, num4) = array[num3];
			foreach (string item6 in list)
			{
				if (num2 <= 209715200)
				{
					break;
				}
				(JsonObject, int, int) tuple3 = plan[item6];
				if (leafKeys.Contains(item6) == flag && tuple3.Item2 > num4)
				{
					int num5 = Math.Max(num4, tuple3.Item2 / 2);
					num2 -= Cost(item6, tuple3.Item2) - Cost(item6, num5);
					plan[item6] = (tuple3.Item1, num5, tuple3.Item3);
				}
			}
		}
		foreach (KeyValuePair<string, (JsonObject, int, int)> item7 in plan)
		{
			item7.Deconstruct(out key, out value3);
			string text4 = key;
			(JsonObject, int, int) tuple4 = value3;
			if (tuple4.Item2 >= tuple4.Item3)
			{
				continue;
			}
			string value4 = tuple4.Item1["file"].GetValue<string>();
			string text5 = Path.Combine(dir, value4.Replace('/', Path.DirectorySeparatorChar));
			try
			{
				using MagickImage magickImage = new MagickImage(text5);
				magickImage.Resize(new MagickGeometry((uint)tuple4.Item2, (uint)tuple4.Item2)
				{
					IgnoreAspectRatio = false
				});
				string text6 = text5 + ".fit.tmp";
				if (value4.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
				{
					magickImage.Quality = 82u;
					magickImage.Settings.SetDefine(MagickFormat.WebP, "alpha-quality", "90");
					magickImage.Write(text6, MagickFormat.WebP);
				}
				else
				{
					magickImage.Write(text6, MagickFormat.Png);
				}
				File.Move(text6, text5, overwrite: true);
				tuple4.Item1["pw"] = (int)magickImage.Width;
				tuple4.Item1["ph"] = (int)magickImage.Height;
			}
			catch (Exception ex)
			{
				log.Add("предел " + text4 + ": " + ex.Message);
			}
		}
		long Cost(string key4, int size)
		{
			(JsonObject T, int Size, int Now) tuple5 = plan[key4];
			JsonObject item = tuple5.T;
			int item2 = tuple5.Now;
			double num6 = (double)size / (double)item2;
			return (long)((double)TextureCost(item) * num6 * num6);
		}
		void Use(string? text7, float val2)
		{
			if (text7 != null)
			{
				dist[text7] = Math.Min(dist.GetValueOrDefault(text7, float.MaxValue), val2);
			}
		}
	}

	private static long TextureCost(JsonObject? t)
	{
		if (t == null)
		{
			return 0L;
		}
		long num = t["pw"]?.GetValue<int>() ?? t["w"]?.GetValue<int>() ?? 0;
		long num2 = t["ph"]?.GetValue<int>() ?? t["h"]?.GetValue<int>() ?? 0;
		return num * num2 * 4 * 4 / 3;
	}

	public static long TextureVramOf(JsonObject textures)
	{
		long num = 0L;
		foreach (var (_, jsonNode2) in textures)
		{
			num += TextureCost(jsonNode2 as JsonObject);
		}
		return num;
	}

	private static bool IsGrassModel(string name, VegetationInventory inventory)
	{
		VegFile vegFile = inventory.Find(name + ".ydr");
		if (vegFile != null)
		{
			if (!vegFile.Has(VegKind.Lawn) && !vegFile.Has(VegKind.Green))
			{
				return vegFile.Has(VegKind.GroundPalette);
			}
			return true;
		}
		return false;
	}

	private static string GtxdMeta(IReadOnlyDictionary<string, string> parents)
	{
		StringBuilder stringBuilder = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<CMapParentTxds>\n <txdRelationships>\n");
		foreach (KeyValuePair<string, string> item in parents.OrderBy((KeyValuePair<string, string> k) => k.Key, StringComparer.Ordinal))
		{
			stringBuilder.Append("  <item><parent>").Append(item.Value).Append("</parent><child>")
				.Append(item.Key)
				.Append("</child></item>\n");
		}
		stringBuilder.Append(" </txdRelationships>\n</CMapParentTxds>\n");
		return stringBuilder.ToString();
	}

	private static string? FileOfWhere(string? where, string arch, IReadOnlyDictionary<string, string> extFile)
	{
		if (string.IsNullOrEmpty(where))
		{
			return null;
		}
		if (where.StartsWith("ytd:", StringComparison.Ordinal))
		{
			string text = where;
			return text.Substring(4, text.Length - 4) + ".ytd";
		}
		if (where.StartsWith("ydr:", StringComparison.Ordinal))
		{
			string text = where;
			return text.Substring(4, text.Length - 4) + ".ydr";
		}
		if (where.StartsWith("yft:", StringComparison.Ordinal))
		{
			string text = where;
			return text.Substring(4, text.Length - 4) + ".yft";
		}
		if (where == "vanilla")
		{
			if (!extFile.TryGetValue(arch, out string value))
			{
				return null;
			}
			return value;
		}
		return null;
	}

	private static List<(string Key, KeyInfo Info)> CollectKeys(JsonObject archetypes, JsonObject textures, IReadOnlyDictionary<string, string> extFile)
	{
		List<(string, KeyInfo)> res = new List<(string, KeyInfo)>();
		HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
		foreach (var (arch, jsonNode2) in archetypes.OrderBy((KeyValuePair<string, JsonNode> kv) => kv.Key, StringComparer.Ordinal))
		{
			foreach (JsonNode item in jsonNode2?["meshes"]?.AsArray() ?? new JsonArray())
			{
				if (item == null)
				{
					continue;
				}
				string sh = item["sh"]?.GetValue<string>() ?? "";
				Add(item["key"]?.GetValue<string>(), sh, layer: false, arch);
				if (!(item["terr"]?["l"] is JsonArray jsonArray))
				{
					continue;
				}
				foreach (JsonNode item2 in jsonArray)
				{
					Add(item2?.GetValue<string>(), sh, layer: true, arch);
				}
			}
		}
		return res;
		void Add(string? key, string shader, bool layer, string text4)
		{
			if (key != null && seen.Add(key) && textures[key] is JsonObject jsonObject)
			{
				string text2 = jsonObject["name"]?.GetValue<string>() ?? key.Split('@')[0];
				string text3 = jsonObject["where"]?.GetValue<string>();
				res.Add((key, new KeyInfo(text2.ToLowerInvariant(), FileOfWhere(text3, text4, extFile), shader, layer, text4, jsonObject["w"]?.GetValue<int>() ?? 0, jsonObject["h"]?.GetValue<int>() ?? 0)));
			}
		}
	}

	private static List<(string Key, KeyInfo Info)> CollectPalettes(JsonObject archetypes, JsonObject textures, IReadOnlyDictionary<string, string> extFile)
	{
		List<(string, KeyInfo)> list = new List<(string, KeyInfo)>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (var (text2, jsonNode2) in archetypes)
		{
			foreach (JsonNode item in jsonNode2?["meshes"]?.AsArray() ?? new JsonArray())
			{
				string text3 = item?["palKey"]?.GetValue<string>();
				if (text3 != null && hashSet.Add(text3) && textures[text3] is JsonObject jsonObject)
				{
					string texName = (jsonObject["name"]?.GetValue<string>() ?? text3.Split('@')[0]).ToLowerInvariant();
					list.Add((text3, new KeyInfo(texName, FileOfWhere(jsonObject["where"]?.GetValue<string>(), text2, extFile), item["sh"]?.GetValue<string>() ?? "", Layer: false, text2, 0, 0)));
				}
			}
		}
		return list;
	}

	private static string? WriteGreen(GreenPack green, int image, int w, int h, string dir, JsonObject textures, string targetName)
	{
		if (image < 0 || image >= green.Count)
		{
			return null;
		}
		GreenImage greenImage = green.Image(image);
		if (w <= 0 || h <= 0)
		{
			w = greenImage.Width;
			h = greenImage.Height;
		}
		while (w > 1024 || h > 1024)
		{
			w = Math.Max(1, w / 2);
			h = Math.Max(1, h / 2);
		}
		string text = $"green{image}@{w}x{h}";
		if (textures.ContainsKey(text))
		{
			return text;
		}
		if (!Enum.TryParse<TexFormat>(greenImage.Format, ignoreCase: true, out var result))
		{
			return null;
		}
		int num = 0;
		for (int num2 = greenImage.Levels - 1; num2 >= 0; num2--)
		{
			if (Math.Max(1, greenImage.Width >> num2) >= w && Math.Max(1, greenImage.Height >> num2) >= h)
			{
				num = num2;
				break;
			}
		}
		int num3 = Math.Max(1, greenImage.Width >> num);
		int num4 = Math.Max(1, greenImage.Height >> num);
		byte[] rgba = TextureCodec.Decode(result, greenImage.Level(num), num3, num4);
		string text2 = "tex/" + text.Replace('@', '_') + ".webp";
		(int W, int H) tuple = VegetationSheets.WriteWebp(rgba, num3, num4, 1024, Path.Combine(dir, text2.Replace('/', Path.DirectorySeparatorChar)), 82, w, h);
		int item = tuple.W;
		int item2 = tuple.H;
		textures[text] = new JsonObject
		{
			["file"] = text2,
			["name"] = targetName,
			["w"] = w,
			["h"] = h,
			["pw"] = item,
			["ph"] = item2,
			["where"] = "green:" + image,
			["fmt"] = greenImage.Format
		};
		return text;
	}

	private static (string Key, VegMaterialJson Material)? WriteLawn(VegLocation loc, VegNursery nursery, string lawnFile, string lawnTex, IReadOnlyDictionary<string, byte[]> plain, string dir, JsonObject archetypes, JsonObject textures, JsonArray entities, MaterialRefs refs)
	{
		if (!plain.TryGetValue(lawnFile, out byte[] value))
		{
			return null;
		}
		ResourceTextures resourceTextures = ResourceTextures.Open(value, lawnFile);
		TexRef texRef = resourceTextures.FindAll(lawnTex).FirstOrDefault((TexRef t) => TextureCodec.CanDecode(t.Format));
		if (texRef == null)
		{
			return null;
		}
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(lawnFile);
		string text = lawnTex.ToLowerInvariant() + "@" + fileNameWithoutExtension;
		(byte[] Rgba, int W, int H) tuple = VegetationSheets.DecodeFor(resourceTextures, texRef, 1024);
		byte[] item = tuple.Rgba;
		int item2 = tuple.W;
		int item3 = tuple.H;
		string text2 = "tex/" + ArenaSceneExporter.SafeName(text) + ".webp";
		(int W, int H) tuple2 = VegetationSheets.WriteWebp(item, item2, item3, 1024, Path.Combine(dir, text2.Replace('/', Path.DirectorySeparatorChar)));
		int item4 = tuple2.W;
		int item5 = tuple2.H;
		textures[text] = new JsonObject
		{
			["file"] = text2,
			["name"] = texRef.Name,
			["w"] = texRef.Width,
			["h"] = texRef.Height,
			["pw"] = item4,
			["ph"] = item5,
			["where"] = "ytd:" + fileNameWithoutExtension,
			["fmt"] = texRef.Format.ToString()
		};
		float size = Math.Max(20f, nursery.Size);
		float half = size / 2f;
		MeshBuilder<VertexPositionNormal, VertexColor1Texture1> meshBuilder = new MeshBuilder<VertexPositionNormal, VertexColor1Texture1>("m0");
		PrimitiveBuilder<MaterialBuilder, VertexPositionNormal, VertexColor1Texture1, VertexEmpty> primitiveBuilder = meshBuilder.UsePrimitive(new MaterialBuilder("m0"));
		for (int num = 0; num < 24; num++)
		{
			for (int num2 = 0; num2 < 24; num2++)
			{
				primitiveBuilder.AddTriangle(V(num, num2), V(num + 1, num2), V(num + 1, num2 + 1));
				primitiveBuilder.AddTriangle(V(num, num2), V(num + 1, num2 + 1), V(num, num2 + 1));
			}
		}
		SceneBuilder sceneBuilder = new SceneBuilder();
		sceneBuilder.AddRigidMesh(meshBuilder, Matrix4x4.Identity);
		sceneBuilder.ToGltf2().SaveGLB(Path.Combine(dir, "geo", "veg_nursery_ground.glb"));
		archetypes["veg_nursery_ground"] = new JsonObject
		{
			["src"] = "veg",
			["meshes"] = new JsonArray(new JsonNode[1]
			{
				new JsonObject
				{
					["sh"] = "default",
					["tex"] = texRef.Name,
					["key"] = text,
					["where"] = "ytd:" + fileNameWithoutExtension,
					["pal"] = null,
					["palKey"] = null,
					["palRow"] = 0,
					["palCols"] = null,
					["va"] = 1,
					["kind"] = "opaque",
					["emis"] = null,
					["verts"] = 625,
					["bucket"] = 0,
					["uv"] = null,
					["terr"] = null
				}
			}),
			["lights"] = 0
		};
		Vector3 centreV = loc.CentreV;
		entities.Add(new JsonObject
		{
			["a"] = "veg_nursery_ground",
			["p"] = new JsonArray(new JsonNode[3]
			{
				centreV.X,
				centreV.Y,
				centreV.Z - 0.02f
			}),
			["q"] = new JsonArray(new JsonNode[4] { 0f, 0f, 0f, 1f }),
			["s"] = new JsonArray(new JsonNode[3] { 1f, 1f, 1f }),
			["room"] = "exterior",
			["mlo"] = "exterior",
			["set"] = null,
			["tint"] = 0
		});
		VegMaterialJson vegMaterialJson = refs.Describe(lawnTex.ToLowerInvariant(), lawnFile, "default", layer: false, "veg_nursery_ground") ?? new VegMaterialJson
		{
			Role = "lawn",
			File = lawnFile
		};
		vegMaterialJson.Role = "lawn";
		vegMaterialJson.District = loc.District;
		vegMaterialJson.Centre = new float[2] { centreV.X, centreV.Y };
		return (text, vegMaterialJson);
		(VertexPositionNormal, VertexColor1Texture1) V(int i, int j)
		{
			float num3 = 0f - half + size * (float)i / 24f;
			float num4 = 0f - half + size * (float)j / 24f;
			return (new VertexPositionNormal(new Vector3(num3, num4, 0f), Vector3.UnitZ), new VertexColor1Texture1(Vector4.One, new Vector2(num3 / 4f, (0f - num4) / 4f)));
		}
	}
}
