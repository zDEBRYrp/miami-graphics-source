using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Arena;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.Services.Roads;

namespace MiamiGraphics.Core.Services.Climbs;

public static class ClimbPlaces
{
	private sealed class Manifest
	{
		public int V { get; set; }

		public List<ClimbPlace> Places { get; set; } = new List<ClimbPlace>();
	}

	private sealed class LastScene
	{
		public string GameKey { get; set; } = "";

		public string Key { get; set; } = "";

		public string Place { get; set; } = "";
	}

	public const string ManifestFile = "places.v1.json";

	public static readonly PlaceSet Climbs = new PlaceSet("climbs", "climbs", "climbs", 1, 512);

	public static readonly PlaceSet Capt = new PlaceSet("capt", "captzones", "captzones", 1, 512);

	public static readonly PlaceSet Schedule = new PlaceSet("schedule", "schedule", "schedule", 1, 512);

	public const int ExportVersion = 1;

	public const int TextureSize = 512;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true
	};

	private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);

	public static string CacheRoot => Climbs.CacheRoot;

	public static string? LocateManifest(PlaceSet? set = null)
	{
		if ((object)set == null)
		{
			set = Climbs;
		}
		string text = Path.Combine(AppContext.BaseDirectory, "templates", set.Templates, "places.v1.json");
		if (File.Exists(text))
		{
			return text;
		}
		DirectoryInfo directoryInfo = new DirectoryInfo(AppContext.BaseDirectory);
		int num = 0;
		while (num < 8 && directoryInfo != null)
		{
			string text2 = Path.Combine(directoryInfo.FullName, "MiamiGraphics.Core", "templates", set.Templates, "places.v1.json");
			if (File.Exists(text2))
			{
				return text2;
			}
			num++;
			directoryInfo = directoryInfo.Parent;
		}
		return null;
	}

	public static IReadOnlyList<ClimbPlace> Load(string? path = null, PlaceSet? set = null)
	{
		if (path == null)
		{
			path = LocateManifest(set);
		}
		if (path == null)
		{
			return Array.Empty<ClimbPlace>();
		}
		return JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path), Json)?.Places ?? new List<ClimbPlace>();
	}

	public static ClimbPlace? ById(string id, string? path = null, PlaceSet? set = null)
	{
		return Load(path, set).FirstOrDefault((ClimbPlace p) => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
	}

	public static void Save(string path, IEnumerable<ClimbPlace> places)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
		File.WriteAllText(path, JsonSerializer.Serialize(new Manifest
		{
			V = 1,
			Places = places.ToList()
		}, Json));
	}

	private static string PlaceHash(ClimbPlace p)
	{
		return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { p.Id, p.Center, p.Radius, p.Files, p.Entities, p.Gtxd }, Json))).Substring(0, 12).ToLowerInvariant();
	}

	private static string LastPath(PlaceSet set, ClimbPlace place)
	{
		return Path.Combine(set.CacheRoot, place.Id, "last.json");
	}

	private static ClimbPlaceResult? ReadScene(PlaceSet set, ClimbPlace place, string key)
	{
		ClimbPlaceResult climbPlaceResult = ReadSceneMg(set, place, key);
		if (climbPlaceResult == null && SceneShadow.TryRestore(set.CacheDir, place.Id, key, Path.Combine(set.CacheRoot, place.Id, key)))
		{
			climbPlaceResult = ReadSceneMg(set, place, key);
		}
		SceneShadow.Get(set.CacheDir, place.Id, key, climbPlaceResult != null);
		return climbPlaceResult;
	}

	private static ClimbPlaceResult? ReadSceneMg(PlaceSet set, ClimbPlace place, string key)
	{
		string text = Path.Combine(set.CacheRoot, place.Id, key);
		string path = Path.Combine(text, "climbs.json");
		if (!File.Exists(Path.Combine(text, "scene.json")) || !File.Exists(path))
		{
			return null;
		}
		try
		{
			ClimbPlaceResult climbPlaceResult = JsonSerializer.Deserialize<ClimbPlaceResult>(File.ReadAllText(path), Json);
			if (climbPlaceResult == null)
			{
				return null;
			}
			climbPlaceResult.Dir = text;
			climbPlaceResult.Rel = place.Id + "/" + key;
			climbPlaceResult.FromCache = true;
			return climbPlaceResult;
		}
		catch
		{
			return null;
		}
	}

	private static void WriteLast(PlaceSet set, ClimbPlace place, string gameKey, string key)
	{
		try
		{
			File.WriteAllText(LastPath(set, place), JsonSerializer.Serialize(new LastScene
			{
				GameKey = gameKey,
				Key = key,
				Place = PlaceHash(place)
			}, Json));
		}
		catch
		{
		}
	}

	public static ClimbPlaceResult? TryCached(string gtaRoot, ClimbPlace place, PlaceSet? set = null)
	{
		if ((object)set == null)
		{
			set = Climbs;
		}
		try
		{
			LastScene lastScene = JsonSerializer.Deserialize<LastScene>(File.ReadAllText(LastPath(set, place)), Json);
			if (lastScene == null || lastScene.Place != PlaceHash(place) || lastScene.GameKey != RoadsGameIndex.ComputeGameKey(gtaRoot, RoadBase.Game))
			{
				return null;
			}
			return ReadScene(set, place, lastScene.Key);
		}
		catch
		{
			return null;
		}
	}

	public static HashSet<string> Wanted(IEnumerable<ClimbPlace> places)
	{
		return new HashSet<string>(from f in places.SelectMany((ClimbPlace p) => p.Files)
			where !f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)
			select f, StringComparer.OrdinalIgnoreCase);
	}

	public static RoadsGameIndex BuildIndex(string gtaRoot, IEnumerable<ClimbPlace> places, Action<string>? log = null)
	{
		return RoadsGameIndex.Build(gtaRoot, RoadBase.Game, roadPackInstalled: false, log, Wanted(places));
	}

	public static string KeyOf(RoadsGameIndex ix, ClimbPlace place, PlaceSet? set = null)
	{
		if ((object)set == null)
		{
			set = Climbs;
		}
		IncrementalHash sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		try
		{
			Add((set == Climbs) ? $"climbs-place/{1}/t{512}" : $"{set.Tag}-place/{set.ExportVersion}/t{set.TextureSize}");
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

	public static ClimbPlaceResult Export(string gtaRoot, ClimbPlace place, Action<string, double>? progress = null, CancellationToken ct = default(CancellationToken), Action<string>? log = null, RoadsGameIndex? index = null, PlaceSet? set = null)
	{
		if ((object)set == null)
		{
			set = Climbs;
		}
		if (string.IsNullOrEmpty(place.Id) || place.Id.Any((char c) => !char.IsAsciiLetterOrDigit(c) && c != '_' && c != '-'))
		{
			throw new ArgumentException("bad place id");
		}
		ClimbPlaceResult climbPlaceResult = TryCached(gtaRoot, place, set);
		if (climbPlaceResult != null)
		{
			return climbPlaceResult;
		}
		Gate.Wait(ct);
		try
		{
			climbPlaceResult = TryCached(gtaRoot, place, set);
			if (climbPlaceResult != null)
			{
				return climbPlaceResult;
			}
			return ExportLocked(set, gtaRoot, place, progress, ct, log ?? ((Action<string>)((string _) =>
			{
			})), index);
		}
		finally
		{
			Gate.Release();
		}
	}

	private static ClimbPlaceResult ExportLocked(PlaceSet set, string gtaRoot, ClimbPlace place, Action<string, double>? progress, CancellationToken ct, Action<string> log, RoadsGameIndex? index)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		progress?.Invoke("check", 0.0);
		RoadsGameIndex ix = index ?? BuildIndex(gtaRoot, new ClimbPlace[1] { place }, log);
		ct.ThrowIfCancellationRequested();
		string text = KeyOf(ix, place, set);
		string text2 = Path.Combine(set.CacheRoot, place.Id);
		Directory.CreateDirectory(text2);
		ClimbPlaceResult climbPlaceResult = ReadScene(set, place, text);
		if (climbPlaceResult != null)
		{
			WriteLast(set, place, ix.GameKey, text);
			log($"{set.Tag}, место {place.Id}: файлы те же, сцена из кеша (сверка {stopwatch.Elapsed.TotalSeconds:F1} с)");
			return climbPlaceResult;
		}
		ClimbPlaceResult climbPlaceResult2 = new ClimbPlaceResult
		{
			Id = place.Id,
			Rel = place.Id + "/" + text
		};
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		byte[]?[] got = new byte[place.Files.Count][];
		string?[] why = new string[place.Files.Count];
		int step = 0;
		Parallel.For(0, place.Files.Count, new ParallelOptions
		{
			CancellationToken = ct,
			MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1)
		}, (int i) =>
		{
			string text5 = place.Files[i];
			RoadsGameIndex.Hit hit = ix.Find(text5);
			if (hit == null)
			{
				why[i] = text5;
			}
			else
			{
				try
				{
					got[i] = RoadsGameIndex.Raw(hit);
				}
				catch (Exception ex)
				{
					why[i] = text5 + ": " + ex.Message;
				}
			}
			progress?.Invoke("files", (double)Interlocked.Increment(ref step) / (double)Math.Max(1, place.Files.Count));
		});
		for (int num = 0; num < place.Files.Count; num++)
		{
			byte[] array = got[num];
			if (array != null)
			{
				dictionary[place.Files[num].ToLowerInvariant()] = array;
			}
			else
			{
				climbPlaceResult2.Missing.Add(why[num] ?? place.Files[num]);
			}
		}
		dictionary["entities.json"] = JsonSerializer.SerializeToUtf8Bytes(place.Entities);
		dictionary["gtxd.meta"] = Encoding.UTF8.GetBytes(place.Gtxd);
		progress?.Invoke("scene", 0.0);
		string text3 = Path.Combine(Path.GetTempPath(), "mg" + set.Tag, Guid.NewGuid().ToString("N").Substring(0, 8));
		try
		{
			Directory.CreateDirectory(text3);
			ArenaSceneExporter.Export(ArenaBase.OpenFiles(set.Tag + ":" + place.Id, dictionary), text3, new ArenaSceneExporter.Options
			{
				HdTextures = true,
				MaxTextureSize = set.TextureSize,
				Log = (string l) =>
				{
					log(l);
				}
			});
			ct.ThrowIfCancellationRequested();
			climbPlaceResult2.Seconds = stopwatch.Elapsed.TotalSeconds;
			File.WriteAllText(Path.Combine(text3, "climbs.json"), JsonSerializer.Serialize(climbPlaceResult2, Json));
			string text4 = Path.Combine(text2, text);
			if (Directory.Exists(text4))
			{
				Directory.Delete(text4, recursive: true);
			}
			MoveDir(text3, text4);
			climbPlaceResult2.Dir = text4;
			WriteLast(set, place, ix.GameKey, text);
			SceneShadow.Put(set.CacheDir, place.Id, text, text4, stopwatch.ElapsedMilliseconds);
			foreach (string item in Directory.EnumerateDirectories(text2))
			{
				if (!Path.GetFileName(item).Equals(text, StringComparison.OrdinalIgnoreCase))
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
		log($"{set.Tag}, место {place.Id}: файлов {dictionary.Count - 2}, нет {climbPlaceResult2.Missing.Count}, {climbPlaceResult2.Seconds:F0} с");
		return climbPlaceResult2;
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
}
