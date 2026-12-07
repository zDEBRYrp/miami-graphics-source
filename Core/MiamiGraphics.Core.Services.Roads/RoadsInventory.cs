using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Roads;

public sealed class RoadsInventory
{
	public const int ClassifierVersion = 3;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true
	};

	public string GameKey { get; set; } = "";

	public RoadBase Base { get; set; }

	public int Version { get; set; } = 3;

	public List<RoadsInventoryDict> Dicts { get; set; } = new List<RoadsInventoryDict>();

	public int Failed { get; set; }

	public Dictionary<string, string> Sigs { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public int SheetCount => Dicts.Sum((RoadsInventoryDict d) => d.Sheets.Count);

	public long Bytes => Dicts.Sum((RoadsInventoryDict d) => d.Bytes);

	public static string CacheDir => AppDataRoot.Dir("roads");

	public int Count(RoadPart part)
	{
		return Dicts.Sum((RoadsInventoryDict d) => Enumerable.Count(d.Sheets, (RoadsInventorySheet s) => s.Part == part));
	}

	private static string CachePath(string gameKey)
	{
		return Path.Combine(CacheDir, $"inventory_{gameKey}_v{3}.json");
	}

	public static RoadsInventory? TryLoadCached(string gtaRoot, RoadBase @base)
	{
		try
		{
			string path = CachePath(RoadsGameIndex.ComputeGameKey(gtaRoot, @base));
			if (!File.Exists(path))
			{
				return null;
			}
			RoadsInventory roadsInventory = JsonSerializer.Deserialize<RoadsInventory>(File.ReadAllText(path), Json);
			return (roadsInventory != null && roadsInventory.Version == 3) ? roadsInventory : null;
		}
		catch
		{
			return null;
		}
	}

	public static RoadsInventory Load(string gtaRoot, RoadBase @base, bool roadPackInstalled, Action<double>? progress = null, CancellationToken ct = default(CancellationToken), Action<string>? log = null)
	{
		RoadsInventory roadsInventory = TryLoadCached(gtaRoot, @base);
		if (roadsInventory != null)
		{
			progress?.Invoke(1.0);
			return roadsInventory;
		}
		RoadsInventory roadsInventory2 = Scan(RoadsGameIndex.Build(gtaRoot, @base, roadPackInstalled, log), @base, progress, ct, log, LoadPrevious(@base));
		try
		{
			Directory.CreateDirectory(CacheDir);
			string text = CachePath(roadsInventory2.GameKey);
			File.WriteAllText(text + ".tmp", JsonSerializer.Serialize(roadsInventory2, Json));
			File.Move(text + ".tmp", text, overwrite: true);
			foreach (FileInfo item in (from f in new DirectoryInfo(CacheDir).EnumerateFiles("inventory_*.json")
				orderby f.LastWriteTimeUtc descending
				select f).Skip(4))
			{
				try
				{
					item.Delete();
				}
				catch
				{
				}
			}
		}
		catch (Exception ex)
		{
			log?.Invoke("кеш списка дорог не записан: " + ex.Message);
		}
		return roadsInventory2;
	}

	private static RoadsInventory? LoadPrevious(RoadBase @base)
	{
		try
		{
			if (!Directory.Exists(CacheDir))
			{
				return null;
			}
			foreach (FileInfo item in from f in new DirectoryInfo(CacheDir).EnumerateFiles($"inventory_*_v{3}.json")
				orderby f.LastWriteTimeUtc descending
				select f)
			{
				RoadsInventory roadsInventory = JsonSerializer.Deserialize<RoadsInventory>(File.ReadAllText(item.FullName), Json);
				if (roadsInventory != null && roadsInventory.Version == 3 && roadsInventory.Base == @base && roadsInventory.Sigs.Count > 0)
				{
					return roadsInventory;
				}
			}
		}
		catch
		{
		}
		return null;
	}

	public static string SigOf(RoadsGameIndex.Hit h)
	{
		if (h.Entry is RpfResourceFileEntry rpfResourceFileEntry)
		{
			return $"{h.Path}|{rpfResourceFileEntry.FileOffset}|{rpfResourceFileEntry.FileSize}|{rpfResourceFileEntry.SystemFlags:x}|{rpfResourceFileEntry.GraphicsFlags:x}";
		}
		return $"{h.Path}|{h.Entry.FileOffset}|{h.Entry.FileSize}";
	}

	public static Action<double>? Monotonic(Action<double>? progress)
	{
		if (progress == null)
		{
			return null;
		}
		object gate = new object();
		double last = double.NegativeInfinity;
		return (double f) =>
		{
			lock (gate)
			{
				if (!(f <= last))
				{
					last = f;
					progress(f);
				}
			}
		};
	}

	public static RoadsInventory Scan(RoadsGameIndex ix, RoadBase @base, Action<double>? progress = null, CancellationToken ct = default(CancellationToken), Action<string>? log = null, RoadsInventory? previous = null)
	{
		progress = Monotonic(progress);
		List<RoadsGameIndex.Hit> hits = ix.Ytd.Values.ToList();
		ConcurrentBag<RoadsInventoryDict> found = new ConcurrentBag<RoadsInventoryDict>();
		ConcurrentDictionary<string, string> sigs = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, RoadsInventoryDict> prevDicts = previous?.Dicts.ToDictionary((RoadsInventoryDict d) => d.Name, StringComparer.OrdinalIgnoreCase);
		int done = 0;
		int failed = 0;
		int reused = 0;
		Parallel.ForEach(hits, new ParallelOptions
		{
			MaxDegreeOfParallelism = Environment.ProcessorCount,
			CancellationToken = ct
		}, (RoadsGameIndex.Hit h) =>
		{
			string text = h.Entry.Name.ToLowerInvariant();
			string text2 = SigOf(h);
			if (previous != null && previous.Sigs.TryGetValue(text, out string value) && value == text2)
			{
				if (prevDicts.TryGetValue(text, out var value2))
				{
					found.Add(value2);
				}
				sigs[text] = text2;
				Interlocked.Increment(ref reused);
				int num = Interlocked.Increment(ref done);
				if (num % 500 == 0)
				{
					progress?.Invoke((double)num / (double)hits.Count);
				}
			}
			else
			{
				try
				{
					YtdFile ytdFile = new YtdFile();
					ytdFile.Load(RoadsGameIndex.Data(h), h.Entry);
					List<RoadsInventorySheet> list = new List<RoadsInventorySheet>();
					Texture[] array = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
					foreach (Texture texture in array)
					{
						RoadSheet roadSheet = RoadSheetClassifier.Classify(texture.Name);
						if ((object)roadSheet != null && RoadsTextureCodec.ToResFormat(texture.Format).HasValue)
						{
							list.Add(new RoadsInventorySheet(texture.Name, roadSheet.Part, roadSheet.Family, roadSheet.Far, texture.Format.ToString(), texture.Width, texture.Height, texture.Levels, roadSheet.Atlas));
						}
					}
					if (list.Count > 0)
					{
						found.Add(new RoadsInventoryDict(text, h.Path, h.Entry.FileSize, list));
					}
					sigs[text] = text2;
				}
				catch (Exception ex) when (!(ex is OperationCanceledException))
				{
					Interlocked.Increment(ref failed);
					log?.Invoke("  " + h.Path + ": " + ex.Message);
				}
				int num2 = Interlocked.Increment(ref done);
				if (num2 % 500 == 0)
				{
					progress?.Invoke((double)num2 / (double)hits.Count);
				}
			}
		});
		progress?.Invoke(1.0);
		if (previous != null)
		{
			log?.Invoke($"список дорог: из прошлого {reused} ytd, прочитано заново {hits.Count - reused}");
		}
		return new RoadsInventory
		{
			GameKey = ix.GameKey,
			Base = @base,
			Failed = failed,
			Dicts = found.OrderBy((RoadsInventoryDict d) => d.Name, StringComparer.OrdinalIgnoreCase).ToList(),
			Sigs = new Dictionary<string, string>(sigs, StringComparer.OrdinalIgnoreCase)
		};
	}
}
