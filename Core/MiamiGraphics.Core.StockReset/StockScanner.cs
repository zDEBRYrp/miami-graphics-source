using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.StockReset;

public static class StockScanner
{
	public sealed record WalkedFile(string Path, long Size, DateTime MtimeUtc);

	public const double TrustPresentShare = 0.9;

	public const int TrustMinFiles = 20;

	public const int ListLimit = 400;

	private const int ReadBlock = 4194304;

	public static readonly IReadOnlyDictionary<string, string> Executables = new Dictionary<string, string>
	{
		["Legacy"] = "GTA5.exe",
		["Enhanced"] = "GTA5_Enhanced.exe"
	};

	public static (List<WalkedFile> Files, List<string> Links) Walk(string root, CancellationToken ct)
	{
		List<WalkedFile> list = new List<WalkedFile>();
		List<string> list2 = new List<string>();
		Stack<(DirectoryInfo, string)> stack = new Stack<(DirectoryInfo, string)>();
		stack.Push((new DirectoryInfo(root), ""));
		while (stack.Count > 0)
		{
			ct.ThrowIfCancellationRequested();
			var (directoryInfo, text) = stack.Pop();
			IEnumerable<FileSystemInfo> enumerable;
			try
			{
				enumerable = directoryInfo.EnumerateFileSystemInfos("*", new EnumerationOptions
				{
					IgnoreInaccessible = true,
					AttributesToSkip = FileAttributes.None
				}).ToList();
			}
			catch
			{
				continue;
			}
			foreach (FileSystemInfo item2 in enumerable)
			{
				string text2 = ((text.Length == 0) ? item2.Name : (text + "/" + item2.Name));
				if ((item2.Attributes & FileAttributes.ReparsePoint) != 0)
				{
					list2.Add(text2);
				}
				else if (item2 is DirectoryInfo item)
				{
					stack.Push((item, text2));
				}
				else if (item2 is FileInfo fileInfo)
				{
					list.Add(new WalkedFile(text2, fileInfo.Length, fileInfo.LastWriteTimeUtc));
				}
			}
		}
		return (Files: list, Links: list2);
	}

