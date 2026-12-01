using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.StockReset;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.RestorePoints;

public sealed class RestorePointStore
{
	private sealed class Settings
	{
		[JsonPropertyName("budgetBytes")]
		public long BudgetBytes { get; set; } = 4294967296L;
	}

	public const long DefaultBudgetBytes = 4294967296L;

	public const long MinBudgetBytes = 536870912L;

	public const long MaxBudgetBytes = 68719476736L;

	public const long DefaultMinFreeBytes = 2147483648L;

	private static readonly Regex IdRe = new Regex("^\\d{8}-\\d{6}-[0-9a-f]{8}$", RegexOptions.Compiled);

	private static readonly Dictionary<string, SemaphoreSlim> Locks = new Dictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

	private readonly SemaphoreSlim _lock;

	public string Root { get; }

	public ChunkStore Chunks { get; }

	private string PointsDir => Path.Combine(Root, "points");

	private string SettingsPath => Path.Combine(Root, "settings.json");

	public long MinFreeBytes { get; init; } = 2147483648L;

	public Func<string, long> FreeBytes { get; init; } = DefaultFreeBytes;

	public Func<DateTime> Now { get; init; } = () => DateTime.UtcNow;

	public long? BudgetOverride { get; init; }

	public long BudgetBytes
	{
		get
		{
			long? budgetOverride = BudgetOverride;
			if (budgetOverride.HasValue)
			{
				return budgetOverride.GetValueOrDefault();
			}
			try
			{
				return Math.Clamp((File.Exists(SettingsPath) ? AtomicFile.ReadJson<Settings>(SettingsPath) : null)?.BudgetBytes ?? 4294967296L, 536870912L, 68719476736L);
			}
			catch
			{
				return 4294967296L;
			}
		}
	}

	public RestorePointStore(string root)
	{
		Root = Path.GetFullPath(root);
		Chunks = new ChunkStore(Path.Combine(Root, "chunks"));
		lock (Locks)
		{
			if (!Locks.TryGetValue(Root, out SemaphoreSlim value))
			{
				value = (Locks[Root] = new SemaphoreSlim(1, 1));
			}
			_lock = value;
		}
	}

	public static RestorePointStore CreateDefault()
	{
		return new RestorePointStore(AppDataRoot.BackupDir("restore_points"));
	}

	private static long DefaultFreeBytes(string dir)
	{
		try
		{
			return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace;
		}
		catch
		{
			return long.MaxValue;
		}
	}

	public List<string> SetBudget(long bytes)
	{
		_lock.Wait();
		try
		{
			Directory.CreateDirectory(Root);
			AtomicFile.WriteJson(SettingsPath, new Settings
			{
				BudgetBytes = Math.Clamp(bytes, 536870912L, 68719476736L)
			});
			return EnforceBudgetLocked(null);
		}
		finally
		{
			_lock.Release();
		}
	}

	private List<RestorePoint> LoadAll()
	{
		List<RestorePoint> list = new List<RestorePoint>();
		if (!Directory.Exists(PointsDir))
		{
			return list;
		}
		foreach (string item in Directory.EnumerateFiles(PointsDir, "*.json"))
		{
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(item);
			if (!IdRe.IsMatch(fileNameWithoutExtension))
			{
				continue;
			}
			RestorePoint restorePoint = null;
			try
			{
				restorePoint = AtomicFile.ReadJson<RestorePoint>(item);
			}
			catch
			{
			}
			if (restorePoint != null || File.Exists(item))
			{
				if (restorePoint == null || restorePoint.SchemaId != "mg-restore-point/1" || restorePoint.Id != fileNameWithoutExtension)
				{
					throw new InvalidDataException("опись точки отката не читается: " + Path.GetFileName(item));
				}
				list.Add(restorePoint);
			}
		}
		return list.OrderBy((RestorePoint p) => p.CreatedAtUtc).ToList();
	}

