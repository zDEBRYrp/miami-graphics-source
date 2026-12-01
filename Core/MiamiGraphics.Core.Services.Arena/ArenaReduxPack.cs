using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Parser;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Arena;

public static class ArenaReduxPack
{
	public sealed class Result
	{
		public string Hash { get; init; } = "";

		public int Files { get; init; }

		public long Bytes { get; init; }

		public int OverlayFiles { get; init; }

		public int ChangedGeo { get; init; }

		public int ChangedTex { get; init; }

		public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
	}

	public static List<string> Check(string scenePath, IReadOnlyCollection<string> overlayNames)
	{
		List<string> list = new List<string>();
		JsonObject jsonObject = JsonNode.Parse(File.ReadAllText(scenePath)).AsObject();
		HashSet<string> hashSet = new HashSet<string>(overlayNames, StringComparer.OrdinalIgnoreCase);
		SortedDictionary<string, SortedSet<string>> sortedDictionary = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.Ordinal);
		SortedSet<string> sortedSet2 = new SortedSet<string>(StringComparer.Ordinal);
		foreach (var (text2, jsonNode2) in jsonObject["archetypes"].AsObject())
		{
			if (jsonNode2 == null || !hashSet.Contains(text2 + ".ydr"))
			{
				continue;
			}
			JsonArray jsonArray = jsonNode2["meshes"].AsArray();
			for (int i = 0; i < jsonArray.Count; i++)
			{
				JsonNode jsonNode3 = jsonArray[i];
				string text3 = ((string?)jsonNode3["sh"]) ?? "";
				if (text3.Length > 0 && text3.All(char.IsDigit))
				{
					sortedSet2.Add($"{text2}#{i} ({text3})");
				}
				string text4 = (string?)jsonNode3["tex"];
				int? num = (int?)jsonNode3["verts"];
				if ((num.HasValue && num.GetValueOrDefault() < 4) || (string?)jsonNode3["kind"] == "proxy")
				{
					continue;
				}
				if (text4 != null && jsonNode3["key"] == null)
				{
					if (!sortedDictionary.TryGetValue(text2, out var value))
					{
						value = (sortedDictionary[text2] = new SortedSet<string>(StringComparer.OrdinalIgnoreCase));
					}
					value.Add(text4);
				}
				if (jsonNode3["uv"] != null && jsonNode3["key"] == null)
				{
					sortedSet.Add($"{text2}#{i}");
				}
			}
		}
		if (sortedDictionary.Count > 0)
		{
			list.Add($"текстуры не найдены у {sortedDictionary.Count} моделей редукса: " + string.Join("; ", from kv in sortedDictionary.Take(8)
				select kv.Key + ": " + string.Join(", ", kv.Value.Take(4))) + ((sortedDictionary.Count > 8) ? "; ..." : ""));
		}
		if (sortedSet.Count > 0)
		{
			list.Add("видео без атласа кадров: " + string.Join(", ", sortedSet.Take(8)));
		}
		if (sortedSet2.Count > 0)
		{
			list.Add("неизвестные шейдеры (прозрачность угадана): " + string.Join(", ", sortedSet2.Take(8)));
		}
		int num2 = jsonObject["missing"]?.AsArray().Select((JsonNode x) => (string?)x).Where((string x) => x?.EndsWith("(нет геометрии)", StringComparison.Ordinal) ?? false)
			.Count() ?? 0;
		if (num2 > 0)
		{
			list.Add($"моделей-заглушек: {num2} (редукс убирает пропы арены - в игре их тоже нет)");
		}
		return list;
	}

	public static Dictionary<string, byte[]> CollectOverlay(IEnumerable<(string name, byte[] bytes)> archives, Func<string, bool>? want = null)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (var archive in archives)
		{
			var (fileName, _) = archive;
			using MemoryStream stream = new MemoryStream(archive.bytes, writable: false);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, fileName, leaveOpen: true);
			Collect(rageArchiveWrapper.Root, dictionary, 0, want);
		}
		return dictionary;
	}

	public static Dictionary<string, byte[]> CollectOverlayFiles(IEnumerable<string> rpfPaths, Func<string, bool>? want = null)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (string rpfPath in rpfPaths)
		{
			using FileStream stream = File.OpenRead(rpfPath);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, Path.GetFileName(rpfPath), leaveOpen: true);
			Collect(rageArchiveWrapper.Root, dictionary, 0, want);
		}
		return dictionary;
	}

	private static void Collect(IArchiveDirectory dir, Dictionary<string, byte[]> into, int depth, Func<string, bool>? want = null)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && archiveFile is IArchiveBinaryFile archiveBinaryFile && depth < 4)
			{
				try
				{
					using Stream stream = archiveBinaryFile.GetStream();
					using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
					Collect(rageArchiveWrapper.Root, into, depth + 1, want);
				}
				catch
				{
				}
			}
			else if (want == null || want(archiveFile.Name))
			{
				try
				{
					into[archiveFile.Name] = PatchCustomizationSupport.GetRealFileBytes(archiveFile);
				}
				catch
				{
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			Collect(directories[i], into, depth, want);
		}
	}

	public static Dictionary<string, byte[]> ArenaOnly(Dictionary<string, byte[]> overlay, ArenaBase plain)
	{
		Dictionary<string, byte[]> keep = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, byte[]> item in overlay)
		{
			if (plain.Has(item.Key) || ReduxShipsArena(item.Key))
			{
				keep[item.Key] = item.Value;
			}
		}
		Dictionary<uint, List<string>> byHash = new Dictionary<uint, List<string>>();
		foreach (string key2 in overlay.Keys)
		{
			uint key = JenkHash.GenHash(Path.GetFileNameWithoutExtension(key2).ToLowerInvariant());
			if (!byHash.TryGetValue(key, out List<string> value))
			{
				value = (byHash[key] = new List<string>());
			}
			value.Add(key2);
		}
		foreach (KeyValuePair<string, byte[]> item2 in keep.Where((KeyValuePair<string, byte[]> k) => k.Key.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase)).ToList())
		{
			try
			{
				YtypFile ytypFile = new YtypFile();
				ytypFile.Load(item2.Value);
				Archetype[] array = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
				foreach (Archetype obj in array)
				{
					CBaseArchetypeDef baseArchetypeDef = obj._BaseArchetypeDef;
					KeepHash(obj.Hash, new string[3] { ".ydr", ".yft", ".ydd" });
					KeepHash(baseArchetypeDef.assetName.Hash, new string[3] { ".ydr", ".yft", ".ydd" });
					KeepHash(baseArchetypeDef.drawableDictionary.Hash, new string[1] { ".ydd" });
					KeepHash(baseArchetypeDef.textureDictionary.Hash, new string[1] { ".ytd" });
					KeepHash(baseArchetypeDef.clipDictionary.Hash, new string[1] { ".ycd" });
				}
			}
			catch
			{
			}
		}
		return keep;
		void KeepHash(uint h, string[] exts)
		{
			if (h == 0 || !byHash.TryGetValue(h, out List<string> value2))
			{
				return;
			}
			foreach (string n in value2)
			{
				if (exts.Any((string e) => n.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
				{
					keep[n] = overlay[n];
				}
			}
		}
	}

	private static bool ReduxShipsArena(string name)
	{
		return ReduxShipsScanner.IsMajesticArenaFile(name);
	}

	public static Result Build(ArenaBase withOverlay, string baseBundleDir, string outDir, ArenaSceneExporter.Options? opt = null)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_arena_redux_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			ArenaSceneExporter.Export(withOverlay, text, opt);
			if (opt == null || opt.ResolveExternal == null)
			{
				MergeVanillaFromBase(Path.Combine(text, "scene.json"), Path.Combine(baseBundleDir, "scene.json"));
			}
			List<string> warnings = Check(Path.Combine(text, "scene.json"), withOverlay.OverlayNames);
			if (Directory.Exists(outDir))
			{
				Directory.Delete(outDir, recursive: true);
			}
			Directory.CreateDirectory(outDir);
			List<string> list = new List<string>();
			int num = 0;
			int num2 = 0;
			long num3 = 0L;
			foreach (string item in Directory.EnumerateFiles(text, "*", SearchOption.AllDirectories))
			{
				string text2 = Path.GetRelativePath(text, item).Replace('\\', '/');
				if (text2.Equals("scene.json", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				string text3 = Path.Combine(baseBundleDir, text2.Replace('/', Path.DirectorySeparatorChar));
				if (!File.Exists(text3) || !SameBytes(item, text3))
				{
					string text4 = Path.Combine(outDir, text2.Replace('/', Path.DirectorySeparatorChar));
					Directory.CreateDirectory(Path.GetDirectoryName(text4));
					File.Copy(item, text4, overwrite: true);
					list.Add(text2);
					num3 += new FileInfo(text4).Length;
					if (text2.StartsWith("geo/", StringComparison.OrdinalIgnoreCase))
					{
						num++;
					}
					else if (text2.StartsWith("tex/", StringComparison.OrdinalIgnoreCase))
					{
						num2++;
					}
				}
			}
			list.Sort(StringComparer.Ordinal);
			File.Copy(Path.Combine(text, "scene.json"), Path.Combine(outDir, "scene.json"), overwrite: true);
			File.WriteAllText(Path.Combine(outDir, "files.json"), JsonSerializer.Serialize(new
			{
				files = list
			}));
			using SHA256 sHA = SHA256.Create();
			foreach (string item2 in new string[1] { "scene.json" }.Concat(list))
			{
				byte[] array = File.ReadAllBytes(Path.Combine(outDir, item2.Replace('/', Path.DirectorySeparatorChar)));
				byte[] bytes = Encoding.UTF8.GetBytes(item2 + "\n");
				sHA.TransformBlock(bytes, 0, bytes.Length, null, 0);
				sHA.TransformBlock(array, 0, array.Length, null, 0);
			}
			sHA.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
			string hash = Convert.ToHexString(sHA.Hash).ToLowerInvariant().Substring(0, 16);
			return new Result
			{
				Hash = hash,
				Files = list.Count,
				Bytes = num3 + new FileInfo(Path.Combine(outDir, "scene.json")).Length,
				OverlayFiles = withOverlay.OverlayNames.Count,
				ChangedGeo = num,
				ChangedTex = num2,
				Warnings = warnings
			};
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

	private static void MergeVanillaFromBase(string scenePath, string baseScenePath)
	{
		if (!File.Exists(baseScenePath))
		{
			return;
		}
		JsonObject jsonObject = JsonNode.Parse(File.ReadAllText(scenePath)).AsObject();
		JsonObject jsonObject2 = JsonNode.Parse(File.ReadAllText(baseScenePath)).AsObject();
		JsonObject jsonObject3 = jsonObject["archetypes"].AsObject();
		JsonObject jsonObject4 = jsonObject["textures"].AsObject();
		JsonArray jsonArray = jsonObject["entities"].AsArray();
		JsonObject jsonObject5 = jsonObject2["archetypes"].AsObject();
		JsonObject jsonObject6 = jsonObject2["textures"].AsObject();
		HashSet<string> hashSet = new HashSet<string>(jsonArray.Select((JsonNode e) => EntKey(e)), StringComparer.OrdinalIgnoreCase);
		foreach (JsonNode item in jsonObject2["entities"].AsArray())
		{
			string text = (string?)item["a"];
			if (text == null || !jsonObject5.TryGetPropertyValue(text, out JsonNode jsonNode) || jsonNode == null)
			{
				continue;
			}
			bool flag = (string?)jsonNode["src"] == "vanilla";
			bool flag2 = (string?)item["mlo"] == "exterior";
			if ((!flag && !flag2) || !hashSet.Add(EntKey(item)))
			{
				continue;
			}
			jsonArray.Add(item.DeepClone());
			if (jsonObject3.ContainsKey(text))
			{
				continue;
			}
			jsonObject3[text] = jsonNode.DeepClone();
			foreach (JsonNode item2 in jsonNode["meshes"].AsArray())
			{
				string[] array = new string[2]
				{
					(string?)item2["key"],
					(string?)item2["palKey"]
				};
				foreach (string text2 in array)
				{
					if (text2 != null && !jsonObject4.ContainsKey(text2) && jsonObject6.TryGetPropertyValue(text2, out JsonNode jsonNode2) && jsonNode2 != null)
					{
						jsonObject4[text2] = jsonNode2.DeepClone();
					}
				}
			}
		}
		File.WriteAllText(scenePath, jsonObject.ToJsonString());
		static string EntKey(JsonNode e)
		{
			return (string?)e["a"] + "|" + e["p"].ToJsonString();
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