	public static List<StockExtra> GroupExtras(IReadOnlyList<(WalkedFile File, string Kind)> extras, IEnumerable<string> others)
	{
		Dictionary<string, int> totals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, int> extraCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		foreach (var extra in extras)
		{
			foreach (string item3 in Parents(extra.File.Path))
			{
				Bump(totals, item3);
				Bump(extraCount, item3);
			}
		}
		foreach (string other in others)
		{
			foreach (string item4 in Parents(other))
			{
				Bump(totals, item4);
			}
		}
		Dictionary<string, (string, string, int, long, Dictionary<string, int>)> dictionary = new Dictionary<string, (string, string, int, long, Dictionary<string, int>)>(StringComparer.OrdinalIgnoreCase);
		foreach (var extra2 in extras)
		{
			WalkedFile item = extra2.File;
			string item2 = extra2.Kind;
			string text = Parents(item.Path).FirstOrDefault(Pure);
			string key = text ?? item.Path;
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = (text ?? item.Path, (text == null) ? "file" : "dir", 0, 0L, new Dictionary<string, int>());
			}
			value.Item3++;
			value.Item4 += item.Size;
			Bump(value.Item5, item2);
			dictionary[key] = value;
		}
		return (from u in dictionary.Values.Select(((string Path, string Type, int Files, long Bytes, Dictionary<string, int> Kinds) u) => new StockExtra(u.Path, u.Type, u.Kinds.OrderByDescending((KeyValuePair<string, int> k) => k.Value).ThenBy((KeyValuePair<string, int> k) => k.Key, StringComparer.Ordinal).First()
				.Key, u.Files, u.Bytes))
			orderby u.Bytes descending
			select u).ThenBy((StockExtra u) => u.Path, StringComparer.OrdinalIgnoreCase).ToList();
		static void Bump(Dictionary<string, int> map, string key2)
		{
			map[key2] = ((!map.TryGetValue(key2, out var value2)) ? 1 : (value2 + 1));
		}
		static IEnumerable<string> Parents(string rel)
		{
			string[] parts = rel.Split('/');
			for (int i = 1; i < parts.Length; i++)
			{
				yield return string.Join('/', parts, 0, i);
			}
		}
		bool Pure(string dir)
		{
			if (totals.TryGetValue(dir, out var value2) && value2 > 0 && extraCount.TryGetValue(dir, out var value3))
			{
				return value3 == value2;
			}
			return false;
		}
	}

	public static StockScanReport Scan(string gameRoot, StockManifestLookup lookup, StockScanMode mode, StockHashCache? cache, IProgress<StockScanProgress>? progress, CancellationToken ct, string edition = "Legacy", string store = "Rockstar", string? exeVersion = null, string? exeSha256 = null)
	{
		List<(WalkedFile File, StockFile Expected)> toCheck;
		long totalBytes;
		long doneBytes;
		int done;
		Stopwatch sw;
		using (BackgroundWork.LowerThread())
		{
			StockManifest manifest = lookup.Manifest;
			StockRules stockRules = StockRules.For(manifest);
			progress?.Report(new StockScanProgress("walk", 0, 0, 0L, 0L));
			(List<WalkedFile> Files, List<string> Links) tuple = Walk(gameRoot, ct);
			List<WalkedFile> item = tuple.Files;
			List<string> item2 = tuple.Links;
			Dictionary<string, WalkedFile> onDisk = new Dictionary<string, WalkedFile>(StringComparer.OrdinalIgnoreCase);
			foreach (WalkedFile item3 in item)
			{
				onDisk[item3.Path] = item3;
			}
			Dictionary<string, StockFile> dictionary = new Dictionary<string, StockFile>(StringComparer.OrdinalIgnoreCase);
			foreach (StockFile item4 in manifest?.Files ?? new List<StockFile>())
			{
				dictionary[item4.Path] = item4;
			}
			int num = ((manifest != null) ? Enumerable.Count(manifest.Files, (StockFile f) => onDisk.ContainsKey(f.Path)) : 0);
			bool flag = manifest != null && !manifest.Partial && manifest.Files.Count >= 20 && (double)num >= (double)manifest.Files.Count * 0.9;
			List<(WalkedFile, string)> list = new List<(WalkedFile, string)>();
			List<string> list2 = new List<string>();
			toCheck = new List<(WalkedFile, StockFile)>();
			int num2 = 0;
			int num3 = 0;
			int num4 = 0;
			foreach (WalkedFile item5 in item)
			{
				if (StockRules.IsMgOwn(item5.Path))
				{
					num2++;
					list2.Add(item5.Path);
					continue;
				}
				if (dictionary.TryGetValue(item5.Path, out var value))
				{
					toCheck.Add((item5, value));
					list2.Add(item5.Path);
					continue;
				}
				if (stockRules.IsIgnored(item5.Path))
				{
					num3++;
					list2.Add(item5.Path);
					continue;
				}
				string text = stockRules.NonStockKind(item5.Path) ?? ((!flag) ? null : (StockRules.IsDlcPath(item5.Path) ? "dlc" : "other"));
				if (text != null)
				{
					list.Add((item5, text));
					continue;
				}
				num4++;
				list2.Add(item5.Path);
			}
			int headBytes = manifest?.HeadBytes ?? 1048576;
			totalBytes = toCheck.Sum(((WalkedFile File, StockFile Expected) c) =>
			{
				long result = ((c.File.Size == c.Expected.Size) ? ((!NeedsFull(c.Expected)) ? Math.Min(c.File.Size, headBytes) : c.File.Size) : 0);
				return result;
			});
			doneBytes = 0L;
			done = 0;
			sw = Stopwatch.StartNew();
			Report(force: true);
			List<StockModified> list3 = new List<StockModified>();
			foreach (var (walkedFile, stockFile) in toCheck)
			{
				ct.ThrowIfCancellationRequested();
				done++;
				if (walkedFile.Size != stockFile.Size)
				{
					list3.Add(new StockModified(walkedFile.Path, "size", walkedFile.Size, stockFile.Size));
					Report();
					continue;
				}
				string file = Path.Combine(gameRoot, walkedFile.Path.Replace('/', Path.DirectorySeparatorChar));
				StockHashCache.Entry entry = cache?.Get(walkedFile.Path, walkedFile.Size, walkedFile.MtimeUtc) ?? new StockHashCache.Entry
				{
					Size = walkedFile.Size,
					MtimeTicks = walkedFile.MtimeUtc.Ticks
				};
				try
				{
					if (stockFile.Head != null && mode == StockScanMode.Quick)
					{
						StockHashCache.Entry entry2 = entry;
						if (entry2.Head == null)
						{
							string text2 = (entry2.Head = HashHead(file, headBytes));
						}
						doneBytes += Math.Min(walkedFile.Size, headBytes);
						if (!string.Equals(entry.Head, stockFile.Head, StringComparison.Ordinal))
						{
							list3.Add(new StockModified(walkedFile.Path, "content", walkedFile.Size, stockFile.Size));
						}
					}
					else if (stockFile.Sha256 != null)
					{
						if (entry.Sha256 == null)
						{
							long num5 = doneBytes;
							entry.Sha256 = HashFile(file, (int n) =>
							{
								doneBytes += n;
								Report();
							}, ct);
							doneBytes = num5 + walkedFile.Size;
						}
						else
						{
							doneBytes += walkedFile.Size;
						}
						if (!string.Equals(entry.Sha256, stockFile.Sha256, StringComparison.Ordinal))
						{
							list3.Add(new StockModified(walkedFile.Path, "content", walkedFile.Size, stockFile.Size));
						}
					}
					cache?.Put(walkedFile.Path, entry);
				}
				catch (OperationCanceledException)
				{
					throw;
				}
				catch
				{
					list3.Add(new StockModified(walkedFile.Path, "unreadable", walkedFile.Size, stockFile.Size));
				}
				Report();
			}
			Report(force: true);
			List<StockMissing> list4 = (from e in manifest?.Files ?? new List<StockFile>()
				where !onDisk.ContainsKey(e.Path)
				select new StockMissing(e.Path, e.Size)).ToList();
			List<StockExtra> list5 = GroupExtras(list, list2);
			return new StockScanReport
			{
				GameRoot = Path.GetFullPath(gameRoot),
				Mode = ((mode == StockScanMode.Full) ? "full" : "quick"),
				ScannedAtUtc = DateTime.UtcNow,
				ManifestStatus = ((manifest != null) ? (manifest.Partial ? "partial" : (flag ? "matched" : "untrusted")) : ((lookup.Status == StockManifestStatus.Unavailable) ? "unavailable" : "missing")),
				ManifestId = manifest?.Id,
				ManifestSource = lookup.Source,
				ManifestError = lookup.Error,
				Trusted = flag,
				Edition = edition,
				Store = store,
				ExeVersion = exeVersion,
				ExeSha256 = exeSha256,
				Totals = new StockScanTotals(item.Count, manifest?.Files.Count ?? 0, toCheck.Count, list3.Count, list4.Count, list5.Count, list.Count, list5.Sum((StockExtra u) => u.Bytes), num2, num3, num4, item2.Count),
				Modified = list3.Take(400).ToList(),
				Missing = list4.Take(400).ToList(),
				Extras = list5.Take(400).ToList(),
				AllExtras = list5,
				AllModified = list3
			};
		}
		bool NeedsFull(StockFile e)
		{
			if (mode != StockScanMode.Full)
			{
				return e.Head == null;
			}
			return true;
		}
		void Report(bool force = false)
		{
			if (force || sw.ElapsedMilliseconds >= 200)
			{
				sw.Restart();
				progress?.Report(new StockScanProgress("hash", done, toCheck.Count, doneBytes, totalBytes));
			}
		}
	}

	public static async Task<StockScanReport> RunAsync(string gameRoot, StockManifestSource source, StockScanMode mode, StockHashCache? cache, IProgress<StockScanProgress>? progress, CancellationToken ct)
	{
		string edition = PlatformVerify.DetectEdition(gameRoot);
		string store = PlatformVerify.DetectStore(gameRoot);
		string text = Executables[edition];
		string text2 = Path.Combine(gameRoot, text);
		progress?.Report(new StockScanProgress("exe", 0, 0, 0L, 0L));
		string exeSha = null;
		string exeVersion = null;
		if (File.Exists(text2))
		{
			FileInfo fileInfo = new FileInfo(text2);
			StockHashCache.Entry entry = cache?.Get(text, fileInfo.Length, fileInfo.LastWriteTimeUtc) ?? new StockHashCache.Entry
			{
				Size = fileInfo.Length,
				MtimeTicks = fileInfo.LastWriteTimeUtc.Ticks
			};
			StockHashCache.Entry entry2 = entry;
			if (entry2.Sha256 == null)
			{
				entry2.Sha256 = HashFile(text2, null, ct);
			}
			cache?.Put(text, entry);
			exeSha = entry.Sha256;
			try
			{
				exeVersion = FileVersionInfo.GetVersionInfo(text2).FileVersion?.Trim();
			}
			catch
			{
			}
		}
		progress?.Report(new StockScanProgress("manifest", 0, 0, 0L, 0L));
		StockManifestLookup stockManifestLookup = ((exeSha != null) ? (await source.FindAsync(exeSha, store, exeVersion, edition, ct)) : new StockManifestLookup(StockManifestStatus.Missing, source.BuildPartial(exeVersion, edition, store), null, null));
		StockManifestLookup stockManifestLookup2 = stockManifestLookup;
		if (stockManifestLookup2.Status == StockManifestStatus.Missing && stockManifestLookup2.Manifest != null)
		{
			stockManifestLookup2 = stockManifestLookup2 with
			{
				Status = StockManifestStatus.Partial,
				Source = "builtin"
			};
		}
		return Scan(gameRoot, stockManifestLookup2, mode, cache, progress, ct, edition, store, exeVersion, exeSha);
	}

	public static string HashHead(string file, int bytes)
	{
		using FileStream fileStream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
		byte[] array = new byte[bytes];
		int i;
		int num;
		for (i = 0; i < bytes; i += num)
		{
			if ((num = fileStream.Read(array, i, bytes - i)) <= 0)
			{
				break;
			}
		}
		return Convert.ToHexString(SHA256.HashData(array.AsSpan(0, i))).ToLowerInvariant();
	}

	public static string HashFile(string file, Action<int>? onBytes, CancellationToken ct)
	{
		using FileStream fileStream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
		using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		byte[] array = new byte[4194304];
		int num;
		while ((num = fileStream.Read(array, 0, array.Length)) > 0)
		{
			ct.ThrowIfCancellationRequested();
			incrementalHash.AppendData(array, 0, num);
			onBytes?.Invoke(num);
		}
		return Convert.ToHexString(incrementalHash.GetHashAndReset()).ToLowerInvariant();
	}
}