	private static Dictionary<string, int> RefCounts(IEnumerable<RestorePoint> points)
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (RestorePoint point in points)
		{
			foreach (string item in (from c in point.Files.SelectMany((RestorePointFile f) => f.Chunks)
				select c.H).Distinct())
			{
				dictionary[item] = ((!dictionary.TryGetValue(item, out var value)) ? 1 : (value + 1));
			}
		}
		return dictionary;
	}

	private static RestorePointInfo Info(RestorePoint p, Dictionary<string, int> refs, Dictionary<string, long> onDisk)
	{
		long uniqueBytes = (from h in (from c in p.Files.SelectMany((RestorePointFile f) => f.Chunks)
				select c.H).Distinct()
			where refs.TryGetValue(h, out var value) && value == 1
			select h).Sum((string h) => (!onDisk.TryGetValue(h, out var value)) ? 0 : value);
		return new RestorePointInfo(p.Id, p.CreatedAtUtc, p.Reason, p.Label, p.GameRoot, p.Pinned, p.Files.Select((RestorePointFile f) => new RestorePointFileInfo(f.Path, f.Size)).ToList(), p.Files.Sum((RestorePointFile f) => f.Size), uniqueBytes);
	}

	public RestorePointsSummary List()
	{
		List<RestorePoint> list = LoadAll();
		Dictionary<string, int> refs = RefCounts(list);
		Dictionary<string, long> onDisk = Chunks.Enumerate();
		return new RestorePointsSummary((from p in list
			orderby p.CreatedAtUtc descending
			select Info(p, refs, onDisk)).ToList(), onDisk.Values.Sum(), BudgetBytes, FreeBytes(Root), MinFreeBytes);
	}

	public RestorePoint? Get(string id)
	{
		if (!IdRe.IsMatch(id ?? ""))
		{
			return null;
		}
		string path = Path.Combine(PointsDir, id + ".json");
		if (!File.Exists(path))
		{
			return null;
		}
		return AtomicFile.ReadJson<RestorePoint>(path);
	}

	public Task<RestorePointCapture> CaptureAsync(string gameRoot, IEnumerable<string> relPaths, string reason, string? label, IProgress<RestorePointProgress>? progress, CancellationToken ct)
	{
		return CaptureAsync(gameRoot, relPaths.Select((string rel) => new KeyValuePair<string, string>(rel, null)), reason, label, progress, ct);
	}

	public Task<RestorePointCapture> CaptureAsync(string gameRoot, IEnumerable<KeyValuePair<string, string?>> sources, string reason, string? label, IProgress<RestorePointProgress>? progress, CancellationToken ct)
	{
		return Task.Run(async () =>
		{
			await _lock.WaitAsync(ct);
			try
			{
				using (BackgroundWork.LowerThread())
				{
					(RestorePoint Point, long Added) tuple = CaptureLocked(gameRoot, sources, reason, label, progress, ct);
					RestorePoint item = tuple.Point;
					long item2 = tuple.Added;
					List<string> pruned = EnforceBudgetLocked(item.Id);
					List<RestorePoint> points = LoadAll();
					return new RestorePointCapture(Info(item, RefCounts(points), Chunks.Enumerate()), item2, pruned);
				}
			}
			finally
			{
				_lock.Release();
			}
		}, ct);
	}

	private (RestorePoint Point, long Added) CaptureLocked(string gameRoot, IEnumerable<KeyValuePair<string, string?>> sources, string reason, string? label, IProgress<RestorePointProgress>? progress, CancellationToken ct)
	{
		string game = Path.GetFullPath(gameRoot);
		List<(string, string)> list = (from x in (from g in sources.Select((KeyValuePair<string, string> kv) => (Rel: StockRules.Normalize(kv.Key), Source: kv.Value)).GroupBy(((string Rel, string Source) x) => x.Rel, StringComparer.OrdinalIgnoreCase)
				select g.First()).Select(((string Rel, string Source) x) =>
			{
				string text = StockQuarantine.Inside(game, x.Rel);
				return (Rel: x.Rel, Full: (x.Source == null) ? text : Path.GetFullPath(x.Source));
			})
			where File.Exists(x.Full)
			select x).ToList();
		if (list.Count == 0)
		{
			throw new FileNotFoundException("нечего сохранять: файлов нет");
		}
		long bytesTotal = list.Sum(((string Rel, string Full) x) => new FileInfo(x.Full).Length);
		long done = 0L;
		long added = 0L;
		long sinceCheck = 0L;
		DateTime dateTime = Now();
		RestorePoint restorePoint = new RestorePoint
		{
			Id = $"{dateTime:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N").Substring(0, 8)}",
			CreatedAtUtc = dateTime,
			Reason = (string.IsNullOrWhiteSpace(reason) ? "manual" : reason),
			Label = (string.IsNullOrWhiteSpace(label) ? null : label.Trim().Substring(0, Math.Min(label.Trim().Length, 120))),
			GameRoot = game
		};
		try
		{
			if (FreeBytes(Root) < MinFreeBytes)
			{
				throw new RestorePointSpaceException(FreeBytes(Root));
			}
			foreach (var item3 in list)
			{
				string item = item3.Item1;
				string item2 = item3.Item2;
				FileInfo fileInfo = new FileInfo(item2);
				long length = fileInfo.Length;
				DateTime lastWriteTimeUtc = fileInfo.LastWriteTimeUtc;
				RestorePointFile entry = new RestorePointFile
				{
					Path = item,
					MtimeUtc = lastWriteTimeUtc
				};
				progress?.Report(new RestorePointProgress("capture", item, done, bytesTotal));
				using (FileStream input = new FileStream(item2, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan))
				{
					var (sha, size) = ContentChunker.Chunk(input, (ChunkRef c, ReadOnlyMemory<byte> data) =>
					{
						added += Chunks.Put(c.Sha256, data.Span);
						entry.Chunks.Add(new RestorePointChunk
						{
							H = c.Sha256,
							L = c.Length
						});
						sinceCheck += c.Length;
						if (sinceCheck >= 67108864)
						{
							sinceCheck = 0L;
							long num = FreeBytes(Root);
							if (num < MinFreeBytes)
							{
								throw new RestorePointSpaceException(num);
							}
						}
					}, (long n) =>
					{
						done += n;
					}, ct);
					entry.Sha256 = sha;
					entry.Size = size;
				}
				FileInfo fileInfo2 = new FileInfo(item2);
				if (fileInfo2.Length != length || fileInfo2.LastWriteTimeUtc != lastWriteTimeUtc || entry.Size != length)
				{
					throw new IOException(item + " менялся, пока снималась точка отката");
				}
				restorePoint.Files.Add(entry);
				progress?.Report(new RestorePointProgress("capture", item, done, bytesTotal));
			}
			Directory.CreateDirectory(PointsDir);
			AtomicFile.WriteJson(Path.Combine(PointsDir, restorePoint.Id + ".json"), restorePoint);
			return (Point: restorePoint, Added: added);
		}
		catch
		{
			try
			{
				SweepLocked();
			}
			catch
			{
			}
			throw;
		}
	}

	public Task<RestorePointRestoreResult> RestoreAsync(string id, string expectedGameRoot, bool safetyPoint, IProgress<RestorePointProgress>? progress, CancellationToken ct)
	{
		return Task.Run(async () =>
		{
			await _lock.WaitAsync(ct);
			try
			{
				using (BackgroundWork.LowerThread())
				{
					RestorePoint point = Get(id) ?? throw new FileNotFoundException("нет такой точки отката");
					if (!string.Equals(Path.GetFullPath(point.GameRoot).TrimEnd('\\'), Path.GetFullPath(expectedGameRoot).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
					{
						throw new InvalidOperationException("точка снята с другой папки игры");
					}
					foreach (RestorePointChunk item in point.Files.SelectMany((RestorePointFile f) => f.Chunks))
					{
						if (!Chunks.Has(item.H, item.L))
						{
							throw new ChunkMissingException(item.H);
						}
					}
					string text = null;
					if (safetyPoint)
					{
						List<string> list = (from f in point.Files
							select f.Path into rel
							where File.Exists(StockQuarantine.Inside(point.GameRoot, rel))
							select rel).ToList();
						if (list.Count > 0)
						{
							text = CaptureLocked(point.GameRoot, list.Select((string rel) => new KeyValuePair<string, string>(rel, null)), "beforeRestore", null, progress, ct).Point.Id;
						}
					}
					long bytesTotal = point.Files.Sum((RestorePointFile f) => f.Size);
					long num = 0L;
					List<string> list2 = new List<string>();
					foreach (RestorePointFile file in point.Files)
					{
						ct.ThrowIfCancellationRequested();
						string text2 = StockQuarantine.Inside(point.GameRoot, file.Path);
						if (File.Exists(text2))
						{
							FileInfo fileInfo = new FileInfo(text2);
							if (fileInfo.Length == file.Size && fileInfo.LastWriteTimeUtc == file.MtimeUtc && QuickSame(text2, file))
							{
								num += file.Size;
								list2.Add(file.Path);
								continue;
							}
						}
						progress?.Report(new RestorePointProgress("restore", file.Path, num, bytesTotal));
						Directory.CreateDirectory(Path.GetDirectoryName(text2));
						string text3 = text2 + ".mgrp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
						try
						{
							using (IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
							{
								using (FileStream fileStream = new FileStream(text3, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1048576))
								{
									foreach (RestorePointChunk chunk in file.Chunks)
									{
										ct.ThrowIfCancellationRequested();
										Chunks.CopyTo(chunk.H, chunk.L, fileStream, incrementalHash);
										num += chunk.L;
										progress?.Report(new RestorePointProgress("restore", file.Path, num, bytesTotal));
									}
									fileStream.Flush(flushToDisk: true);
								}
								if (Convert.ToHexString(incrementalHash.GetHashAndReset()).ToLowerInvariant() != file.Sha256 || new FileInfo(text3).Length != file.Size)
								{
									throw new IOException(file.Path + ": собранный файл не сошёлся с точкой");
								}
							}
							MoveOverwrite(text3, text2);
							list2.Add(file.Path);
						}
						catch
						{
							try
							{
								if (File.Exists(text3))
								{
									File.Delete(text3);
								}
							}
							catch
							{
							}
							throw;
						}
					}
					EnforceBudgetLocked(text);
					return new RestorePointRestoreResult(list2, text);
				}
			}
			finally
			{
				_lock.Release();
			}
		}, ct);
	}

	private static bool QuickSame(string path, RestorePointFile f)
	{
		try
		{
			return StockScanner.HashFile(path, null, CancellationToken.None) == f.Sha256;
		}
		catch
		{
			return false;
		}
	}

	private static void MoveOverwrite(string from, string to)
	{
		int num = 0;
		while (true)
		{
			try
			{
				File.Move(from, to, overwrite: true);
				break;
			}
			catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) && num < 5)
			{
				Thread.Sleep(400 * (num + 1));
			}
			num++;
		}
	}

	public void Delete(string id)
	{
		if (!IdRe.IsMatch(id ?? ""))
		{
			throw new ArgumentException("нет такой точки отката");
		}
		_lock.Wait();
		try
		{
			string path = Path.Combine(PointsDir, id + ".json");
			if (File.Exists(path))
			{
				File.Delete(path);
			}
			SweepLocked();
		}
		finally
		{
			_lock.Release();
		}
	}

	public void SetPinned(string id, bool pinned)
	{
		_lock.Wait();
		try
		{
			RestorePoint restorePoint = Get(id) ?? throw new FileNotFoundException("нет такой точки отката");
			restorePoint.Pinned = pinned;
			AtomicFile.WriteJson(Path.Combine(PointsDir, restorePoint.Id + ".json"), restorePoint);
		}
		finally
		{
			_lock.Release();
		}
	}

	public List<string> EnforceBudget()
	{
		_lock.Wait();
		try
		{
			return EnforceBudgetLocked(null);
		}
		finally
		{
			_lock.Release();
		}
	}

	private List<string> EnforceBudgetLocked(string? protectId)
	{
		List<RestorePoint> list = LoadAll();
		Dictionary<string, int> dictionary = RefCounts(list);
		Dictionary<string, long> onDisk = Chunks.Enumerate();
		long num = dictionary.Keys.Sum((string h) => (!onDisk.TryGetValue(h, out var value2)) ? 0 : value2);
		long num2 = FreeBytes(Root);
		long budgetBytes = BudgetBytes;
		List<string> list2 = new List<string>();
		foreach (RestorePoint item in list)
		{
			if (num <= budgetBytes && num2 >= MinFreeBytes)
			{
				break;
			}
			if (item.Pinned || item.Id == protectId)
			{
				continue;
			}
			long num3 = 0L;
			foreach (string item2 in (from c in item.Files.SelectMany((RestorePointFile f) => f.Chunks)
				select c.H).Distinct())
			{
				if (--dictionary[item2] == 0 && onDisk.TryGetValue(item2, out var value))
				{
					num3 += value;
				}
			}
			try
			{
				File.Delete(Path.Combine(PointsDir, item.Id + ".json"));
			}
			catch
			{
				continue;
			}
			num -= num3;
			num2 += num3;
			list2.Add(item.Id);
		}
		if (list2.Count > 0)
		{
			SweepLocked();
		}
		return list2;
	}

	private (int, long) SweepLocked()
	{
		HashSet<string> keep = new HashSet<string>(RefCounts(LoadAll()).Keys, StringComparer.Ordinal);
		return Chunks.Sweep(keep, TimeSpan.Zero);
	}
}
