using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CodeWalker.GameFiles;
using ImageMagick;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Services.Arena;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingReduxPack
{
	public sealed class Result
	{
		public string Hash { get; set; } = "";

		public int Files { get; set; }

		public long Bytes { get; set; }

		public int ChangedGeo { get; set; }

		public int ChangedTex { get; set; }

		public int CustomTex { get; set; }

		public int CustomGeo { get; set; }

		public int NewArchetypes { get; set; }

		public int CoreChanges { get; set; }

		public bool Custom
		{
			get
			{
				if (CoreChanges <= 0)
				{
					return NewArchetypes > 0;
				}
				return true;
			}
		}

		public List<string> ModFiles { get; set; } = new List<string>();

		public int LodTextures { get; set; }

		public List<string> Notes { get; set; } = new List<string>();
	}

	public static Dictionary<string, byte[]> LocationOnly(MappingLocation loc, IReadOnlyDictionary<string, byte[]> overlay, ArenaBase plain, List<string>? notes = null, Func<string, byte[]?>? vanilla = null)
	{
		Dictionary<string, byte[]> keep = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = new HashSet<string>(from y in plain.Outside.Select(plain.EntityYmap)
			where y != null
			select y, StringComparer.OrdinalIgnoreCase);
		bool flag = loc.View == "interior";
		IEnumerable<ArenaEntity> source;
		if (!flag)
		{
			IEnumerable<ArenaEntity> outside = plain.Outside;
			source = outside;
		}
		else
		{
			source = Enumerable.Empty<ArenaEntity>();
		}
		HashSet<uint> hashSet2 = new HashSet<uint>(source.Select((ArenaEntity e) => e.ArchetypeHash).Concat(from e in plain.Mlos.SelectMany((ArenaMlo m) => m.Entities)
			select e.ArchetypeHash));
		foreach (ArenaMlo mlo in plain.Mlos)
		{
			hashSet2.Add(JenkHash.GenHash(mlo.Name.ToLowerInvariant()));
		}
		if (flag)
		{
			hashSet.Clear();
		}
		HashSet<uint> mloFiles = new HashSet<uint>();
		if (flag)
		{
			foreach (ArenaEntity item4 in plain.Mlos.SelectMany((ArenaMlo m) => m.Entities))
			{
				mloFiles.Add(item4.ArchetypeHash);
				if (plain.Archetypes.TryGetValue(item4.ArchetypeHash, out Archetype value))
				{
					mloFiles.Add(value._BaseArchetypeDef.assetName.Hash);
					mloFiles.Add(value._BaseArchetypeDef.textureDictionary.Hash);
				}
			}
		}
		foreach (KeyValuePair<string, byte[]> item5 in overlay)
		{
			string n = item5.Key;
			if (!n.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase) && !n.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase) && (loc.IsSignature(n) || loc.Core.Contains(Path.GetFileNameWithoutExtension(n).Split('+')[0], StringComparer.OrdinalIgnoreCase) || !MappingLocations.Others(loc).Any((MappingLocation l) => l.IsSignature(n))) && ((plain.Has(n) && (!flag || MloFile(n))) || loc.IsSignature(n)))
			{
				keep[n] = item5.Value;
			}
		}
		MappingSharedDefs.Context context = new MappingSharedDefs.Context(loc, plain, overlay, hashSet2)
		{
			Vanilla = vanilla,
			Notes = notes
		};
		if (flag)
		{
			foreach (ArenaMlo mlo2 in plain.Mlos)
			{
				context.PlaceMlos.Add(JenkHash.GenHash(mlo2.Name.ToLowerInvariant()));
			}
		}
		List<(string, byte[], YtypFile)> list = new List<(string, byte[], YtypFile)>();
		foreach (KeyValuePair<string, byte[]> item6 in overlay.Where((KeyValuePair<string, byte[]> k) => k.Key.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase)))
		{
			try
			{
				YtypFile ytypFile = new YtypFile();
				ytypFile.Load(item6.Value);
				list.Add((item6.Key, item6.Value, ytypFile));
			}
			catch
			{
			}
		}
		foreach (var item7 in list)
		{
			foreach (MloArchetype item8 in (item7.Item3.AllArchetypes ?? Array.Empty<Archetype>()).OfType<MloArchetype>())
			{
				if (!context.PlaceMlos.Contains(item8._BaseArchetypeDef.name.Hash) && !context.PlaceMlos.Contains(item8.Hash))
				{
					continue;
				}
				foreach (MCEntityDef item9 in (item8.entities ?? Array.Empty<MCEntityDef>()).Concat((item8.entitySets ?? Array.Empty<MCMloEntitySet>()).SelectMany((MCMloEntitySet s) => s.Entities ?? Array.Empty<MCEntityDef>())))
				{
					hashSet2.Add(item9._Data.archetypeName.Hash);
				}
			}
		}
		HashSet<string> hashSet3 = new HashSet<string>(from y in plain.Outside.Select(plain.EntityYmap)
			where y != null
			select y, StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, byte[]> item10 in overlay.Where((KeyValuePair<string, byte[]> k) => k.Key.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase)))
		{
			if (item10.Key.Contains("_grass_", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			YmapFile ymapFile;
			try
			{
				ymapFile = new YmapFile();
				ymapFile.Load(item10.Value);
			}
			catch
			{
				continue;
			}
			bool flag2 = hashSet.Contains(item10.Key);
			List<YmapEntityDef> list2 = (ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>()).Where((YmapEntityDef e) => Inside(new Vector3(e._CEntityDef.position.X, e._CEntityDef.position.Y, e._CEntityDef.position.Z))).ToList();
			if (!flag2 && list2.Count == 0)
			{
				continue;
			}
			bool gameYmap = hashSet3.Contains(item10.Key) || MappingSharedDefs.IsGameName(item10.Key);
			byte[] array;
			try
			{
				array = MappingSharedDefs.SiteYmap(context, item10.Key, item10.Value, ymapFile, Inside, gameYmap);
			}
			catch (Exception ex)
			{
				array = item10.Value;
				context.Note("ymap как есть (" + item10.Key + "): " + ex.Message);
			}
			if (array == null)
			{
				continue;
			}
			keep[item10.Key] = array;
			foreach (YmapEntityDef item11 in list2)
			{
				hashSet2.Add(item11._CEntityDef.archetypeName.Hash);
			}
		}
		Dictionary<uint, List<string>> byHash = new Dictionary<uint, List<string>>();
		foreach (string key2 in overlay.Keys)
		{
			string text = Path.GetFileNameWithoutExtension(key2).ToLowerInvariant();
			int num = text.IndexOf('+');
			string[] array2 = ((num <= 0) ? new string[1] { text } : new string[2]
			{
				text,
				text.Substring(0, num)
			});
			for (int num2 = 0; num2 < array2.Length; num2++)
			{
				uint key = JenkHash.GenHash(array2[num2]);
				if (!byHash.TryGetValue(key, out List<string> value2))
				{
					value2 = (byHash[key] = new List<string>());
				}
				if (!value2.Contains(key2))
				{
					value2.Add(key2);
				}
			}
		}
		HashSet<uint> hashSet4 = new HashSet<uint>();
		foreach (var item12 in list.OrderBy(((string name, byte[] bytes, YtypFile yt) y) => (plain.Has(y.name) || MappingSharedDefs.IsGameName(y.name)) ? 1 : 0))
		{
			string item = item12.Item1;
			byte[] item2 = item12.Item2;
			YtypFile item3 = item12.Item3;
			bool flag3 = false;
			Archetype[] array3 = item3.AllArchetypes ?? Array.Empty<Archetype>();
			foreach (Archetype archetype in array3)
			{
				CBaseArchetypeDef baseArchetypeDef = archetype._BaseArchetypeDef;
				if (!hashSet2.Contains(archetype.Hash) && !hashSet2.Contains(baseArchetypeDef.name.Hash))
				{
					continue;
				}
				flag3 = true;
				KeepHash(archetype.Hash, new string[4] { ".ydr", ".yft", ".ydd", ".ytd" });
				KeepHash(baseArchetypeDef.name.Hash, new string[4] { ".ydr", ".yft", ".ydd", ".ytd" });
				KeepHash(baseArchetypeDef.assetName.Hash, new string[4] { ".ydr", ".yft", ".ydd", ".ytd" });
				KeepHash(baseArchetypeDef.drawableDictionary.Hash, new string[1] { ".ydd" });
				KeepHash(baseArchetypeDef.textureDictionary.Hash, new string[1] { ".ytd" });
				KeepHash(baseArchetypeDef.clipDictionary.Hash, new string[1] { ".ycd" });
				if (!(archetype is MloArchetype mloArchetype))
				{
					continue;
				}
				foreach (MCEntityDef item13 in (mloArchetype.entities ?? Array.Empty<MCEntityDef>()).Concat((mloArchetype.entitySets ?? Array.Empty<MCMloEntitySet>()).SelectMany((MCMloEntitySet s) => s.Entities ?? Array.Empty<MCEntityDef>())))
				{
					KeepHash(item13._Data.archetypeName.Hash, new string[3] { ".ydr", ".yft", ".ytd" });
				}
			}
			if (!flag3 && !plain.Has(item))
			{
				continue;
			}
			bool flag4 = plain.Has(item) || MappingSharedDefs.IsGameName(item);
			byte[] array5;
			try
			{
				byte[] array4 = plain.Read(item) ?? ((!flag4) ? null : vanilla?.Invoke(item));
				if (array4 != null)
				{
					array5 = MappingSharedDefs.MergeYtyp(context, item, item3, array4, hashSet4);
				}
				else if (flag4)
				{
					array5 = item2;
					context.Note("ytyp игры целиком, нет копии из игры: " + item);
				}
				else
				{
					array5 = MappingSharedDefs.OwnYtyp(context, item, item3, item2);
				}
			}
			catch (Exception ex2)
			{
				array5 = item2;
				context.Note("ytyp как есть (" + item + "): " + ex2.Message);
			}
			if (array5 == null)
			{
				continue;
			}
			keep[item] = array5;
			if (!flag4)
			{
				array3 = item3.AllArchetypes ?? Array.Empty<Archetype>();
				foreach (Archetype archetype2 in array3)
				{
					hashSet4.Add(archetype2._BaseArchetypeDef.name.Hash);
				}
			}
		}
		if (overlay.TryGetValue("gtxd.meta", out byte[] value3))
		{
			keep["gtxd.meta"] = value3;
		}
		return keep;
		bool Inside(Vector3 p)
		{
			return InBounds(plain, p);
		}
		void KeepHash(uint h, string[] exts)
		{
			if (h == 0 || !byHash.TryGetValue(h, out List<string> value4))
			{
				return;
			}
			foreach (string n2 in value4)
			{
				if (exts.Any((string e) => n2.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
				{
					keep[n2] = overlay[n2];
				}
			}
		}
		bool MloFile(string name)
		{
			string text2 = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
			int num3 = text2.IndexOf('+');
			if (!mloFiles.Contains(JenkHash.GenHash(text2)))
			{
				if (num3 > 0)
				{
					return mloFiles.Contains(JenkHash.GenHash(text2.Substring(0, num3)));
				}
				return false;
			}
			return true;
		}
	}

	public static List<string> ForeignStubs(MappingLocation loc, IReadOnlyDictionary<string, byte[]> files)
	{
		return (from n in ModPackSanitizer.StubFiles(files)
			where !loc.IsSignature(n)
			select n).ToList();
	}

	public static HashSet<uint> MissingTextureDicts(MappingLocation loc, IReadOnlyDictionary<string, byte[]> overlay, ArenaBase plain)
	{
		Dictionary<string, byte[]> dictionary = LocationOnly(loc, overlay, plain);
		HashSet<uint> hashSet = new HashSet<uint>();
		HashSet<uint> hashSet2 = new HashSet<uint>();
		foreach (string item in plain.Files.Keys.Concat(overlay.Keys))
		{
			if (item.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
			{
				hashSet.UnionWith(NameHashes(item));
			}
		}
		foreach (string key in dictionary.Keys)
		{
			if (key.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || key.EndsWith(".yft", StringComparison.OrdinalIgnoreCase) || key.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase))
			{
				hashSet2.UnionWith(NameHashes(key));
			}
		}
		HashSet<uint> hashSet3 = new HashSet<uint>();
		foreach (KeyValuePair<string, byte[]> item2 in dictionary.Where((KeyValuePair<string, byte[]> k) => k.Key.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase)))
		{
			YtypFile ytypFile;
			try
			{
				ytypFile = new YtypFile();
				ytypFile.Load(item2.Value);
			}
			catch
			{
				continue;
			}
			Archetype[] array = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
			foreach (Archetype archetype in array)
			{
				CBaseArchetypeDef baseArchetypeDef = archetype._BaseArchetypeDef;
				if (hashSet2.Contains(baseArchetypeDef.assetName.Hash) || hashSet2.Contains(archetype.Hash) || hashSet2.Contains(baseArchetypeDef.drawableDictionary.Hash))
				{
					uint hash = baseArchetypeDef.textureDictionary.Hash;
					if (hash != 0 && !hashSet.Contains(hash) && ((!plain.Archetypes.TryGetValue(baseArchetypeDef.name.Hash, out Archetype value) && !plain.Archetypes.TryGetValue(archetype.Hash, out value)) || value._BaseArchetypeDef.textureDictionary.Hash != hash))
					{
						hashSet3.Add(hash);
					}
				}
			}
		}
		return hashSet3;
	}

	public static bool NameHashIn(string fileName, IReadOnlySet<uint> hashes)
	{
		return NameHashes(fileName).Any(hashes.Contains);
	}

	private static IEnumerable<uint> NameHashes(string fileName)
	{
		string bare = Path.GetFileNameWithoutExtension(fileName).ToLowerInvariant();
		yield return JenkHash.GenHash(bare);
		int num = bare.IndexOf('+');
		if (num > 0)
		{
			yield return JenkHash.GenHash(bare.Substring(0, num));
		}
	}

	private static bool InBounds(ArenaBase b, Vector3 p)
	{
		if (b.Bounds == null)
		{
			return false;
		}
		(Vector3, float)[] bounds = b.Bounds;
		for (int i = 0; i < bounds.Length; i++)
		{
			var (value, num) = bounds[i];
			if (Vector3.DistanceSquared(value, p) <= num * num)
			{
				return true;
			}
		}
		return false;
	}

	public static Result Build(MappingLocation loc, string baseDir, IReadOnlyDictionary<string, byte[]> overlayAll, string outDir, string? modRpfPath, Action<string>? log = null, string? lodCoreDir = null, Func<string, byte[]?>? vanilla = null)
	{
		ArenaBase plain = ArenaBase.OpenFolder(Path.Combine(baseDir, "files"));
		List<string> list = new List<string>();
		Dictionary<string, byte[]> kept = LocationOnly(loc, overlayAll, plain, list, vanilla);
		Result result = BuildKept(loc, baseDir, kept, outDir, modRpfPath, log, lodCoreDir);
		result.Notes.AddRange(list);
		return result;
	}

	public static Result BuildKept(MappingLocation loc, string baseDir, Dictionary<string, byte[]> kept, string outDir, string? modRpfPath, Action<string>? log = null, string? lodCoreDir = null)
	{
		Result result = new Result();
		string text = Path.Combine(baseDir, "files");
		foreach (string item in ForeignStubs(loc, kept))
		{
			kept.Remove(item);
			result.Notes.Add("заглушка снята: " + item);
		}
		result.ModFiles = kept.Keys.Where((string k) => !k.Equals("gtxd.meta", StringComparison.OrdinalIgnoreCase)).OrderBy((string k) => k, StringComparer.OrdinalIgnoreCase).ToList();
		if (kept.Count == 0)
		{
			result.Notes.Add("файлов места у редукса нет");
			return result;
		}
		ArenaBase b = ArenaBase.OpenFolder(text, kept);
		string text2 = Path.Combine(Path.GetTempPath(), "mg_mapping_pack_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text2);
		try
		{
			ArenaSceneExporter.Export(b, text2, MappingBaseBuilder.SceneOptions(loc, log));
			if (Directory.Exists(outDir))
			{
				Directory.Delete(outDir, recursive: true);
			}
			Directory.CreateDirectory(outDir);
			JsonObject baseScene = JsonNode.Parse(File.ReadAllText(Path.Combine(baseDir, "scene.json"))).AsObject();
			JsonObject newScene = JsonNode.Parse(File.ReadAllText(Path.Combine(text2, "scene.json"))).AsObject();
			List<string> list = new List<string>();
			foreach (string item2 in Directory.EnumerateFiles(text2, "*", SearchOption.AllDirectories))
			{
				string text3 = Path.GetRelativePath(text2, item2).Replace('\\', '/');
				if (text3.Equals("scene.json", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				string text4 = Path.Combine(baseDir, text3.Replace('/', Path.DirectorySeparatorChar));
				if (!File.Exists(text4) || !SameBytes(item2, text4))
				{
					string text5 = Path.Combine(outDir, text3.Replace('/', Path.DirectorySeparatorChar));
					Directory.CreateDirectory(Path.GetDirectoryName(text5));
					File.Copy(item2, text5, overwrite: true);
					list.Add(text3);
					result.Bytes += new FileInfo(text5).Length;
					if (text3.StartsWith("geo/", StringComparison.OrdinalIgnoreCase))
					{
						result.ChangedGeo++;
					}
					else if (text3.StartsWith("tex/", StringComparison.OrdinalIgnoreCase))
					{
						result.ChangedTex++;
					}
				}
			}
			Verify(loc, baseScene, newScene, baseDir, text2, result);
			list.Sort(StringComparer.Ordinal);
			File.Copy(Path.Combine(text2, "scene.json"), Path.Combine(outDir, "scene.json"), overwrite: true);
			File.WriteAllText(Path.Combine(outDir, "files.json"), JsonSerializer.Serialize(new
			{
				files = list,
				location = loc.Id
			}));
			result.Files = list.Count;
			result.Bytes += new FileInfo(Path.Combine(outDir, "scene.json")).Length;
			using SHA256 sHA = SHA256.Create();
			foreach (string item3 in new string[1] { "scene.json" }.Concat(list))
			{
				byte[] array = File.ReadAllBytes(Path.Combine(outDir, item3.Replace('/', Path.DirectorySeparatorChar)));
				byte[] bytes = Encoding.UTF8.GetBytes(item3 + "\n");
				sHA.TransformBlock(bytes, 0, bytes.Length, null, 0);
				sHA.TransformBlock(array, 0, array.Length, null, 0);
			}
			sHA.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
			result.Hash = Convert.ToHexString(sHA.Hash).ToLowerInvariant().Substring(0, 16);
			if (modRpfPath != null && result.ModFiles.Count > 0)
			{
				string text6 = Path.Combine(text2, "_mod");
				Directory.CreateDirectory(text6);
				Dictionary<string, byte[]> dictionary = result.ModFiles.ToDictionary((string n) => n, (string n) => kept[n], StringComparer.OrdinalIgnoreCase);
				if (loc.Id == "megamall")
				{
					dictionary = MappingMall.ForMajestic(text, kept, dictionary, log);
				}
				foreach (var (path, bytes2) in dictionary)
				{
					File.WriteAllBytes(Path.Combine(text6, path), bytes2);
				}
				byte[] array3 = BigMapAnalyzer.RepackFolderToOpenRpf(text6);
				if (lodCoreDir != null && loc.Lods)
				{
					ArenaBuilder.Report report = new ArenaBuilder.Report();
					array3 = MappingLodBaker.BakeArchive(array3, lodCoreDir, report, log);
					result.LodTextures = report.LodTextures;
					if (loc.Id == "megamall")
					{
						array3 = MappingMall.AddFarCopies(array3, lodCoreDir, report, log);
					}
					foreach (string warning in report.Warnings)
					{
						log?.Invoke(warning);
					}
				}
				File.WriteAllBytes(modRpfPath, array3);
			}
			return result;
		}
		finally
		{
			try
			{
				Directory.Delete(text2, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static void Verify(MappingLocation loc, JsonObject baseScene, JsonObject newScene, string baseDir, string newDir, Result res)
	{
		HashSet<string> mloArchs = ((loc.View == "interior" || loc.Mlo != null) ? new HashSet<string>(from e in baseScene["entities"].AsArray().Where((JsonNode e) =>
			{
				string text5 = (string?)e?["mlo"];
				return text5 != null && text5.Length > 0 && text5 != "exterior";
			})
			select ((string?)e["a"]) ?? "", StringComparer.OrdinalIgnoreCase) : null);
		JsonObject jsonObject = baseScene["archetypes"].AsObject();
		JsonObject nA = newScene["archetypes"].AsObject();
		JsonObject bT = baseScene["textures"].AsObject();
		JsonObject nT = newScene["textures"].AsObject();
		Dictionary<string, bool> texChecked = new Dictionary<string, bool>(StringComparer.Ordinal);
		bool flag = (((int?)baseScene["ex"]) ?? 1) == (((int?)newScene["ex"]) ?? 1);
		foreach (var (text2, jsonNode2) in nA)
		{
			if (jsonNode2 == null)
			{
				continue;
			}
			if (!jsonObject.TryGetPropertyValue(text2, out JsonNode jsonNode3) || jsonNode3 == null)
			{
				res.NewArchetypes++;
				res.Notes.Add("новый предмет: " + text2);
				continue;
			}
			if (Geo(jsonNode2) != Geo(jsonNode3))
			{
				long num = Verts(jsonNode3);
				long num2 = Verts(jsonNode2);
				if (num > 0 && (double)num2 < (double)num * 0.7)
				{
					res.Notes.Add($"упрощена: {text2} ({num} -> {num2} вершин)");
					continue;
				}
				res.CustomGeo++;
				res.Notes.Add($"модель: {text2} ({num} -> {num2} вершин)");
				if (!loc.TexturesOnly || (double)num2 > (double)num * 1.2)
				{
					if (IsCore(text2))
					{
						res.CoreChanges++;
					}
					continue;
				}
				Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				foreach (JsonNode item in jsonNode3["meshes"].AsArray())
				{
					string text3 = (string?)item["tex"];
					if (text3 != null)
					{
						dictionary.TryAdd(text3, (string?)item["key"]);
					}
				}
				foreach (JsonNode item2 in jsonNode2["meshes"].AsArray())
				{
					string text4 = (string?)item2["tex"];
					if (text4 != null)
					{
						CheckTex(text2, item2, dictionary.TryGetValue(text4, out var value) ? value : null);
					}
				}
				continue;
			}
			if (flag && (jsonNode2["ls"]?.ToJsonString() ?? "") != (jsonNode3["ls"]?.ToJsonString() ?? ""))
			{
				if (loc.Id == "lamps" && IsCore(text2))
				{
					res.CoreChanges++;
				}
				res.Notes.Add("свет: " + text2);
			}
			if (flag && (jsonNode2["anim"]?.ToJsonString() ?? "") != (jsonNode3["anim"]?.ToJsonString() ?? ""))
			{
				if (IsCore(text2))
				{
					res.CoreChanges++;
				}
				res.Notes.Add((jsonNode2["anim"] != null) ? ("анимация: " + text2) : ("без анимации: " + text2));
			}
			JsonArray jsonArray = jsonNode2["meshes"].AsArray();
			JsonArray jsonArray2 = jsonNode3["meshes"].AsArray();
			for (int num3 = 0; num3 < jsonArray.Count && num3 < jsonArray2.Count; num3++)
			{
				CheckTex(text2, jsonArray[num3], (string?)jsonArray2[num3]["key"]);
			}
		}
		int num4 = Enumerable.Count(jsonObject, (KeyValuePair<string, JsonNode> kv) => !nA.ContainsKey(kv.Key));
		if (num4 > 0)
		{
			res.Notes.Add($"убрано предметов основы: {num4}");
		}
		void CheckTex(string name, JsonNode mesh, string? bk)
		{
			string text5 = (string?)mesh["key"];
			if (text5 != null && nT.TryGetPropertyValue(text5, out JsonNode jsonNode4) && jsonNode4 != null)
			{
				string text6 = Path.Combine(newDir, ((string?)jsonNode4["file"]).Replace('/', Path.DirectorySeparatorChar));
				string text7 = ((bk != null && bT.TryGetPropertyValue(bk, out JsonNode jsonNode5) && jsonNode5 != null) ? Path.Combine(baseDir, ((string?)jsonNode5["file"]).Replace('/', Path.DirectorySeparatorChar)) : null);
				string key = text5 + "|" + bk;
				if (texChecked.TryGetValue(key, out var value2))
				{
					if (!value2 && IsCore(name))
					{
						res.CoreChanges++;
					}
				}
				else
				{
					bool flag2 = text7 != null && File.Exists(text7) && File.Exists(text6) && (SameBytes(text6, text7) || SamePicture(text6, text7));
					if (!flag2 && bk != null)
					{
						JsonNode jsonNode6 = bT[bk];
						if (jsonNode6 != null)
						{
							int valueOrDefault = ((int?)jsonNode4["w"]).GetValueOrDefault();
							int valueOrDefault2 = ((int?)jsonNode4["h"]).GetValueOrDefault();
							int valueOrDefault3 = ((int?)jsonNode6["w"]).GetValueOrDefault();
							int valueOrDefault4 = ((int?)jsonNode6["h"]).GetValueOrDefault();
							if (valueOrDefault > 0 && valueOrDefault <= 128 && valueOrDefault2 <= 128 && valueOrDefault * 4 <= valueOrDefault3 && valueOrDefault2 * 4 <= valueOrDefault4)
							{
								flag2 = true;
							}
						}
					}
					texChecked[key] = flag2;
					if (!flag2)
					{
						res.CustomTex++;
						if (IsCore(name))
						{
							res.CoreChanges++;
						}
						if (res.CustomTex <= 12)
						{
							res.Notes.Add("текстура: " + name + " " + (string?)mesh["tex"]);
						}
					}
				}
			}
		}
		static string Geo(JsonNode a)
		{
			return string.Join(";", from m in a["meshes"].AsArray()
				select $"{(string?)m["sh"]}:{(long?)m["verts"]}");
		}
		bool IsCore(string arch)
		{
			string view = loc.View;
			if (view == "studio")
			{
				return true;
			}
			if (view == "interior")
			{
				return mloArchs.Contains(arch);
			}
			return loc.Core.Contains(arch, StringComparer.OrdinalIgnoreCase) || (mloArchs?.Contains(arch) ?? false);
		}
		static long Verts(JsonNode a)
		{
			return a["meshes"].AsArray().Sum((JsonNode m) => ((long?)m["verts"]).GetValueOrDefault());
		}
	}

	public static bool SamePicture(string a, string b)
	{
		try
		{
			using MagickImage magickImage = new MagickImage(a);
			using MagickImage magickImage2 = new MagickImage(b);
			uint val = Math.Min(magickImage.Width, magickImage2.Width);
			uint val2 = Math.Min(magickImage.Height, magickImage2.Height);
			val = Math.Min(val, 256u);
			val2 = Math.Min(val2, 256u);
			MagickImage[] array = new MagickImage[2] { magickImage, magickImage2 };
			foreach (MagickImage obj in array)
			{
				obj.Alpha(AlphaOption.Remove);
				obj.Resize(new MagickGeometry(val, val2)
				{
					IgnoreAspectRatio = true
				});
			}
			byte[] array2 = magickImage.GetPixels().ToByteArray(PixelMapping.RGB);
			byte[] array3 = magickImage2.GetPixels().ToByteArray(PixelMapping.RGB);
			if (array2.Length != array3.Length)
			{
				return false;
			}
			long num = 0L;
			for (int j = 0; j < array2.Length; j++)
			{
				num += Math.Abs(array2[j] - array3[j]);
			}
			return (double)num / (255.0 * (double)array2.Length) < 0.04;
		}
		catch
		{
			return false;
		}
	}

	private static bool SameBytes(string a, string b)
	{
		FileInfo fileInfo = new FileInfo(a);
		FileInfo fileInfo2 = new FileInfo(b);
		if (fileInfo.Length != fileInfo2.Length)
		{
			return false;
		}
		return File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
	}
}
