using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using Microsoft.Win32.SafeHandles;

namespace MiamiGraphics.Core.System;

public static class DataQuota
{
	private sealed record Victim(string Path, bool IsDirectory, long Bytes, DateTime LastUse, string Root, bool IsLink = false);

	private sealed class PendingHold : IDisposable
	{
		private readonly string _reason;

		private int _released;

		public PendingHold(string reason)
		{
			_reason = reason;
			Interlocked.Increment(ref _pending);
		}

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _released, 1) == 0)
			{
				Interlocked.Decrement(ref _pending);
			}
		}
	}

	private sealed class BusyHold : IDisposable
	{
		private readonly string _reason;

		private readonly bool _sweepAfter;

		private int _released;

		public BusyHold(string reason, bool sweepAfter)
		{
			_reason = reason;
			_sweepAfter = sweepAfter;
			Interlocked.Increment(ref _busy);
		}

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _released, 1) == 0)
			{
				Interlocked.Decrement(ref _busy);
				if (_sweepAfter)
				{
					SweepInBackground("после операции «" + _reason + "»");
				}
			}
		}
	}

	private sealed class NoFollowContext
	{
		public string RootFull { get; }

		public string RootReal { get; }

		public Action<string>? Log { get; }

		public string? FirstError { get; private set; }

		public NoFollowContext(string rootFull, string rootReal, Action<string>? log)
		{
			RootFull = rootFull;
			RootReal = rootReal;
			Log = log;
		}

		public void Fail(string message)
		{
			if (FirstError == null)
			{
				string text = (FirstError = message);
			}
		}
	}

	private static readonly string[] Tier1CacheDirs = new string[7] { "assets", "packzips", "redux_patches", "customize_donor_cache", "armor_library", "bigmap", "ffdec_minimap_as" };

	private static readonly string[] Tier0WorkPrefixes = new string[8] { "Redux_analysis_", "Redux_redux_", "Redux_update_", "_unlocked", "_debug", "catalog_inject_", "customize_inject_", "Redux_user_diff_" };

	private static readonly string[] ProtectedWorkDirs = new string[3] { "backup", "Gunpacks", "GunpacksAdmin" };

	private static readonly string[] Tier2CacheDirs = new string[1] { "redux" };

	private static readonly string[] ProtectedCacheDirs = new string[7] { "notracer", "rukzak", "gunskins", "gunsmith", "pergun_tracer", "pergun_core", "fx_workshop" };

	private static readonly string[] ProtectedBackupDirs = new string[10] { "trees", "roads", "bigmap", "rukzak", "graphicsmods", "sounds", "roads_custom", "restore_points", "stock_quarantine", "update2" };

	private static readonly TimeSpan RecentGrace = TimeSpan.FromMinutes(5.0);

	public static Action<string>? Logger;

	private static readonly object _sweepLock = new object();

	private static bool _sweepRunning;

	private static int _busy;

	private static int _pending;

	public const long DiskHeadroomBytes = 2147483648L;

	private static readonly HashSet<string> _linkWarned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private const uint FileListDirectory = 1u;

	private const uint FileReadAttributes = 128u;

	private const uint FileFlagBackupSemantics = 33554432u;

	public static bool SweepInProgress
	{
		get
		{
			lock (_sweepLock)
			{
				return _sweepRunning;
			}
		}
	}

	public static bool Busy => Volatile.Read(in _busy) > 0;

	public static bool Pending => Volatile.Read(in _pending) > 0;

	public static bool BusyOrPending
	{
		get
		{
			if (!Busy)
			{
				return Pending;
			}
			return true;
		}
	}

	private static void Say(string message)
	{
		try
		{
			Logger?.Invoke(message);
		}
		catch
		{
		}
	}

	private static string Human(long bytes)
	{
		if (bytes < 0)
		{
			bytes = 0L;
		}
		double num = (double)bytes / 1024.0 / 1024.0 / 1024.0;
		if (num >= 1.0)
		{
			return $"{num:0.0} ГБ";
		}
		return $"{bytes / 1048576} МБ";
	}

	private static string HumanUi(long bytes)
	{
		if (bytes < 0)
		{
			bytes = 0L;
		}
		double num = (double)bytes / 1024.0 / 1024.0 / 1024.0;
		if (!(num >= 1.0))
		{
			return Loc.T("misc.sizeMb", ("value", bytes / 1048576));
		}
		return Loc.T("misc.sizeGb", ("value", num.ToString("0.0")));
	}

	public static IDisposable Hold(string reason)
	{
		return new BusyHold(reason, sweepAfter: false);
	}

	public static IDisposable HoldPending(string reason)
	{
		return new PendingHold(reason);
	}

	public static IDisposable HoldAndSweepAfter(string reason)
	{
		return new BusyHold(reason, sweepAfter: true);
	}

	public static QuotaSweepResult Sweep(long? limitOverride = null, bool ignoreProtectedFloor = false, TimeSpan? waitForConcurrent = null, long? knownUsedBytes = null)
	{
		long num = limitOverride ?? AppDataRoot.LimitBytes;
		if (Busy)
		{
			Say("идёт установка или бэкап - уборку пропускаем");
			long num2 = AppDataRoot.TotalSizeBytes();
			return new QuotaSweepResult(num, num2, num2, 0L, 0, ComputeProtectedBytes(), num2 > num, "busy");
		}
		bool sweepRunning;
		lock (_sweepLock)
		{
			if (_sweepRunning && waitForConcurrent.HasValue)
			{
				TimeSpan valueOrDefault = waitForConcurrent.GetValueOrDefault();
				if (valueOrDefault > TimeSpan.Zero)
				{
					DateTime dateTime = DateTime.UtcNow + valueOrDefault;
					while (_sweepRunning)
					{
						TimeSpan timeSpan = dateTime - DateTime.UtcNow;
						if (timeSpan <= TimeSpan.Zero)
						{
							break;
						}
						Monitor.Wait(_sweepLock, timeSpan);
					}
				}
			}
			sweepRunning = _sweepRunning;
			if (!sweepRunning)
			{
				_sweepRunning = true;
			}
		}
		if (sweepRunning)
		{
			long num3 = AppDataRoot.TotalSizeBytes();
			Say("уборка уже идёт в другом потоке - второй проход не запускаем");
			return new QuotaSweepResult(num, num3, num3, 0L, 0, ComputeProtectedBytes(), num3 > num, "concurrent");
		}
		try
		{
			long num4 = knownUsedBytes ?? AppDataRoot.TotalSizeBytes();
			long num5 = ComputeProtectedBytes();
			if (num4 <= num)
			{
				return new QuotaSweepResult(num, num4, num4, 0L, 0, num5, StillOverLimit: false, "under_limit");
			}
			if (num5 >= num && !ignoreProtectedFloor)
			{
				long num6 = 0L;
				int num7 = 0;
				foreach (Victim item in CollectWorkDirVictims(RecentGrace).Concat(CollectDeadBackupVictims(RecentGrace)))
				{
					if (!Busy)
					{
						if (TryDelete(item))
						{
							num6 += item.Bytes;
							num7++;
						}
						continue;
					}
					break;
				}
				long afterBytes = ((num7 > 0) ? AppDataRoot.TotalSizeBytes() : num4);
				Say($"лимит {Human(num)} ниже неприкосновенного {Human(num5)} - " + "кеш не трогаю" + ((num7 > 0) ? $", убрал мусор: {num7} единиц на {Human(num6)}" : ", мусора нет"));
				return new QuotaSweepResult(num, num4, afterBytes, num6, num7, num5, StillOverLimit: true, "protected_over_limit");
			}
			long num8 = 0L;
			int num9 = 0;
			int num10 = 0;
			long num11 = num4;
			bool flag = false;
			foreach (IReadOnlyList<Victim> item2 in EnumerateTiers())
			{
				if ((num11 <= num) | flag)
				{
					break;
				}
				foreach (Victim item3 in item2)
				{
					if (num11 > num)
					{
						if (Busy)
						{
							Say("началась установка или бэкап - уборку прерываю на полпути");
							flag = true;
							break;
						}
						if (!TryDelete(item3))
						{
							num10++;
							continue;
						}
						num8 += item3.Bytes;
						num11 -= item3.Bytes;
						num9++;
						continue;
					}
					break;
				}
			}
			long num12 = ((num9 > 0 || num10 > 0) ? AppDataRoot.TotalSizeBytes() : num4);
			bool flag2 = num12 > num;
			string text;
			if (num9 > 0)
			{
				text = "freed";
			}
			else if (flag)
			{
				text = "busy";
			}
			else
			{
				text = ((num10 > 0) ? "delete_failed" : "no_victims");
			}
			if (flag2)
			{
				Say($"после уборки всё ещё {Human(num12)} при цели {Human(num)}; защищено {Human(num5)}" + (flag ? " (проход прерван начавшейся установкой)" : "") + ((num10 > 0) ? $"; не удалось удалить единиц: {num10}" : ""));
			}
			Say($"уборка [{text}]: {Human(num4)} -> {Human(num12)}, удалено {num9} единиц на {Human(num8)}");
			return new QuotaSweepResult(num, num4, num12, num8, num9, num5, flag2, text);
		}
		catch (Exception ex)
		{
			Say("уборка упала целиком: " + ex.Message);
			long num13 = AppDataRoot.TotalSizeBytes();
			return new QuotaSweepResult(num, num13, num13, 0L, 0, 0L, num13 > num, "error");
		}
		finally
		{
			lock (_sweepLock)
			{
				_sweepRunning = false;
				Monitor.PulseAll(_sweepLock);
			}
		}
	}

	public static QuotaReservation TryReserve(long needBytes, string what)
	{
		long limitBytes = AppDataRoot.LimitBytes;
		try
		{
			if (needBytes <= 0)
			{
				return new QuotaReservation(Ok: true, 0L, 0L, limitBytes, 0L, 0L, null);
			}
			long num = AppDataRoot.TotalSizeBytes();
			if (num + needBytes <= limitBytes)
			{
				return new QuotaReservation(Ok: true, needBytes, num, limitBytes, 0L, 0L, null);
			}
			long num2 = ComputeProtectedBytes();
			long num3 = ReclaimableBytes();
			long num4 = num - num3;
			long? knownUsedBytes;
			if (num4 + needBytes > limitBytes)
			{
				long num5 = ReclaimableBytes(TimeSpan.Zero);
				if (num - num5 + needBytes <= limitBytes)
				{
					Say($"«{what}»: место есть, но удаляемые записи ещё моложе {RecentGrace.TotalMinutes:0} мин - пускаем, подметём после установки (нужно {Human(needBytes)}, занято {Human(num)}/{Human(limitBytes)}, дозреет {Human(num5)})");
					return new QuotaReservation(Ok: true, needBytes, num, limitBytes, num2, 0L, null);
				}
				long num6 = AppDataRoot.FreeSpaceBytes(AppDataRoot.CacheRoot);
				if (num6 >= needBytes + 2147483648u)
				{
					long num7 = num;
					if (!Busy)
					{
						long? limitOverride = Math.Max(0L, limitBytes - needBytes);
						knownUsedBytes = num;
						num7 = Sweep(limitOverride, ignoreProtectedFloor: true, null, knownUsedBytes).AfterBytes;
					}
					Say($"«{what}»: пол хранилища {Human(num4)} не влезает в лимит {Human(limitBytes)} (защищено {Human(num2)}), но на диске свободно {Human(num6)} - пускаем {Human(needBytes)}, занято {Human(num7)}, подметём после установки");
					return new QuotaReservation(Ok: true, needBytes, num7, limitBytes, num2, 0L, null);
				}
				long num8 = num - num5 + needBytes - limitBytes;
				string message = Loc.T("error.quotaNotEnoughRoom", ("what", what), ("need", HumanUi(num8)), ("used", HumanUi(num)), ("limit", HumanUi(limitBytes)), ("locked", HumanUi(num2)));
				Say($"ОТКАЗ «{what}»: нужно {Human(needBytes)}, занято {Human(num)}/{Human(limitBytes)}, удаляемого {Human(num3)}, защищено {Human(num2)}, не хватает {Human(num8)}");
				return new QuotaReservation(Ok: false, needBytes, num, limitBytes, num2, num8, message);
			}
			if (Busy)
			{
				Say($"«{what}»: нужно {Human(needBytes)}, занято {Human(num)}/{Human(limitBytes)}; " + "прибраться сейчас нельзя (идёт другая операция) - пускаем, уборка догонит после");
				return new QuotaReservation(Ok: true, needBytes, num, limitBytes, num2, 0L, null);
			}
			long? limitOverride2 = Math.Max(0L, limitBytes - needBytes);
			knownUsedBytes = num;
			QuotaSweepResult quotaSweepResult = Sweep(limitOverride2, ignoreProtectedFloor: true, null, knownUsedBytes);
			long afterBytes = quotaSweepResult.AfterBytes;
			Say($"«{what}»: под {Human(needBytes)} освободили {Human(quotaSweepResult.FreedBytes)}, стало {Human(afterBytes)} из {Human(limitBytes)}");
			if (afterBytes + needBytes <= limitBytes)
			{
				return new QuotaReservation(Ok: true, needBytes, afterBytes, limitBytes, num2, 0L, null);
			}
			if (Busy || SweepInProgress)
			{
				Say("«" + what + "»: уборку перебила соседняя операция - пускаем, догоним после");
				return new QuotaReservation(Ok: true, needBytes, afterBytes, limitBytes, num2, 0L, null);
			}
			long num9 = afterBytes + needBytes - limitBytes;
			return new QuotaReservation(Ok: false, needBytes, afterBytes, limitBytes, num2, num9, Loc.T("error.quotaSweepBlocked", ("what", what), ("need", HumanUi(num9))));
		}
		catch (Exception ex)
		{
			Say($"проверка места под «{what}» сорвалась ({ex.Message}) - пропускаем загрузку");
			return new QuotaReservation(Ok: true, needBytes, 0L, limitBytes, 0L, 0L, null);
		}
	}

	public static long EnsureRoom(long needBytes, string what)
	{
		try
		{
			if (Busy)
			{
				return 0L;
			}
			long limitBytes = AppDataRoot.LimitBytes;
			long num = AppDataRoot.TotalSizeBytes();
			if (num + Math.Max(0L, needBytes) <= limitBytes)
			{
				return 0L;
			}
			long? limitOverride = Math.Max(0L, limitBytes - Math.Max(0L, needBytes));
			long? knownUsedBytes = num;
			QuotaSweepResult quotaSweepResult = Sweep(limitOverride, ignoreProtectedFloor: true, null, knownUsedBytes);
			Say($"под «{what}» ({Human(needBytes)}) освободили {Human(quotaSweepResult.FreedBytes)}");
			return quotaSweepResult.FreedBytes;
		}
		catch (Exception ex)
		{
			Say("подготовка места под «" + what + "» сорвалась: " + ex.Message);
			return 0L;
		}
	}

	public static long ReclaimableBytes(TimeSpan? graceOverride = null)
	{
		long num = 0L;
		try
		{
			foreach (IReadOnlyList<Victim> item in EnumerateTiers(graceOverride))
			{
				foreach (Victim item2 in item)
				{
					num += item2.Bytes;
				}
			}
		}
		catch (Exception ex)
		{
			Say("подсчёт удаляемого сорвался: " + ex.Message);
		}
		return num;
	}

	public static void SweepInBackground(string reason)
	{
		Task.Run(() =>
		{
			try
			{
				QuotaSweepResult quotaSweepResult = Sweep();
				if (quotaSweepResult.FreedBytes > 0 || quotaSweepResult.StillOverLimit)
				{
					Say($"фоновая уборка ({reason}) [{quotaSweepResult.Reason}]: освобождено {Human(quotaSweepResult.FreedBytes)}, занято {Human(quotaSweepResult.AfterBytes)} из {Human(quotaSweepResult.LimitBytes)}");
				}
			}
			catch (Exception ex)
			{
				Say("фоновая уборка (" + reason + ") упала: " + ex.Message);
			}
		});
	}

	public static void Touch(string path)
	{
		try
		{
			DateTime utcNow = DateTime.UtcNow;
			if (Directory.Exists(path))
			{
				Directory.SetLastAccessTimeUtc(path, utcNow);
			}
			else if (File.Exists(path))
			{
				File.SetLastAccessTimeUtc(path, utcNow);
			}
		}
		catch
		{
		}
	}

	private static IEnumerable<IReadOnlyList<Victim>> EnumerateTiers(TimeSpan? grace = null)
	{
		TimeSpan g = grace ?? RecentGrace;
		yield return CollectWorkDirVictims(g);
		yield return CollectCacheVictims(Tier1CacheDirs, g);
		yield return CollectCacheVictims(Tier2CacheDirs, g);
		yield return CollectDeadBackupVictims(g);
	}

	private static IReadOnlyList<Victim> CollectWorkDirVictims(TimeSpan grace)
	{
		List<Victim> list = new List<Victim>();
		string workRoot = AppDataRoot.WorkRoot;
		if (!Directory.Exists(workRoot))
		{
			return list;
		}
		if (IsLinkDir(workRoot))
		{
			WarnLinkOnce(workRoot, "workdir");
			return list;
		}
		try
		{
			foreach (string item in Directory.EnumerateDirectories(workRoot))
			{
				string name = Path.GetFileName(item);
				if (ProtectedWorkDirs.Contains(name, StringComparer.OrdinalIgnoreCase) || !Tier0WorkPrefixes.Any((string p) => name.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
				{
					continue;
				}
				if (IsLinkDir(item))
				{
					list.Add(new Victim(item, IsDirectory: true, 0L, DateTime.MinValue, workRoot, IsLink: true));
					continue;
				}
				long num = TreeBytesNoFollow(item);
				if (num > 0)
				{
					DateTime dateTime = LastUseUtc(item, isDir: true);
					if (!TooFresh(dateTime, grace))
					{
						list.Add(new Victim(item, IsDirectory: true, num, dateTime, workRoot));
					}
				}
			}
		}
		catch (Exception)
		{
		}
		return list.OrderBy((Victim v) => v.LastUse).ToList();
	}

	private static IReadOnlyList<Victim> CollectCacheVictims(string[] subdirs, TimeSpan grace)
	{
		List<Victim> list = new List<Victim>();
		string cacheRoot = AppDataRoot.CacheRoot;
		if (IsLinkDir(cacheRoot))
		{
			WarnLinkOnce(cacheRoot, "cache");
			return list;
		}
		foreach (string path in subdirs)
		{
			string text = Path.Combine(cacheRoot, path);
			if (!Directory.Exists(text))
			{
				continue;
			}
			if (IsLinkDir(text))
			{
				WarnLinkOnce(text, "cache");
				continue;
			}
			try
			{
				foreach (string item in Directory.EnumerateFileSystemEntries(text))
				{
					if (item.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(item).StartsWith(".", StringComparison.Ordinal))
					{
						continue;
					}
					FileAttributes attributes;
					try
					{
						attributes = File.GetAttributes(item);
					}
					catch
					{
						continue;
					}
					bool flag = (attributes & FileAttributes.Directory) != 0;
					if (IsLinkEntry(item, attributes))
					{
						list.Add(new Victim(item, flag, 0L, DateTime.MinValue, cacheRoot, IsLink: true));
						continue;
					}
					long num = (flag ? TreeBytesNoFollow(item) : SafeLength(item));
					if (num > 0 || flag)
					{
						DateTime dateTime = LastUseUtc(item, flag);
						if (!TooFresh(dateTime, grace))
						{
							list.Add(new Victim(item, flag, num, dateTime, cacheRoot));
						}
					}
				}
			}
			catch (Exception)
			{
			}
		}
		return list.OrderBy((Victim v) => v.LastUse).ToList();
	}

	private static IReadOnlyList<Victim> CollectDeadBackupVictims(TimeSpan grace)
	{
		List<Victim> list = new List<Victim>();
		string backupRoot = AppDataRoot.BackupRoot;
		HashSet<string> hashSet = ReadManifestPaths(backupRoot);
		DateTime lastWriteTimeUtc;
		try
		{
			string path = Path.Combine(backupRoot, "manifest.json");
			if (!File.Exists(path))
			{
				return list;
			}
			lastWriteTimeUtc = File.GetLastWriteTimeUtc(path);
		}
		catch (Exception)
		{
			return list;
		}
		if (hashSet.Count == 0)
		{
			Say("манифест бэкапов не дал ни одного пути (битый?) - тир 3 пропускаем, чтобы не снести снимок игры");
			return list;
		}
		if (IsLinkDir(backupRoot))
		{
			WarnLinkOnce(backupRoot, "backup");
			return list;
		}
		string[] array = new string[2] { "clean", "snapshot" };
		foreach (string path2 in array)
		{
			string text = Path.Combine(backupRoot, path2);
			if (!Directory.Exists(text))
			{
				continue;
			}
			if (IsLinkDir(text))
			{
				WarnLinkOnce(text, "backup");
				continue;
			}
			try
			{
				foreach (string item in Directory.EnumerateFiles(text))
				{
					if (hashSet.Contains(Path.GetFullPath(item)) || item.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					FileAttributes attributes;
					try
					{
						attributes = File.GetAttributes(item);
					}
					catch
					{
						continue;
					}
					if (IsLinkEntry(item, attributes))
					{
						list.Add(new Victim(item, IsDirectory: false, 0L, DateTime.MinValue, backupRoot, IsLink: true));
						continue;
					}
					DateTime lastWriteTimeUtc2;
					try
					{
						lastWriteTimeUtc2 = File.GetLastWriteTimeUtc(item);
					}
					catch
					{
						continue;
					}
					if (lastWriteTimeUtc2 > lastWriteTimeUtc)
					{
						continue;
					}
					long num = SafeLength(item);
					if (num > 0)
					{
						DateTime dateTime = LastUseUtc(item, isDir: false);
						if (!TooFresh(dateTime, grace))
						{
							list.Add(new Victim(item, IsDirectory: false, num, dateTime, backupRoot));
						}
					}
				}
			}
			catch (Exception)
			{
			}
		}
		return list.OrderBy((Victim v) => v.LastUse).ToList();
	}

	public static long ProtectedBytes()
	{
		return ComputeProtectedBytes();
	}

	private static long ComputeProtectedBytes()
	{
		long num = 0L;
		try
		{
			string backupRoot = AppDataRoot.BackupRoot;
			foreach (string item in ReadManifestPaths(backupRoot))
			{
				num += SafeLength(item);
			}
			string[] protectedBackupDirs = ProtectedBackupDirs;
			foreach (string path in protectedBackupDirs)
			{
				num += AppDataRoot.DirectorySizeBytes(Path.Combine(backupRoot, path));
			}
			string cacheRoot = AppDataRoot.CacheRoot;
			protectedBackupDirs = ProtectedCacheDirs;
			foreach (string path2 in protectedBackupDirs)
			{
				num += AppDataRoot.DirectorySizeBytes(Path.Combine(cacheRoot, path2));
			}
			string workRoot = AppDataRoot.WorkRoot;
			protectedBackupDirs = ProtectedWorkDirs;
			foreach (string path3 in protectedBackupDirs)
			{
				num += AppDataRoot.DirectorySizeBytes(Path.Combine(workRoot, path3));
			}
		}
		catch (Exception)
		{
		}
		return num;
	}

	public static IReadOnlyList<QuotaHolder> ProtectedHolders()
	{
		List<QuotaHolder> list = new List<QuotaHolder>();
		try
		{
			string backupRoot = AppDataRoot.BackupRoot;
			string cacheRoot = AppDataRoot.CacheRoot;
			string workRoot = AppDataRoot.WorkRoot;
			long num = 0L;
			foreach (string item in ReadManifestPaths(backupRoot))
			{
				num += SafeLength(item);
			}
			long num2 = AppDataRoot.DirectorySizeBytes(Path.Combine(backupRoot, "sounds"));
			long num3 = AppDataRoot.DirectorySizeBytes(Path.Combine(backupRoot, "restore_points"));
			long num4 = AppDataRoot.DirectorySizeBytes(Path.Combine(backupRoot, "stock_quarantine"));
			long num5 = 0L;
			string[] protectedBackupDirs = ProtectedBackupDirs;
			foreach (string text in protectedBackupDirs)
			{
				if (!string.Equals(text, "sounds", StringComparison.OrdinalIgnoreCase) && !string.Equals(text, "restore_points", StringComparison.OrdinalIgnoreCase) && !string.Equals(text, "stock_quarantine", StringComparison.OrdinalIgnoreCase))
				{
					num5 += AppDataRoot.DirectorySizeBytes(Path.Combine(backupRoot, text));
				}
			}
			protectedBackupDirs = new string[4] { "notracer", "rukzak", "pergun_tracer", "pergun_core" };
			foreach (string path in protectedBackupDirs)
			{
				num5 += AppDataRoot.DirectorySizeBytes(Path.Combine(cacheRoot, path));
			}
			long num6 = AppDataRoot.DirectorySizeBytes(Path.Combine(cacheRoot, "gunsmith")) + AppDataRoot.DirectorySizeBytes(Path.Combine(cacheRoot, "gunskins"));
			long num7 = 0L;
			protectedBackupDirs = ProtectedWorkDirs;
			foreach (string path2 in protectedBackupDirs)
			{
				num7 += AppDataRoot.DirectorySizeBytes(Path.Combine(workRoot, path2));
			}
			if (num2 > 0)
			{
				list.Add(new QuotaHolder(Loc.T("misc.quotaHolderSoundOriginals"), num2));
			}
			if (num > 0)
			{
				list.Add(new QuotaHolder(Loc.T("misc.quotaHolderBackups"), num));
			}
			if (num7 > 0)
			{
				list.Add(new QuotaHolder(Loc.T("misc.quotaHolderGunpacks"), num7));
			}
			if (num6 > 0)
			{
				list.Add(new QuotaHolder(Loc.T("misc.quotaHolderGunsmith"), num6));
			}
			if (num5 > 0)
			{
				list.Add(new QuotaHolder(Loc.T("misc.quotaHolderTweakOriginals"), num5));
			}
			if (num3 > 0)
			{
				list.Add(new QuotaHolder(Loc.T("misc.quotaHolderRestorePoints"), num3));
			}
			if (num4 > 0)
			{
				list.Add(new QuotaHolder(Loc.T("misc.quotaHolderQuarantine"), num4));
			}
		}
		catch (Exception ex)
		{
			Say("разбор защищённого сорвался: " + ex.Message);
		}
		return list.OrderByDescending((QuotaHolder h) => h.Bytes).ToList();
	}

	private static long ManagedAreaBytes()
	{
		long num = 0L;
		try
		{
			string cacheRoot = AppDataRoot.CacheRoot;
			string[] tier1CacheDirs = Tier1CacheDirs;
			foreach (string path in tier1CacheDirs)
			{
				num += AppDataRoot.DirectorySizeBytes(Path.Combine(cacheRoot, path));
			}
			tier1CacheDirs = Tier2CacheDirs;
			foreach (string path2 in tier1CacheDirs)
			{
				num += AppDataRoot.DirectorySizeBytes(Path.Combine(cacheRoot, path2));
			}
			string workRoot = AppDataRoot.WorkRoot;
			if (Directory.Exists(workRoot))
			{
				foreach (string item in Directory.EnumerateDirectories(workRoot))
				{
					string name = Path.GetFileName(item);
					if (!ProtectedWorkDirs.Contains(name, StringComparer.OrdinalIgnoreCase) && Tier0WorkPrefixes.Any((string p) => name.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
					{
						num += AppDataRoot.DirectorySizeBytes(item);
					}
				}
			}
			string backupRoot = AppDataRoot.BackupRoot;
			HashSet<string> hashSet = ReadManifestPaths(backupRoot);
			tier1CacheDirs = new string[2] { "clean", "snapshot" };
			foreach (string path3 in tier1CacheDirs)
			{
				string path4 = Path.Combine(backupRoot, path3);
				if (!Directory.Exists(path4))
				{
					continue;
				}
				foreach (string item2 in Directory.EnumerateFiles(path4))
				{
					if (!hashSet.Contains(Path.GetFullPath(item2)))
					{
						num += SafeLength(item2);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Say("подсчёт площади уборки сорвался: " + ex.Message);
		}
		return num;
	}

	public static long OtherBytes(long? totalBytes = null)
	{
		try
		{
			long num = (totalBytes ?? AppDataRoot.TotalSizeBytes()) - ComputeProtectedBytes() - ManagedAreaBytes();
			return (num > 0) ? num : 0;
		}
		catch (Exception ex)
		{
			Say("подсчёт прочего сорвался: " + ex.Message);
			return 0L;
		}
	}

	private static HashSet<string> ReadManifestPaths(string backupRoot)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			string path = Path.Combine(backupRoot, "manifest.json");
			if (!File.Exists(path))
			{
				return hashSet;
			}
			using FileStream utf8Json = File.OpenRead(path);
			using JsonDocument jsonDocument = JsonDocument.Parse(utf8Json);
			if (!jsonDocument.RootElement.TryGetProperty("files", out var value))
			{
				return hashSet;
			}
			string[] array = new string[4] { "cleanUpdate", "cleanDlc", "snapshotUpdate", "snapshotDlc" };
			foreach (string propertyName in array)
			{
				if (!value.TryGetProperty(propertyName, out var value2) || value2.ValueKind != JsonValueKind.Object || !value2.TryGetProperty("path", out var value3) || value3.ValueKind != JsonValueKind.String)
				{
					continue;
				}
				string text = value3.GetString();
				if (text != null && text.Length > 0)
				{
					try
					{
						hashSet.Add(Path.GetFullPath(Path.Combine(backupRoot, text)));
					}
					catch
					{
					}
				}
			}
		}
		catch (Exception)
		{
		}
		return hashSet;
	}

	private static long SafeLength(string file)
	{
		try
		{
			return new FileInfo(file).Length;
		}
		catch
		{
			return 0L;
		}
	}

	private static bool TooFresh(DateTime lastUseUtc, TimeSpan grace)
	{
		if (grace <= TimeSpan.Zero)
		{
			return false;
		}
		try
		{
			return DateTime.UtcNow - lastUseUtc < grace;
		}
		catch
		{
			return false;
		}
	}

	private static DateTime LastUseUtc(string path, bool isDir)
	{
		try
		{
			DateTime dateTime = (isDir ? Directory.GetLastAccessTimeUtc(path) : File.GetLastAccessTimeUtc(path));
			DateTime dateTime2 = (isDir ? Directory.GetLastWriteTimeUtc(path) : File.GetLastWriteTimeUtc(path));
			return (dateTime > dateTime2) ? dateTime : dateTime2;
		}
		catch
		{
			return DateTime.MinValue;
		}
	}

	private static bool TryDelete(Victim v)
	{
		try
		{
			bool flag = IsLinkPath(v.Path);
			if (v.IsLink && !flag)
			{
				return false;
			}
			string error;
			if (flag)
			{
				if (!DeleteTreeNoFollow(v.Path, v.Root, Say, out error))
				{
					throw new IOException(error ?? "ссылка не удалилась");
				}
				return true;
			}
			string error2;
			if (v.IsDirectory)
			{
				string path = Path.Combine(v.Path, "manifest.json");
				if (File.Exists(path))
				{
					DeleteTreeNoFollow(path, v.Root, Say, out error2);
				}
				if (!DeleteTreeNoFollow(v.Path, v.Root, Say, out error))
				{
					throw new IOException(error ?? "папка удалилась не целиком");
				}
			}
			else
			{
				if (!DeleteTreeNoFollow(v.Path, v.Root, Say, out error))
				{
					throw new IOException(error ?? "файл не удалился");
				}
				string path2 = v.Path + ".meta";
				if (File.Exists(path2))
				{
					DeleteTreeNoFollow(path2, v.Root, Say, out error2);
				}
			}
			return true;
		}
		catch (Exception ex)
		{
			Say($"удалить {Path.GetFileName(v.Path)} ({Human(v.Bytes)}) не вышло: {ex.Message}");
			return false;
		}
	}

	private static void WarnLinkOnce(string path, string what)
	{
		lock (_linkWarned)
		{
			if (!_linkWarned.Add(path))
			{
				return;
			}
		}
		Say(what + ": «" + path + "» - ссылка (junction/symlink), уборка в неё не заходит");
	}

	private static bool IsLinkDir(string dir)
	{
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(dir);
			if (!directoryInfo.Exists || (directoryInfo.Attributes & FileAttributes.ReparsePoint) == 0)
			{
				return false;
			}
			return directoryInfo.LinkTarget != null;
		}
		catch
		{
			return true;
		}
	}

	private static bool IsLinkEntry(string path, FileAttributes attrs)
	{
		if ((attrs & FileAttributes.ReparsePoint) == 0)
		{
			return false;
		}
		try
		{
			return (((attrs & FileAttributes.Directory) != 0) ? ((FileSystemInfo)new DirectoryInfo(path)) : ((FileSystemInfo)new FileInfo(path))).LinkTarget != null;
		}
		catch
		{
			return true;
		}
	}

	private static bool IsLinkPath(string path)
	{
		try
		{
			return IsLinkEntry(path, File.GetAttributes(path));
		}
		catch (FileNotFoundException)
		{
			return false;
		}
		catch (DirectoryNotFoundException)
		{
			return false;
		}
		catch
		{
			return true;
		}
	}

	private static long TreeBytesNoFollow(string dir)
	{
		long num = 0L;
		try
		{
			EnumerationOptions enumerationOptions = new EnumerationOptions
			{
				RecurseSubdirectories = true,
				AttributesToSkip = FileAttributes.ReparsePoint,
				IgnoreInaccessible = true,
				ReturnSpecialDirectories = false
			};
			foreach (FileInfo item in new DirectoryInfo(dir).EnumerateFiles("*", enumerationOptions))
			{
				try
				{
					num += item.Length;
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
		return num;
	}

	public static bool DeleteTreeNoFollow(string path, string root, Action<string>? log = null)
	{
		string error;
		return DeleteTreeNoFollow(path, root, log, out error);
	}

	public static bool DeleteTreeNoFollow(string path, string root, Action<string>? log, out string? error)
	{
		error = null;
		string text;
		string text2;
		try
		{
			text = TrimSep(Path.GetFullPath(path));
			text2 = TrimSep(Path.GetFullPath(root));
		}
		catch (Exception ex)
		{
			error = "путь не разобран: " + ex.Message;
			log?.Invoke("удалить " + path + ": " + error);
			return false;
		}
		string text3 = (text2.EndsWith(Path.DirectorySeparatorChar) ? text2 : (text2 + Path.DirectorySeparatorChar));
		if (!text.StartsWith(text3, StringComparison.OrdinalIgnoreCase) || text.Length <= text3.Length)
		{
			error = "путь не внутри " + text2;
			log?.Invoke($"удалить {text}: {error} - не трогаю");
			return false;
		}
		if (!Directory.Exists(text2))
		{
			if (!File.Exists(text))
			{
				return !Directory.Exists(text);
			}
			return false;
		}
		int error2;
		using SafeFileHandle safeFileHandle = OpenDirHandle(text2, out error2);
		if (safeFileHandle == null)
		{
			error = $"папка {text2} не открылась (win32 {error2})";
			log?.Invoke("удалить " + text + ": " + error);
			return false;
		}
		string text4 = FinalPath(safeFileHandle);
		if (text4 == null)
		{
			error = "реальный путь " + text2 + " не получен";
			log?.Invoke("удалить " + text + ": " + error);
			return false;
		}
		NoFollowContext noFollowContext = new NoFollowContext(text2, text4, log);
		string directoryName = Path.GetDirectoryName(text);
		SafeFileHandle safeFileHandle2 = null;
		try
		{
			if (directoryName != null && !string.Equals(TrimSep(directoryName), text2, StringComparison.OrdinalIgnoreCase))
			{
				if (!Directory.Exists(directoryName))
				{
					return true;
				}
				safeFileHandle2 = PinUnderRoot(directoryName, noFollowContext, out string why);
				if (safeFileHandle2 == null)
				{
					error = why;
					log?.Invoke($"удалить {text}: в {directoryName} не захожу ({why})");
					return false;
				}
			}
			bool flag = DeleteEntryNoFollow(text, noFollowContext, 0);
			if (!flag)
			{
				error = noFollowContext.FirstError ?? "удалилось не всё";
			}
			return flag;
		}
		finally
		{
			safeFileHandle2?.Dispose();
		}
	}

	private static bool DeleteEntryNoFollow(string path, NoFollowContext nf, int depth)
	{
		try
		{
			FileAttributes attributes;
			try
			{
				attributes = File.GetAttributes(path);
			}
			catch (FileNotFoundException)
			{
				return true;
			}
			catch (DirectoryNotFoundException)
			{
				return true;
			}
			bool flag = (attributes & FileAttributes.Directory) != 0;
			if (IsLinkEntry(path, attributes))
			{
				if (flag)
				{
					Directory.Delete(path, recursive: false);
				}
				else
				{
					File.Delete(path);
				}
				nf.Log?.Invoke("«" + path + "» - ссылка (junction/symlink): удалена только ссылка, внутрь не заходил");
				return true;
			}
			if (!flag)
			{
				if ((attributes & FileAttributes.ReadOnly) != 0)
				{
					File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
				}
				File.Delete(path);
				return true;
			}
			if (depth > 64)
			{
				nf.Fail(path + ": слишком глубокое дерево");
				nf.Log?.Invoke("«" + path + "»: слишком глубокое дерево - не удаляю");
				return false;
			}
			bool flag2 = true;
			string why;
			using (SafeFileHandle safeFileHandle = PinUnderRoot(path, nf, out why))
			{
				if (safeFileHandle == null)
				{
					nf.Fail(path + ": " + why);
					nf.Log?.Invoke($"«{path}»: внутрь не захожу ({why})");
					return false;
				}
				EnumerationOptions enumerationOptions = new EnumerationOptions
				{
					RecurseSubdirectories = false,
					AttributesToSkip = FileAttributes.None,
					IgnoreInaccessible = false,
					ReturnSpecialDirectories = false
				};
				foreach (string item in Directory.EnumerateFileSystemEntries(path, "*", enumerationOptions).ToList())
				{
					flag2 &= DeleteEntryNoFollow(item, nf, depth + 1);
				}
			}
			if (!flag2)
			{
				return false;
			}
			try
			{
				FileAttributes attributes2 = File.GetAttributes(path);
				if ((attributes2 & FileAttributes.ReparsePoint) == 0 && (attributes2 & FileAttributes.ReadOnly) != 0)
				{
					File.SetAttributes(path, attributes2 & ~FileAttributes.ReadOnly);
				}
			}
			catch
			{
			}
			Directory.Delete(path, recursive: false);
			return true;
		}
		catch (FileNotFoundException)
		{
			return true;
		}
		catch (DirectoryNotFoundException)
		{
			return true;
		}
		catch (Exception ex5)
		{
			nf.Fail(ex5.Message);
			return false;
		}
	}

	private static SafeFileHandle? PinUnderRoot(string dir, NoFollowContext nf, out string why)
	{
		why = "";
		string text = TrimSep(dir);
		string text2 = (nf.RootFull.EndsWith(Path.DirectorySeparatorChar) ? nf.RootFull : (nf.RootFull + Path.DirectorySeparatorChar));
		if (!text.StartsWith(text2, StringComparison.OrdinalIgnoreCase))
		{
			why = "вне корня удаления";
			return null;
		}
		string b = TrimSep(Path.Join(nf.RootReal, text.Substring(text2.Length)));
		SafeFileHandle safeFileHandle = OpenDirHandle(text, out var error);
		if (safeFileHandle == null)
		{
			why = $"не открылась (win32 {error})";
			return null;
		}
		string text3 = FinalPath(safeFileHandle);
		if (text3 == null)
		{
			why = "реальный путь не получен";
			safeFileHandle.Dispose();
			return null;
		}
		if (!string.Equals(text3, b, StringComparison.OrdinalIgnoreCase))
		{
			why = "путь ведёт через ссылку: " + text + " -> " + text3;
			safeFileHandle.Dispose();
			return null;
		}
		return safeFileHandle;
	}

	private static string TrimSep(string p)
	{
		string text = p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
		if (text.Length != 2 || text[1] != ':')
		{
			return text;
		}
		return text + Path.DirectorySeparatorChar;
	}

	private static SafeFileHandle? OpenDirHandle(string dir, out int error)
	{
		string text = dir;
		if (text.Length >= 240 && !text.StartsWith("\\\\?\\", StringComparison.Ordinal))
		{
			text = (text.StartsWith("\\\\", StringComparison.Ordinal) ? ("\\\\?\\UNC\\" + text.Substring(2)) : ("\\\\?\\" + text));
		}
		SafeFileHandle safeFileHandle = CreateFileW(text, 129u, FileShare.ReadWrite, IntPtr.Zero, FileMode.Open, 33554432u, IntPtr.Zero);
		if (safeFileHandle.IsInvalid)
		{
			error = Marshal.GetLastWin32Error();
			safeFileHandle.Dispose();
			return null;
		}
		error = 0;
		return safeFileHandle;
	}

	private static string? FinalPath(SafeFileHandle h)
	{
		char[] array = new char[1024];
		uint finalPathNameByHandleW = GetFinalPathNameByHandleW(h, array, (uint)array.Length, 0u);
		if (finalPathNameByHandleW == 0)
		{
			return null;
		}
		if (finalPathNameByHandleW >= array.Length)
		{
			array = new char[finalPathNameByHandleW + 1];
			finalPathNameByHandleW = GetFinalPathNameByHandleW(h, array, (uint)array.Length, 0u);
			if (finalPathNameByHandleW == 0 || finalPathNameByHandleW >= array.Length)
			{
				return null;
			}
		}
		string text = new string(array, 0, (int)finalPathNameByHandleW);
		if (text.StartsWith("\\\\?\\UNC\\", StringComparison.OrdinalIgnoreCase))
		{
			text = "\\\\" + text.Substring(8);
		}
		else if (text.StartsWith("\\\\?\\", StringComparison.Ordinal))
		{
			text = text.Substring(4);
		}
		return TrimSep(text);
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFileW(string lpFileName, uint dwDesiredAccess, FileShare dwShareMode, nint lpSecurityAttributes, FileMode dwCreationDisposition, uint dwFlagsAndAttributes, nint hTemplateFile);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern uint GetFinalPathNameByHandleW(SafeFileHandle hFile, [Out] char[] lpszFilePath, uint cchFilePath, uint dwFlags);
}
