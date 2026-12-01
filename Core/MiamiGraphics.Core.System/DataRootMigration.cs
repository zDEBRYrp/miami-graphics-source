using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.System;

public static class DataRootMigration
{
	private const long FreeSpaceHeadroomBytes = 536870912L;

	private const string MovingSuffix = ".moving";

	private const int CopyChunkSize = 4194304;

	private static int _running;

	private static (string Source, string DestName)[] MovedTrees()
	{
		return new (string, string)[2]
		{
			(AppDataRoot.CacheRoot, "cache"),
			(AppDataRoot.BackupRoot, "backup")
		};
	}

	internal static async Task WaitUntilIdleAsync(CancellationToken ct)
	{
		while (Volatile.Read(in _running) == 1)
		{
			await Task.Delay(250, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	public static long CurrentPayloadBytes()
	{
		return MovedTrees().Sum(((string Source, string DestName) t) => AppDataRoot.DirectorySizeBytes(t.Source));
	}

	public static async Task<DataMoveResult> MoveAsync(string targetBase, IProgress<DataMoveProgress>? progress, CancellationToken ct)
	{
		string oldBase = AppDataRoot.Base;
		if (Interlocked.Exchange(ref _running, 1) == 1)
		{
			return Fail(oldBase, Loc.T("error.moveAlreadyRunning"));
		}
		if (DataQuota.BusyOrPending)
		{
			Interlocked.Exchange(ref _running, 0);
			progress?.Report(new DataMoveProgress("error", 0, null, 0L, 0L, Loc.T("error.moveBusyInstallOrBackup")));
			return new DataMoveResult(Success: false, oldBase, 0L, SourceRemoved: false, Loc.T("error.moveBusyInstallOrBackup"));
		}
		List<string> createdTemps = new List<string>();
		List<string> createdDirs = new List<string>();
		List<(string Temp, string Final)> pendingMoves = new List<(string, string)>();
		try
		{
			Report(progress, "checking", 0, null, 0L, 0L);
			if (string.IsNullOrWhiteSpace(targetBase))
			{
				return Fail(oldBase, Loc.T("error.moveNoFolderPicked"));
			}
			string newBase;
			try
			{
				newBase = Path.GetFullPath(targetBase.Trim());
			}
			catch (Exception ex)
			{
				return Fail(oldBase, Loc.T("error.moveBadPath", ("detail", ex.Message)));
			}
			if (!AppDataRoot.IsAcceptableRoot(newBase, out string reason))
			{
				return Fail(oldBase, Loc.T("error.folderNotWritable", ("folder", newBase), ("detail", reason)));
			}
			(string Source, string DestName)[] trees = MovedTrees();
			if (PathEquals(newBase, oldBase) && !AppDataRoot.BackupOnLegacyRoot)
			{
				return Fail(oldBase, Loc.T("error.moveAlreadyThere"));
			}
			(string, string)[] array = trees;
			for (int i = 0; i < array.Length; i++)
			{
				(string, string) tuple = array[i];
				string text = Path.Combine(newBase, tuple.Item2);
				if (!PathEquals(text, tuple.Item1))
				{
					if (IsUnder(text, tuple.Item1))
					{
						return Fail(oldBase, Loc.T("error.moveIntoItself"));
					}
					if (IsUnder(tuple.Item1, text))
					{
						return Fail(oldBase, Loc.T("error.moveFolderOverlaps"));
					}
				}
			}
			try
			{
				Directory.CreateDirectory(newBase);
				string probe = Path.Combine(newBase, ".write_probe");
				await File.WriteAllTextAsync(probe, "ok", ct);
				File.Delete(probe);
			}
			catch (Exception ex2)
			{
				return Fail(oldBase, Loc.T("error.folderNotWritable", ("folder", newBase), ("detail", ex2.Message)));
			}
			List<(string Src, string Rel, long Bytes)> items = new List<(string, string, long)>();
			array = trees;
			for (int i = 0; i < array.Length; i++)
			{
				(string, string) tuple2 = array[i];
				var (text2, _) = tuple2;
				if (!Directory.Exists(text2) || PathEquals(text2, Path.Combine(newBase, tuple2.Item2)))
				{
					continue;
				}
				foreach (string item2 in Directory.EnumerateFiles(text2, "*", SearchOption.AllDirectories))
				{
					long length;
					try
					{
						length = new FileInfo(item2).Length;
					}
					catch
					{
						continue;
					}
					items.Add((item2, Path.Combine(tuple2.Item2, Path.GetRelativePath(text2, item2)), length));
				}
			}
			long totalBytes = items.Sum(((string Src, string Rel, long Bytes) tuple7) => tuple7.Bytes);
			if (items.Count == 0)
			{
				SwitchRoot(newBase);
				Report(progress, "done", 100, null, 0L, 0L);
				return new DataMoveResult(Success: true, AppDataRoot.Base, 0L, SourceRemoved: true, null);
			}
			long num = AppDataRoot.FreeSpaceBytes(newBase);
			if (num > 0 && num < totalBytes + 536870912)
			{
				return Fail(oldBase, Loc.T("error.moveNotEnoughFreeSpace", ("free", Mb(num)), ("need", Mb(totalBytes + 536870912))));
			}
			Dictionary<string, string> hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, string> temps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			long done = 0L;
			string tmp;
			foreach (var it in items)
			{
				ct.ThrowIfCancellationRequested();
				string probe = Path.Combine(newBase, it.Rel);
				string directoryName = Path.GetDirectoryName(probe);
				if (!Directory.Exists(directoryName))
				{
					Directory.CreateDirectory(directoryName);
					createdDirs.Add(directoryName);
				}
				tmp = probe + ".moving";
				string value;
				try
				{
					value = await CopyWithHashAsync(it.Src, tmp, done, totalBytes, progress, "copying", ct);
				}
				catch (FileNotFoundException)
				{
					done += it.Bytes;
					continue;
				}
				createdTemps.Add(tmp);
				temps[it.Rel] = tmp;
				pendingMoves.Add((tmp, probe));
				hashes[it.Rel] = value;
				done += it.Bytes;
				Report(progress, "copying", Pct(done, totalBytes), Path.GetFileName(it.Src), done, totalBytes);
				tmp = null;
			}
			long verified = 0L;
			foreach (var it in items)
			{
				ct.ThrowIfCancellationRequested();
				if (hashes.TryGetValue(it.Rel, out tmp) && temps.TryGetValue(it.Rel, out string value2))
				{
					string b = await HashFileAsync(value2, verified, totalBytes, progress, "verifying", ct);
					if (!string.Equals(tmp, b, StringComparison.OrdinalIgnoreCase))
					{
						RollbackCopies(createdTemps, createdDirs);
						return Fail(oldBase, Loc.T("error.moveChecksumMismatch", ("file", Path.GetFileName(it.Src))));
					}
					verified += it.Bytes;
					Report(progress, "verifying", Pct(verified, totalBytes), Path.GetFileName(it.Src), verified, totalBytes);
					tmp = null;
				}
			}
			if (DataQuota.BusyOrPending)
			{
				RollbackCopies(createdTemps, createdDirs);
				return Fail(oldBase, Loc.T("error.moveInterruptedByInstall"));
			}
			Report(progress, "switching", 100, null, totalBytes, totalBytes);
			foreach (var (sourceFileName, text3) in pendingMoves)
			{
				try
				{
					File.Move(sourceFileName, text3, overwrite: true);
				}
				catch (Exception ex4)
				{
					return Fail(oldBase, Loc.T("error.moveFilePlaceFailed", ("file", Path.GetFileName(text3)), ("detail", ex4.Message)));
				}
			}
			try
			{
				SwitchRoot(newBase);
			}
			catch (Exception ex5)
			{
				return Fail(oldBase, Loc.T("error.moveSaveNewPathFailed", ("detail", ex5.Message)));
			}
			Report(progress, "cleanup", 100, null, totalBytes, totalBytes);
			HashSet<string> hashSet = new HashSet<string>(hashes.Keys, StringComparer.OrdinalIgnoreCase);
			bool flag = true;
			string text4 = null;
			int num2 = 0;
			array = trees;
			for (int i = 0; i < array.Length; i++)
			{
				(string, string) tuple5 = array[i];
				var (text5, _) = tuple5;
				if (!Directory.Exists(text5) || PathEquals(text5, Path.Combine(newBase, tuple5.Item2)))
				{
					continue;
				}
				string[] files;
				try
				{
					files = Directory.GetFiles(text5, "*", SearchOption.AllDirectories);
				}
				catch (Exception)
				{
					flag = false;
					if (text4 == null)
					{
						text4 = text5;
					}
					continue;
				}
				string[] array2 = files;
				foreach (string path in array2)
				{
					string item = Path.Combine(tuple5.Item2, Path.GetRelativePath(text5, path));
					if (!hashSet.Contains(item))
					{
						num2++;
						continue;
					}
					try
					{
						File.Delete(path);
					}
					catch (Exception)
					{
						flag = false;
						if (text4 == null)
						{
							text4 = text5;
						}
					}
				}
				TryRemoveEmptyDirs(text5);
				if (Directory.Exists(text5) && Directory.EnumerateFileSystemEntries(text5).Any())
				{
					flag = false;
					if (text4 == null)
					{
						text4 = text5;
					}
				}
			}
			Report(progress, "done", 100, null, totalBytes, totalBytes);
			string errorMessage = null;
			if (!flag)
			{
				errorMessage = ((num2 > 0) ? Loc.T("misc.moveDoneNewFilesLeft", ("folder", text4), ("count", num2)) : Loc.T("misc.moveDoneOldFolderStuck", ("folder", text4)));
			}
			return new DataMoveResult(Success: true, AppDataRoot.Base, totalBytes, flag, errorMessage);
		}
		catch (OperationCanceledException)
		{
			RollbackCopies(createdTemps, createdDirs);
			return Fail(oldBase, Loc.T("error.moveCancelled"));
		}
		catch (Exception ex9)
		{
			RollbackCopies(createdTemps, createdDirs);
			return Fail(oldBase, Loc.T("error.moveFailed", ("detail", ex9.Message)));
		}
		finally
		{
			Interlocked.Exchange(ref _running, 0);
		}
		DataMoveResult Fail(string root, string message)
		{
			progress?.Report(new DataMoveProgress("error", 0, null, 0L, 0L, message));
			return new DataMoveResult(Success: false, root, 0L, SourceRemoved: false, message);
		}
	}

	private static void SwitchRoot(string newBase)
	{
		if (PathEquals(newBase, AppDataRoot.DefaultBase))
		{
			AppDataRoot.Set(null, null, clearRootOverride: true);
		}
		else
		{
			AppDataRoot.Set(null, newBase);
		}
	}

	private static void TryRemoveEmptyDirs(string root)
	{
		try
		{
			foreach (string item in from x in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories)
				orderby x.Length descending
				select x)
			{
				try
				{
					if (!Directory.EnumerateFileSystemEntries(item).Any())
					{
						Directory.Delete(item);
					}
				}
				catch
				{
				}
			}
			if (!Directory.EnumerateFileSystemEntries(root).Any())
			{
				Directory.Delete(root);
			}
		}
		catch (Exception)
		{
		}
	}

	private static void RollbackCopies(List<string> files, List<string> dirs)
	{
		foreach (string file in files)
		{
			try
			{
				if (File.Exists(file))
				{
					File.Delete(file);
				}
			}
			catch
			{
			}
		}
		foreach (string item in from x in dirs.Distinct()
			orderby x.Length descending
			select x)
		{
			try
			{
				if (Directory.Exists(item) && !Directory.EnumerateFileSystemEntries(item).Any())
				{
					Directory.Delete(item);
				}
			}
			catch
			{
			}
		}
	}

	private static async Task<string> CopyWithHashAsync(string src, string tmp, long baseDone, long totalBytes, IProgress<DataMoveProgress>? progress, string phase, CancellationToken ct)
	{
		using SHA256 sha = SHA256.Create();
		_ = 4;
		try
		{
			await using (FileStream s = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4194304, FileOptions.Asynchronous | FileOptions.SequentialScan))
			{
				await using FileStream d = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4194304, FileOptions.WriteThrough | FileOptions.Asynchronous);
				byte[] buf = new byte[4194304];
				long fileDone = 0L;
				int lastPct = -1;
				while (true)
				{
					int num;
					int read = (num = await s.ReadAsync(buf.AsMemory(0, 4194304), ct));
					if (num <= 0)
					{
						break;
					}
					sha.TransformBlock(buf, 0, read, null, 0);
					await d.WriteAsync(buf.AsMemory(0, read), ct);
					fileDone += read;
					int num2 = Pct(baseDone + fileDone, totalBytes);
					if (num2 != lastPct)
					{
						Report(progress, phase, num2, Path.GetFileName(src), baseDone + fileDone, totalBytes);
						lastPct = num2;
					}
				}
				sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
				await d.FlushAsync(ct);
				d.Flush(flushToDisk: true);
			}
			try
			{
				File.SetLastWriteTimeUtc(tmp, File.GetLastWriteTimeUtc(src));
				File.SetLastAccessTimeUtc(tmp, File.GetLastAccessTimeUtc(src));
			}
			catch
			{
			}
			return Convert.ToHexString(sha.Hash).ToLowerInvariant();
		}
		catch
		{
			try
			{
				if (File.Exists(tmp))
				{
					File.Delete(tmp);
				}
			}
			catch
			{
			}
			throw;
		}
	}

