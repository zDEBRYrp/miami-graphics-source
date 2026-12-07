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

public static class RoadsPackBuilder
{
	public delegate void Progress(string stage, double fraction, string? detail);

	private sealed class Manifest
	{
		public List<string> Packs { get; set; } = new List<string>();

		public int Dicts { get; set; }

		public int Sheets { get; set; }

		public long Bytes { get; set; }

		public string Look { get; set; } = "";

		public DateTime BuiltAt { get; set; }
	}

	public const int EngineVersion = 3;

	public static string BuildRoot => AppDataRoot.Dir("roads", "build");

	public static string Key(string gameKey, RoadsLook look)
	{
		return $"{gameKey}_{look.Base.ToString().ToLowerInvariant()}_{look.Hash()}_c{3}_e{3}";
	}

	public static RoadsBuildResult? TryCached(string key)
	{
		string dir = Path.Combine(BuildRoot, key);
		string path = Path.Combine(dir, "build.json");
		if (!File.Exists(path))
		{
			return null;
		}
		try
		{
			Manifest manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path));
			if (manifest == null || manifest.Packs.Count == 0)
			{
				return null;
			}
			List<string> list = manifest.Packs.Select((string p) => Path.Combine(dir, p, "dlc.rpf")).ToList();
			if (list.Any((string p) => !File.Exists(p)))
			{
				return null;
			}
			return new RoadsBuildResult(list, key, manifest.Dicts, manifest.Sheets, manifest.Bytes, FromCache: true);
		}
		catch
		{
			return null;
		}
	}

	public static long NeedBytes(long dictBytes)
	{
		return dictBytes * 3 + 536870912;
	}

	public static RoadsBuildResult Build(string gtaRoot, RoadsLook look, bool roadPackInstalled, Func<string, RoadsImage?>? images, Progress? progress = null, CancellationToken ct = default(CancellationToken), Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		if (progress == null)
		{
			progress = (string _, double _, string? _) =>
			{
			};
		}
		Progress outer = progress;
		object stageGate = new object();
		string curStage = null;
		double curF = double.NegativeInfinity;
		progress = (string stage, double f, string? detail) =>
		{
			lock (stageGate)
			{
				if (!(stage == curStage) || !(f <= curF))
				{
					curStage = stage;
					curF = f;
					outer(stage, f, detail);
				}
			}
		};
		if (!look.Any && !((look.Base == RoadBase.Game) & roadPackInstalled))
		{
			throw new RoadsBuildException("nothing", "вид ничего не меняет", 0L);
		}
		progress("inventory", 0.0, null);
		RoadsInventory roadsInventory = RoadsInventory.Load(gtaRoot, look.Base, roadPackInstalled, (double f) =>
		{
			progress("inventory", f, null);
		}, ct, log);
		string text = Key(roadsInventory.GameKey, look);
		RoadsBuildResult roadsBuildResult = TryCached(text);
		if ((object)roadsBuildResult != null)
		{
			progress("done", 1.0, null);
			return roadsBuildResult;
		}
		bool all = (look.Base == RoadBase.Game) & roadPackInstalled;
		List<RoadsInventoryDict> targets = roadsInventory.Dicts.Where((RoadsInventoryDict d) => all || d.Sheets.Any((RoadsInventorySheet s) => look.ForSheet(s.Part, s.Family).Touches(s.Part, s.Far))).ToList();
		if (targets.Count == 0)
		{
			throw new RoadsBuildException("nothing", "вид ничего не меняет", 0L);
		}
		long dictBytes = targets.Sum((RoadsInventoryDict d) => d.Bytes);
		Directory.CreateDirectory(BuildRoot);
		long num = NeedBytes(dictBytes);
		long num2 = AppDataRoot.FreeSpaceBytes(BuildRoot);
		if (num2 >= 0 && num2 < num)
		{
			throw new RoadsBuildException("disk", $"мало места: нужно {num / 1048576} МБ, свободно {num2 / 1048576} МБ", num);
		}
		string work = Path.Combine(BuildRoot, "work_" + Guid.NewGuid().ToString("N").Substring(0, 8));
		string ytdDir = Path.Combine(work, "ytd");
		Directory.CreateDirectory(ytdDir);
		try
		{
			RoadsGameIndex ix = RoadsGameIndex.Build(gtaRoot, look.Base, roadPackInstalled, log);
			ConcurrentBag<(string Name, long Bytes)> built = new ConcurrentBag<(string, long)>();
			int done = 0;
			int sheets = 0;
			ParallelOptions parallelOptions = new ParallelOptions
			{
				MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount - 1, 1, 8),
				CancellationToken = ct
			};
			Exception ex2 = default;
			try
			{
				Parallel.ForEach(targets, parallelOptions, (RoadsInventoryDict d) =>
				{
					if (!ix.Ytd.TryGetValue(d.Name, out RoadsGameIndex.Hit value))
					{
						throw new RoadsBuildException("build", "словарь " + d.Name + " пропал из игры: обнови список дорог", 0L);
					}
					YtdFile ytdFile = new YtdFile();
					ytdFile.Load(RoadsGameIndex.Data(value), value.Entry);
					int num6 = 0;
					Texture[] array = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
					foreach (Texture texture in array)
					{
						ct.ThrowIfCancellationRequested();
						RoadSheet roadSheet = RoadSheetClassifier.Classify(texture.Name);
						if ((object)roadSheet != null && RoadsTextureCodec.LevelLengths(texture) != null)
						{
							List<RoadsTextureCodec.Level> levels = RoadsTextureCodec.Decode(texture);
							List<RoadsTextureCodec.Level> list3 = RoadsLookEngine.Apply(look.ForSheet(roadSheet.Part, roadSheet.Family), roadSheet.Part, roadSheet.Far, levels, images, roadSheet.Atlas);
							if (list3 != null)
							{
								texture.Data.FullData = RoadsTextureCodec.Encode(texture, list3);
								num6++;
							}
						}
					}
					if ((num6 > 0) | all)
					{
						byte[] array2 = ytdFile.Save();
						if (array2.LongLength > 104857600)
						{
							throw new RoadsBuildException("build", "словарь " + d.Name + " вырос больше 100 МБ", 0L);
						}
						File.WriteAllBytes(Path.Combine(ytdDir, d.Name), array2);
						built.Add((d.Name, array2.LongLength));
						Interlocked.Add(ref sheets, num6);
					}
					int num7 = Interlocked.Increment(ref done);
					if (num7 % 8 == 0 || num7 == targets.Count)
					{
						progress("textures", (double)num7 / (double)targets.Count, $"{num7}/{targets.Count}");
					}
				});
			}
			catch (AggregateException ex) when (((Func<bool>)delegate
			{
				// Could not convert BlockContainer to single expression
				ex2 = ex.InnerExceptions.FirstOrDefault((Exception e) => (e is RoadsBuildException || e is OutOfMemoryException) ? true : false);
				return ex2 != null;
			}).Invoke())
			{
				if (ex2 is OutOfMemoryException inner)
				{
					throw new RoadsBuildException("memory", "не хватило памяти", 0L, inner);
				}
				throw ex2;
			}
			catch (OutOfMemoryException inner2)
			{
				throw new RoadsBuildException("memory", "не хватило памяти", 0L, inner2);
			}
			ct.ThrowIfCancellationRequested();
			if (built.IsEmpty)
			{
				throw new RoadsBuildException("nothing", "вид ничего не меняет", 0L);
			}
			CustomRoadsDlc.Layout plan = CustomRoadsDlc.Plan(built.ToList());
			string?[] streamPaths = new string[plan.Streams.Count];
			int streamsDone = 0;
			int streamsTotal = Enumerable.Count(plan.Streams, (IReadOnlyList<string> s) => s.Count > 0);
			progress("archives", 0.0, null);
			Parallel.For(0, plan.Streams.Count, new ParallelOptions
			{
				MaxDegreeOfParallelism = 2,
				CancellationToken = ct
			}, (int i) =>
			{
				if (plan.Streams[i].Count != 0)
				{
					string text3 = Path.Combine(work, CustomRoadsDlc.StreamArchiveName(i));
					CustomRoadsDlc.BuildStreamArchive(text3, plan.Streams[i].Select((string n) => Path.Combine(ytdDir, n)));
					streamPaths[i] = text3;
					progress("archives", (double)Interlocked.Increment(ref streamsDone) / (double)streamsTotal, null);
				}
			});
			try
			{
				Directory.Delete(ytdDir, recursive: true);
			}
			catch
			{
			}
			string outDir = Path.Combine(work, "out");
			List<string> list = new List<string>();
			for (int num3 = 0; num3 < plan.Packs.Count; num3++)
			{
				ct.ThrowIfCancellationRequested();
				progress("packs", (double)num3 / (double)plan.Packs.Count, CustomRoadsDlc.PackName(num3));
				list.Add(CustomRoadsDlc.BuildPack(outDir, num3, plan.Packs[num3].Select((int i) => (i: i, streamPaths[i])).ToList()));
				foreach (int item in plan.Packs[num3])
				{
					try
					{
						File.Delete(streamPaths[item]);
					}
					catch
					{
					}
				}
			}
			string dir = Path.Combine(BuildRoot, text);
			foreach (string item2 in from d in Directory.EnumerateDirectories(BuildRoot)
				where !Path.GetFileName(d).StartsWith("work_")
				select d)
			{
				try
				{
					Directory.Delete(item2, recursive: true);
				}
				catch
				{
				}
			}
			Directory.CreateDirectory(dir);
			List<string> list2 = new List<string>();
			for (int num4 = 0; num4 < list.Count; num4++)
			{
				string text2 = CustomRoadsDlc.PackName(num4);
				Directory.CreateDirectory(Path.Combine(dir, text2));
				File.Move(list[num4], Path.Combine(dir, text2, "dlc.rpf"), overwrite: true);
				list2.Add(text2);
			}
			long num5 = list2.Sum((string n) => new FileInfo(Path.Combine(dir, n, "dlc.rpf")).Length);
			File.WriteAllText(Path.Combine(dir, "build.json"), JsonSerializer.Serialize(new Manifest
			{
				Packs = list2,
				Dicts = built.Count,
				Sheets = sheets,
				Bytes = num5,
				Look = look.ToJson(),
				BuiltAt = DateTime.UtcNow
			}));
			progress("done", 1.0, null);
			log($"дороги собраны: словарей {built.Count}, листов {sheets}, паков {list2.Count}, {num5 / 1048576} МБ");
			return new RoadsBuildResult(list2.Select((string n) => Path.Combine(dir, n, "dlc.rpf")).ToList(), text, built.Count, sheets, num5, FromCache: false);
		}
		finally
		{
			try
			{
				if (Directory.Exists(work))
				{
					Directory.Delete(work, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	public static RoadsBuildResult Adopt(string key, RoadsLook look, IReadOnlyList<string> packs, int dicts, int sheets)
	{
		int count = packs.Count;
		if ((count > 2 || count == 0) ? true : false)
		{
			throw new ArgumentException("паков 1 или 2", "packs");
		}
		Directory.CreateDirectory(BuildRoot);
		string dir = Path.Combine(BuildRoot, key);
		List<string> list = packs.Select(Path.GetFullPath).ToList();
		foreach (string old in from d in Directory.EnumerateDirectories(BuildRoot)
			where !Path.GetFileName(d).StartsWith("work_")
			select d)
		{
			if (!list.Any((string p) => p.StartsWith(Path.GetFullPath(old) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
			{
				try
				{
					Directory.Delete(old, recursive: true);
				}
				catch
				{
				}
			}
		}
		Directory.CreateDirectory(dir);
		List<string> list2 = new List<string>();
		for (int num = 0; num < list.Count; num++)
		{
			string text = CustomRoadsDlc.PackName(num);
			string text2 = Path.Combine(dir, text, "dlc.rpf");
			Directory.CreateDirectory(Path.GetDirectoryName(text2));
			if (!string.Equals(list[num], text2, StringComparison.OrdinalIgnoreCase))
			{
				File.Move(list[num], text2, overwrite: true);
			}
			list2.Add(text);
		}
		long bytes = list2.Sum((string n) => new FileInfo(Path.Combine(dir, n, "dlc.rpf")).Length);
		File.WriteAllText(Path.Combine(dir, "build.json"), JsonSerializer.Serialize(new Manifest
		{
			Packs = list2,
			Dicts = dicts,
			Sheets = sheets,
			Bytes = bytes,
			Look = look.ToJson(),
			BuiltAt = DateTime.UtcNow
		}));
		return new RoadsBuildResult(list2.Select((string n) => Path.Combine(dir, n, "dlc.rpf")).ToList(), key, dicts, sheets, bytes, FromCache: false);
	}

	public static void CleanupStale()
	{
		try
		{
			if (!Directory.Exists(BuildRoot))
			{
				return;
			}
			foreach (string item in Directory.EnumerateDirectories(BuildRoot, "work_*"))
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
		catch
		{
		}
	}
}
