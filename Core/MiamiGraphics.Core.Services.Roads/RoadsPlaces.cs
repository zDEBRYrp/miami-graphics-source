using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.Services.Arena;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Roads;

public static class RoadsPlaces
{
	private sealed class Manifest
	{
		public int V { get; set; }

		public List<RoadsPlace> Places { get; set; } = new List<RoadsPlace>();
	}

	private sealed class LastScene
	{
		public string GameKey { get; set; } = "";

		public string Key { get; set; } = "";
	}

	public const string ManifestFile = "places.v1.json";

	public const int ExportVersion = 2;

	public const int TextureSize = 512;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true
	};

	public static string CacheRoot => AppDataRoot.Dir("roads", "places");

	public static string? LocateManifest()
	{
		string text = Path.Combine(AppContext.BaseDirectory, "templates", "roads", "places.v1.json");
		if (File.Exists(text))
		{
			return text;
		}
		DirectoryInfo directoryInfo = new DirectoryInfo(AppContext.BaseDirectory);
		int num = 0;
		while (num < 8 && directoryInfo != null)
		{
			string text2 = Path.Combine(directoryInfo.FullName, "MiamiGraphics.Core", "templates", "roads", "places.v1.json");
			if (File.Exists(text2))
			{
				return text2;
			}
			num++;
			directoryInfo = directoryInfo.Parent;
		}
		return null;
	}

	public static IReadOnlyList<RoadsPlace> Load(string? path = null)
	{
		if (path == null)
		{
			path = LocateManifest();
		}
		if (path == null)
		{
			return Array.Empty<RoadsPlace>();
		}
		return JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path), Json)?.Places ?? new List<RoadsPlace>();
	}

	public static void Save(string path, IEnumerable<RoadsPlace> places)
	{
		File.WriteAllText(path, JsonSerializer.Serialize(new Manifest
		{
			V = 1,
			Places = places.ToList()
		}, Json));
	}

	private static string PlaceHash(RoadsPlace p)
	{
		return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { p.Id, p.Center, p.Radius, p.Files, p.Entities, p.Gtxd }, Json))).Substring(0, 12).ToLowerInvariant();
	}

	private static string LastPath(RoadsPlace place, RoadBase @base)
	{
		return Path.Combine(CacheRoot, place.Id, "last_" + @base.ToString().ToLowerInvariant() + ".json");
	}

	private static RoadsPlaceResult? ReadScene(RoadsPlace place, string key)
	{
		string text = Path.Combine(CacheRoot, place.Id, key);
		string path = Path.Combine(text, "roads.json");
		if (!File.Exists(Path.Combine(text, "scene.json")) || !File.Exists(path))
		{
			return null;
		}
		try
		{
			RoadsPlaceResult roadsPlaceResult = JsonSerializer.Deserialize<RoadsPlaceResult>(File.ReadAllText(path), Json);
			if (roadsPlaceResult == null)
			{
				return null;
			}
			roadsPlaceResult.Dir = text;
			roadsPlaceResult.Rel = place.Id + "/" + key;
			roadsPlaceResult.FromCache = true;
			return roadsPlaceResult;
		}
		catch
		{
			return null;
		}
	}

	private static void WriteLast(RoadsPlace place, RoadBase @base, string gameKey, string key)
	{
		try
		{
			File.WriteAllText(LastPath(place, @base), JsonSerializer.Serialize(new LastScene
			{
				GameKey = gameKey,
				Key = key
			}, Json));
		}
		catch
		{
		}
	}

	public static RoadsPlaceResult? TryCached(string gtaRoot, RoadBase @base, RoadsPlace place)
	{
		try
		{
			LastScene lastScene = JsonSerializer.Deserialize<LastScene>(File.ReadAllText(LastPath(place, @base)), Json);
			if (lastScene == null || lastScene.GameKey != RoadsGameIndex.ComputeGameKey(gtaRoot, @base))
			{
				return null;
			}
			return ReadScene(place, lastScene.Key);
		}
		catch
		{
			return null;
		}
	}

	public static HashSet<string> Wanted(IEnumerable<RoadsPlace> places)
	{
		return new HashSet<string>(from f in places.SelectMany((RoadsPlace p) => p.Files)
			where !f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)
			select f, StringComparer.OrdinalIgnoreCase);
	}

	public static string KeyOf(RoadsGameIndex ix, RoadsPlace place)
	{
		IncrementalHash sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		try
		{
			Add($"roads-place/{2}/c{3}");
			Add(PlaceHash(place));
			byte[] array = new byte[1048576];
			Dictionary<string, FileStream> dictionary = new Dictionary<string, FileStream>(StringComparer.OrdinalIgnoreCase);
			try
			{
				foreach (string item in place.Files.OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase))
				{
					RoadsGameIndex.Hit hit = ix.Find(item);
					if (hit == null)
					{
						Add(item + "|-");
						continue;
					}
					RpfFileEntry entry = hit.Entry;
					Add($"{item}|{hit.Path}|{entry.FileOffset}|{entry.FileSize}");
					long num = ((entry.FileSize != 0) ? entry.FileSize : ((entry is RpfBinaryFileEntry rpfBinaryFileEntry) ? rpfBinaryFileEntry.FileUncompressedSize : 0));
					string physicalFilePath = entry.File.GetPhysicalFilePath();
					if (num <= 0 || string.IsNullOrEmpty(physicalFilePath))
					{
						continue;
					}
					if (!dictionary.TryGetValue(physicalFilePath, out var value))
					{
						value = (dictionary[physicalFilePath] = new FileStream(physicalFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536));
					}
					value.Position = entry.File.StartPos + (long)entry.FileOffset * 512L;
					while (num > 0)
					{
						int num2 = value.Read(array, 0, (int)Math.Min(array.Length, num));
						if (num2 <= 0)
						{
							break;
						}
						sha.AppendData(array, 0, num2);
						num -= num2;
					}
				}
			}
			finally
			{
				foreach (FileStream value2 in dictionary.Values)
				{
					value2.Dispose();
				}
			}
			return Convert.ToHexString(sha.GetHashAndReset()).Substring(0, 20).ToLowerInvariant();
		}
		finally
		{
			if (sha != null)
			{
				((IDisposable)sha).Dispose();
			}
		}
		void Add(string s)
		{
			sha.AppendData(Encoding.UTF8.GetBytes(s + "\n"));
		}
	}

	public static RoadsPlaceResult Export(string gtaRoot, RoadBase @base, bool roadPackInstalled, RoadsPlace place, RoadsInventory inventory, Action<string, double>? progress = null, CancellationToken ct = default(CancellationToken), Action<string>? log = null, RoadsGameIndex? index = null)
	{
		if (string.IsNullOrEmpty(place.Id) || place.Id.Any((char c) => !char.IsAsciiLetterOrDigit(c) && c != '_' && c != '-'))
		{
			throw new ArgumentException("bad place id");
		}
		RoadsPlaceResult roadsPlaceResult = TryCached(gtaRoot, @base, place);
		if (roadsPlaceResult != null)
		{
			return roadsPlaceResult;
		}
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		progress?.Invoke("check", 0.0);
		RoadsGameIndex roadsGameIndex = index ?? RoadsGameIndex.Build(gtaRoot, @base, roadPackInstalled, log, Wanted(new RoadsPlace[1] { place }));
		ct.ThrowIfCancellationRequested();
		string text = KeyOf(roadsGameIndex, place);
		string text2 = Path.Combine(CacheRoot, place.Id);
		Directory.CreateDirectory(text2);
		RoadsPlaceResult roadsPlaceResult2 = ReadScene(place, text);
		if (roadsPlaceResult2 != null)
		{
			WriteLast(place, @base, roadsGameIndex.GameKey, text);
			log($"место {place.Id}: файлы те же, сцена из кеша (сверка {stopwatch.Elapsed.TotalSeconds:F1} с)");
			return roadsPlaceResult2;
		}
		RoadsPlaceResult roadsPlaceResult3 = new RoadsPlaceResult
		{
			Id = place.Id,
			Rel = place.Id + "/" + text
		};
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		int num = 0;
		foreach (string file in place.Files)
		{
			ct.ThrowIfCancellationRequested();
			progress?.Invoke("files", (double)num++ / (double)Math.Max(1, place.Files.Count));
			RoadsGameIndex.Hit hit = roadsGameIndex.Find(file);
			if (hit == null)
			{
				roadsPlaceResult3.Missing.Add(file);
				continue;
			}
			try
			{
				dictionary[file.ToLowerInvariant()] = RoadsGameIndex.Raw(hit);
			}
			catch (Exception ex)
			{
				roadsPlaceResult3.Missing.Add(file + ": " + ex.Message);
			}
		}
		dictionary["entities.json"] = JsonSerializer.SerializeToUtf8Bytes(place.Entities);
		dictionary["gtxd.meta"] = Encoding.UTF8.GetBytes(place.Gtxd);
		progress?.Invoke("scene", 0.0);
		string text3 = Path.Combine(Path.GetTempPath(), "mgroads", Guid.NewGuid().ToString("N").Substring(0, 8));
		try
		{
			Directory.CreateDirectory(text3);
			ArenaSceneExporter.Export(ArenaBase.OpenFiles("roads:" + place.Id, dictionary), text3, new ArenaSceneExporter.Options
			{
				HdTextures = true,
				MaxTextureSize = 512,
				Log = (string l) =>
				{
					log(l);
				}
			});
			ct.ThrowIfCancellationRequested();
			roadsPlaceResult3.Sheets = SheetsOf(Path.Combine(text3, "scene.json"), inventory);
			progress?.Invoke("sheets", 0.0);
			WriteSheets(roadsGameIndex, roadsPlaceResult3.Sheets, Path.Combine(text3, "sheets"), roadsPlaceResult3.Missing, ct);
			roadsPlaceResult3.Seconds = stopwatch.Elapsed.TotalSeconds;
			File.WriteAllText(Path.Combine(text3, "roads.json"), JsonSerializer.Serialize(roadsPlaceResult3, Json));
			string text4 = Path.Combine(text2, text);
			if (Directory.Exists(text4))
			{
				Directory.Delete(text4, recursive: true);
			}
			MoveDir(text3, text4);
			roadsPlaceResult3.Dir = text4;
			WriteLast(place, @base, roadsGameIndex.GameKey, text);
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { text };
			RoadBase[] values = Enum.GetValues<RoadBase>();
			foreach (RoadBase roadBase in values)
			{
				try
				{
					hashSet.Add(JsonSerializer.Deserialize<LastScene>(File.ReadAllText(LastPath(place, roadBase)), Json)?.Key ?? "");
				}
				catch
				{
				}
			}
			foreach (string item in Directory.EnumerateDirectories(text2))
			{
				if (!hashSet.Contains(Path.GetFileName(item)))
				{
					try
					{
						Directory.Delete(item, recursive: true);
					}
					catch
					{
					}
				}
			}
		}
		finally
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
		}
		progress?.Invoke("scene", 1.0);
		log($"место {place.Id}: листов дорог {roadsPlaceResult3.Sheets.Count}, нет {roadsPlaceResult3.Missing.Count}, {roadsPlaceResult3.Seconds:F0} с");
		return roadsPlaceResult3;
	}

	private static void MoveDir(string from, string to)
	{
		try
		{
			Directory.Move(from, to);
			return;
		}
		catch (IOException)
		{
		}
		foreach (string item in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
		{
			string text = Path.Combine(to, Path.GetRelativePath(from, item));
			Directory.CreateDirectory(Path.GetDirectoryName(text));
			File.Copy(item, text, overwrite: true);
		}
	}

	public static List<RoadsPlaceSheet> SheetsOf(string sceneJson, RoadsInventory inventory)
	{
		Dictionary<string, RoadsInventoryDict> dictionary = inventory.Dicts.ToDictionary((RoadsInventoryDict d) => Path.GetFileNameWithoutExtension(d.Name), StringComparer.OrdinalIgnoreCase);
		JsonObject jsonObject = JsonNode.Parse(File.ReadAllBytes(sceneJson)).AsObject();
		Dictionary<string, RoadsPlaceSheet> dictionary2 = new Dictionary<string, RoadsPlaceSheet>(StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, JsonNode> item in jsonObject["archetypes"].AsObject())
		{
			item.Deconstruct(out var key, out var value);
			foreach (JsonNode item2 in value?["meshes"]?.AsArray() ?? new JsonArray())
			{
				string tex = item2?["tex"]?.GetValue<string>();
				string text = item2?["where"]?.GetValue<string>();
				if (tex == null || text == null || !text.StartsWith("ytd:", StringComparison.Ordinal))
				{
					continue;
				}
				key = text;
				string text2 = key.Substring(4, key.Length - 4);
				string key2 = SheetKey(tex, text2);
				if (!dictionary2.ContainsKey(key2) && dictionary.TryGetValue(text2, out var value2))
				{
					RoadsInventorySheet roadsInventorySheet = value2.Sheets.FirstOrDefault((RoadsInventorySheet x) => x.Name.Equals(tex, StringComparison.OrdinalIgnoreCase));
					if ((object)roadsInventorySheet != null)
					{
						dictionary2[key2] = new RoadsPlaceSheet(key2, roadsInventorySheet.Name, text2, roadsInventorySheet.Part, roadsInventorySheet.Far);
					}
				}
			}
		}
		return dictionary2.Values.OrderBy((RoadsPlaceSheet s) => s.Key, StringComparer.Ordinal).ToList();
	}

	private static void WriteSheets(RoadsGameIndex ix, List<RoadsPlaceSheet> sheets, string dir, List<string> missing, CancellationToken ct)
	{
		Directory.CreateDirectory(dir);
		int num = 0;
		foreach (IGrouping<string, RoadsPlaceSheet> item in sheets.GroupBy((RoadsPlaceSheet roadsPlaceSheet) => roadsPlaceSheet.Dict, StringComparer.OrdinalIgnoreCase))
		{
			ct.ThrowIfCancellationRequested();
			Texture[] array = null;
			try
			{
				if (ix.Ytd.TryGetValue(item.Key + ".ytd", out RoadsGameIndex.Hit value))
				{
					YtdFile ytdFile = new YtdFile();
					ytdFile.Load(RoadsGameIndex.Data(value), value.Entry);
					array = ytdFile.TextureDict?.Textures?.data_items;
				}
			}
			catch (Exception ex)
			{
				missing.Add(item.Key + ".ytd: " + ex.Message);
			}
			foreach (RoadsPlaceSheet s in item)
			{
				Texture texture = array?.FirstOrDefault((Texture x) => x.Name.Equals(s.Name, StringComparison.OrdinalIgnoreCase));
				if (texture == null || RoadsTextureCodec.LevelLengths(texture) == null)
				{
					missing.Add("лист " + s.Key);
					continue;
				}
				List<RoadsTextureCodec.Level> list = RoadsTextureCodec.Decode(texture);
				RoadsTextureCodec.Level level = list.FirstOrDefault((RoadsTextureCodec.Level l) => Math.Max(l.Width, l.Height) <= 512);
				if ((object)level == null)
				{
					level = list[list.Count - 1];
				}
				RoadsTextureCodec.Level level2 = level;
				byte[] array2 = (byte[])level2.Rgba.Clone();
				for (int num2 = 0; num2 < array2.Length; num2 += 4)
				{
					ref byte reference = ref array2[num2];
					ref byte reference2 = ref array2[num2 + 2];
					byte b = array2[num2 + 2];
					byte b2 = array2[num2];
					reference = b;
					reference2 = b2;
				}
				s.File = $"sheets/{num++}.png";
				s.Width = level2.Width;
				s.Height = level2.Height;
				File.WriteAllBytes(Path.Combine(dir, Path.GetFileName(s.File)), TextureCodec.BgraToPng(array2, level2.Width, level2.Height));
			}
		}
		sheets.RemoveAll((RoadsPlaceSheet roadsPlaceSheet) => roadsPlaceSheet.File == null);
	}

	public static string SheetKey(string name, string dict)
	{
		return (name + "@" + dict).ToLowerInvariant();
	}
}