	private static async Task<string> HashFileAsync(string path, long baseDone, long totalBytes, IProgress<DataMoveProgress>? progress, string phase, CancellationToken ct)
	{
		using SHA256 sha = SHA256.Create();
		string result;
		await using (FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4194304, FileOptions.Asynchronous | FileOptions.SequentialScan))
		{
			byte[] buf = new byte[4194304];
			long fileDone = 0L;
			int lastPct = -1;
			int num;
			while ((num = await s.ReadAsync(buf.AsMemory(0, 4194304), ct)) > 0)
			{
				sha.TransformBlock(buf, 0, num, null, 0);
				fileDone += num;
				int num2 = Pct(baseDone + fileDone, totalBytes);
				if (num2 != lastPct)
				{
					Report(progress, phase, num2, Path.GetFileName(path), baseDone + fileDone, totalBytes);
					lastPct = num2;
				}
			}
			sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
			result = Convert.ToHexString(sha.Hash).ToLowerInvariant();
		}
		return result;
	}

	private static void Report(IProgress<DataMoveProgress>? p, string phase, int percent, string? file, long done, long total)
	{
		p?.Report(new DataMoveProgress(phase, percent, file, done, total, null));
	}

	private static int Pct(long done, long total)
	{
		if (total > 0)
		{
			return (int)(done * 100 / total);
		}
		return 100;
	}

	private static long Mb(long bytes)
	{
		return bytes / 1048576;
	}

	private static bool PathEquals(string a, string b)
	{
		try
		{
			return string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	private static bool IsUnder(string candidate, string parent)
	{
		try
		{
			string text = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar);
			string text2 = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar);
			return text.Equals(text2, StringComparison.OrdinalIgnoreCase) || text.StartsWith(text2 + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}
}
