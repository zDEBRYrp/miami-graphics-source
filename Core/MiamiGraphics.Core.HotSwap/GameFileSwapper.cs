using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.System;
using MiamiGraphics.Core.System.Disk;

namespace MiamiGraphics.Core.HotSwap;

public static class GameFileSwapper
{
	public enum UnboundImage
	{
		None,
		Image,
		StaleSet
	}

	public enum BrokenPlan
	{
		Freeze,
		RestoreStock,
		LeaveAlone,
		Refuse
	}

	public enum PairGap
	{
		None,
		Update2Missing,
		UpdateMissing
	}

	public enum SfxStockPlan
	{
		Keep,
		Adopt,
		ModInGame,
		GameBroken
	}

	internal enum SfxSettle
	{
		Kept,
		Adopted,
		StockRejected
	}

	private static string? _lastChangeLogged;

	private static readonly TimeSpan ArmLockWait = TimeSpan.FromSeconds(3.0);

	private static readonly TimeSpan DisarmLockWait = TimeSpan.FromSeconds(10.0);

	private static readonly TimeSpan FreezeLockWait = TimeSpan.FromSeconds(60.0);

	private static string? _lastDisarmBlocked;

	internal static TimeSpan FullScanBudget { get; set; } = TimeSpan.FromSeconds(120.0);

	public static List<string> ReadSet(string gtaRoot)
	{
		return ReadSetAt(HotSwapPaths.SetPath(gtaRoot));
	}

	private static List<string> ReadSetAt(string p)
	{
		for (int i = 0; i < 4; i++)
		{
			try
			{
				if (!File.Exists(p))
				{
					return new List<string>();
				}
				using FileStream stream = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
				using StreamReader streamReader = new StreamReader(stream);
				return JsonSerializer.Deserialize<List<string>>(streamReader.ReadToEnd()) ?? new List<string>();
			}
			catch (IOException) when (i < 3)
			{
				Thread.Sleep(100);
			}
			catch
			{
				break;
			}
		}
		return new List<string>();
	}

	internal static void ClearSet(string gtaRoot, string area)
	{
		ClearSetAt(HotSwapPaths.SetPath(gtaRoot), area);
	}

	private static void ClearSetAt(string setPath, string area)
	{
		try
		{
			if (File.Exists(setPath))
			{
				File.Delete(setPath);
			}
		}
		catch (Exception ex)
		{
			try
			{
				File.WriteAllText(setPath, "[]");
				HotSwapLog.Write(area, "swapset.json не удалился (" + ex.Message + ") - записал пустой набор");
			}
			catch (Exception ex2)
			{
				HotSwapLog.Write(area, $"swapset.json не удалился ({ex.Message}) и не перезаписался ({ex2.Message})");
			}
		}
	}

	internal static UnboundImage ClassifyUnbound(string imageRoot)
	{
		List<string> list = ReadSetAt(Path.Combine(imageRoot, "swapset.json"));
		if (list.Count == 0)
		{
			return UnboundImage.None;
		}
		if (!list.Any((string rel) => File.Exists(Path.Combine(imageRoot, "modded", rel)) || File.Exists(Path.Combine(imageRoot, "clean", rel))))
		{
			return UnboundImage.StaleSet;
		}
		return UnboundImage.Image;
	}

	public static UnboundImage ReconcileUnboundImage(string gtaRoot, HotSwapMethod method, string? storeRoot)
	{
		if (HotSwapStore.IsBound(gtaRoot))
		{
			return UnboundImage.None;
		}
		string text = HotSwapPaths.ImageRoot(gtaRoot, method, storeRoot);
		UnboundImage unboundImage = ClassifyUnbound(text);
		switch (unboundImage)
		{
		case UnboundImage.Image:
			HotSwapStore.Bind(gtaRoot, method, storeRoot);
			HotSwapLog.Write("store", $"образ без привязки ({text}) - копии на месте, привязка дописана: способ {(int)method}");
			break;
		case UnboundImage.StaleSet:
			ClearSetAt(Path.Combine(text, "swapset.json"), "store");
			HotSwapLog.Write("store", "набор без привязки и без копий (" + text + ") - хвост разобранного образа, набор убран");
			break;
		}
		return unboundImage;
	}

	public static bool FilesIdentical(string a, string b)
	{
		using FileStream fileStream = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1048576, FileOptions.SequentialScan);
		using FileStream fileStream2 = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1048576, FileOptions.SequentialScan);
		if (fileStream.Length != fileStream2.Length)
		{
			return false;
		}
		byte[] array = new byte[1048576];
		byte[] array2 = new byte[1048576];
		int num;
		int num2;
		do
		{
			num = ReadFull(fileStream, array);
			num2 = ReadFull(fileStream2, array2);
			if (num != num2)
			{
				return false;
			}
			if (num == 0)
			{
				return true;
			}
		}
		while (array.AsSpan(0, num).SequenceEqual(array2.AsSpan(0, num2)));
		return false;
	}

	private static int ReadFull(Stream s, byte[] buf)
	{
		int i;
		int num;
		for (i = 0; i < buf.Length; i += num)
		{
			num = s.Read(buf, i, buf.Length - i);
			if (num <= 0)
			{
				break;
			}
		}
		return i;
	}

	private static void WriteSet(string gtaRoot, List<string> set)
	{
		FileSwap.WriteAllTextAtomic(HotSwapPaths.SetPath(gtaRoot), JsonSerializer.Serialize(set));
	}

	private static string BaselinePath(string gtaRoot)
	{
		return Path.Combine(HotSwapPaths.ImageRoot(gtaRoot), "baseline.json");
	}

	private static void WriteBaseline(string gtaRoot, List<string> set)
	{
		try
		{
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (string item in set)
			{
				string path = HotSwapPaths.GamePath(gtaRoot, item);
				dictionary[item] = HotSwapFileOps.Stamp(path) + "|" + HotSwapFileOps.ContentSig(path);
			}
			File.WriteAllText(BaselinePath(gtaRoot), JsonSerializer.Serialize(dictionary));
		}
		catch
		{
		}
	}

	private static Dictionary<string, string> ReadBaseline(string gtaRoot)
	{
		try
		{
			string path = BaselinePath(gtaRoot);
			if (File.Exists(path))
			{
				return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			}
		}
		catch
		{
		}
		return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
	}

	private static string ArmedStampPath(string gtaRoot)
	{
		return Path.Combine(HotSwapPaths.ImageRoot(gtaRoot), "armed.json");
	}

	private static Dictionary<string, string> ReadArmedStamps(string gtaRoot)
	{
		try
		{
			string path = ArmedStampPath(gtaRoot);
			if (File.Exists(path))
			{
				return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			}
		}
		catch
		{
		}
		return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
	}

	private static void WriteArmedStamps(string gtaRoot, Dictionary<string, string> map)
	{
		try
		{
			string path = ArmedStampPath(gtaRoot);
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllText(path, JsonSerializer.Serialize(map));
		}
		catch
		{
		}
	}

	private static void DropArmedStamps(string gtaRoot)
	{
		try
		{
			File.Delete(ArmedStampPath(gtaRoot));
		}
		catch
		{
		}
	}

	public static bool DetectRepairWhileArmed(string gtaRoot, out string? rel)
	{
		rel = null;
		Dictionary<string, string> dictionary = ReadArmedStamps(gtaRoot);
		if (dictionary.Count == 0)
		{
			return false;
		}
		foreach (KeyValuePair<string, string> item in dictionary)
		{
			string text = HotSwapFileOps.Stamp(HotSwapPaths.GamePath(gtaRoot, item.Key));
			if (!string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(item.Value) && !string.Equals(text, item.Value, StringComparison.Ordinal))
			{
				rel = item.Key;
				RockstarRepairWatch.Mark(gtaRoot, item.Key, item.Value, text, RockstarRepairWatch.Probe(gtaRoot).Describe());
				return true;
			}
		}
		return false;
	}

	public static string? StaleReason(string gtaRoot)
	{
		string file;
		return StaleReason(gtaRoot, out file);
	}

	public static string? StaleReason(string gtaRoot, out string? file)
	{
		file = null;
		if (ReadSet(gtaRoot).Count == 0)
		{
			return null;
		}
		RockstarRepairWatch.RepairMark repairMark = RockstarRepairWatch.Read(gtaRoot);
		if (repairMark != null)
		{
			file = repairMark.Rel ?? "update\\update.rpf";
			return Loc.T("error.hotSwapRepairedDuringSession", ("file", file));
		}
		if (GameChangedSinceFreeze(gtaRoot, out string rel))
		{
			file = rel;
			return Loc.T("error.hotSwapGameUpdated", ("file", rel));
		}
		return null;
	}

	public static bool GameChangedSinceFreeze(string gtaRoot, out string? rel)
	{
		rel = null;
		Dictionary<string, string> dictionary = ReadBaseline(gtaRoot);
		if (dictionary.Count == 0)
		{
			return false;
		}
		HotSwapPhase phase = HotSwapJournal.Read(gtaRoot).Phase;
		if ((phase == HotSwapPhase.Arming || (uint)(phase - 3) <= 1u) ? true : false)
		{
			return false;
		}
		bool flag = false;
		ISwapEngine swapEngine = SwapEngines.ForActive(gtaRoot);
		foreach (KeyValuePair<string, string> item in dictionary)
		{
			if (swapEngine.IsArmed(gtaRoot, item.Key) || HotSwapPaths.IsSfx(item.Key))
			{
				continue;
			}
			int num = item.Value.IndexOf('|');
			string text = ((num < 0) ? item.Value : item.Value.Substring(0, num));
			string text2 = ((num < 0) ? "" : item.Value.Substring(num + 1));
			string path = HotSwapPaths.GamePath(gtaRoot, item.Key);
			string text3 = HotSwapFileOps.Stamp(path);
			if (string.IsNullOrEmpty(text3) || string.IsNullOrEmpty(text) || string.Equals(text3, text, StringComparison.Ordinal))
			{
				continue;
			}
			string text4 = HotSwapFileOps.ContentSig(path);
			if (text2.Length > 0 && text4.Length > 0 && string.Equals(text2, text4, StringComparison.Ordinal))
			{
				dictionary[item.Key] = text3 + "|" + text4;
				flag = true;
				string text5 = item.Key + "|touch|" + text4;
				if (!string.Equals(text5, _lastChangeLogged, StringComparison.Ordinal))
				{
					_lastChangeLogged = text5;
					HotSwapLog.Write("baseline", item.Key + ": время записи изменилось, содержимое то же (" + text4 + ") - это переписывание на месте, а не обновление игры; образ годен");
				}
				continue;
			}
			if ((text4.Length == 0 || text2.Length == 0) && string.Equals(LenOf(text3), LenOf(text), StringComparison.Ordinal))
			{
				if (text4.Length > 0)
				{
					dictionary[item.Key] = text3 + "|" + text4;
					flag = true;
				}
				string text6 = item.Key + "|locked|" + text3;
				if (!string.Equals(text6, _lastChangeLogged, StringComparison.Ordinal))
				{
					_lastChangeLogged = text6;
					HotSwapLog.Write("baseline", item.Key + ": время записи изменилось, " + ((text4.Length == 0) ? "содержимое сейчас не прочитать (файл занят)" : "старой подписи нет (образ от прежней сборки)") + ", длина прежняя - считаю образ годным до следующей проверки");
				}
				continue;
			}
			rel = item.Key;
			string text7 = $"{item.Key}|{item.Value}|{text3}";
			if (!string.Equals(text7, _lastChangeLogged, StringComparison.Ordinal))
			{
				_lastChangeLogged = text7;
				HotSwapLog.Write("baseline", $"игра обновилась под замороженным режимом: {item.Key}: было {text} / {((text2.Length > 0) ? text2 : "подписи нет")}, стало {text3} / {((text4.Length > 0) ? text4 : "подпись не снялась")}");
			}
			return true;
		}
		if (flag)
		{
			try
			{
				File.WriteAllText(BaselinePath(gtaRoot), JsonSerializer.Serialize(dictionary));
			}
			catch
			{
			}
		}
		return false;
		static string LenOf(string stamp)
		{
			int num2 = stamp.IndexOf('-');
			if (num2 >= 0)
			{
				return stamp.Substring(0, num2);
			}
			return stamp;
		}
	}

	public static bool Arm(string gtaRoot, int? gamePid, out string? error)
	{
		return Arm(gtaRoot, gamePid, HotSwapStore.ActiveMethod(gtaRoot), out error);
	}

	public static bool Arm(string gtaRoot, int? gamePid, HotSwapMethod method, out string? error)
	{
		using HotSwapTransitionLock hotSwapTransitionLock = HotSwapTransitionLock.TryEnter(gtaRoot, ArmLockWait);
		if (hotSwapTransitionLock == null)
		{
			return Busy("arm", out error);
		}
		return ArmUnlocked(gtaRoot, gamePid, method, out error);
	}

	internal static bool Busy(string scope, out string? error)
	{
		error = Loc.T("error.hotSwapBusy");
		HotSwapLog.Write(scope, "отказ: идёт другой переход режима (замок занят другим процессом или потоком)");
		return false;
	}

	private static bool ArmUnlocked(string gtaRoot, int? gamePid, HotSwapMethod method, out string? error)
	{
		error = null;
		List<string> list = ReadSet(gtaRoot);
		HotSwapLog.Write("arm", $"старт: способ {(int)method} ({HotSwapPlan.For(method).Title}), pid игры {gamePid?.ToString() ?? "нет"}, файлов в наборе {list.Count}");
		if (list.Count == 0)
		{
			error = Loc.T("error.hotSwapImageMissing");
			HotSwapLog.Write("arm", "отказ: набор пуст (swapset.json не найден или пустой) - образ не собран");
			return false;
		}
		if (list.Any(HotSwapPaths.IsSfx))
		{
			SettleRewrittenSfx(gtaRoot, (string _) => true, out List<string> released);
			if (released.Count > 0)
			{
				list = ReadSet(gtaRoot);
				if (list.Count == 0)
				{
					HotSwapLog.Write("arm", "все файлы набора вернулись в игру насовсем - подставлять нечего");
					return true;
				}
			}
		}
		string text = StaleReason(gtaRoot);
		if (text != null)
		{
			error = text + " " + Loc.T("error.hotSwapRebuildHint");
			HotSwapLog.Write("arm", "отказ: образ протух - " + text);
			return false;
		}
		RockstarRepairWatch.Snapshot snapshot = RockstarRepairWatch.Probe(gtaRoot);
		HotSwapLog.Write("arm", "окружение Rockstar: " + snapshot.Describe());
		if (snapshot.LauncherAlive && !HotSwapPlan.For(method).KillGameBeforeReturn && !GameProcessWatcher.IsRockstarVersion(gtaRoot))
		{
			HotSwapLog.Write("arm", "ВНИМАНИЕ: Rockstar Games Launcher запущен во время подмены. Он сверяет файлы игры с манифестом и может заказать перекачку update.rpf.");
		}
		if (snapshot.RepairInProgress)
		{
			error = Loc.T("error.hotSwapRepairInProgress");
			HotSwapLog.Write("arm", "отказ: рядом с файлами игры свежие временные файлы лаунчера - подставлять моды под идущую докачку нельзя");
			return false;
		}
		try
		{
			ISwapEngine swapEngine = SwapEngines.For(method);
			Stopwatch stopwatch = Stopwatch.StartNew();
			HotSwapJournal.Write(gtaRoot, HotSwapPhase.Arming, gamePid);
			Dictionary<string, string> dictionary = ReadArmedStamps(gtaRoot);
			Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (string item in HotSwapPaths.TowardMods(list))
			{
				if (!swapEngine.CanArm(gtaRoot, item))
				{
					HotSwapLog.Write("arm", item + ": пропуск, CanArm=false (" + swapEngine.Describe(gtaRoot, item) + ")");
					if (swapEngine.IsArmed(gtaRoot, item))
					{
						string value = ((dictionary.TryGetValue(item, out var value2) && !string.IsNullOrEmpty(value2)) ? value2 : HotSwapFileOps.Stamp(HotSwapPaths.GamePath(gtaRoot, item)));
						if (!string.IsNullOrEmpty(value))
						{
							dictionary2[item] = value;
						}
					}
				}
				else
				{
					Stopwatch stopwatch2 = Stopwatch.StartNew();
					swapEngine.ArmOne(gtaRoot, item);
					dictionary2[item] = HotSwapFileOps.Stamp(HotSwapPaths.GamePath(gtaRoot, item));
					HotSwapLog.Write("arm", $"{item}: моды подставлены за {stopwatch2.ElapsedMilliseconds} мс");
				}
			}
			WriteArmedStamps(gtaRoot, dictionary2);
			HotSwapJournal.Write(gtaRoot, HotSwapPhase.Armed, gamePid);
			HotSwapLog.Write("arm", $"готово за {stopwatch.ElapsedMilliseconds} мс");
			return true;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			HotSwapLog.Write("arm", "ошибка подстановки", ex);
			return false;
		}
	}

	public static bool Disarm(string gtaRoot, out string? error)
	{
		return Disarm(gtaRoot, HotSwapStore.ActiveMethod(gtaRoot), out error);
	}

	public static bool Disarm(string gtaRoot, HotSwapMethod method, out string? error)
	{
		using HotSwapTransitionLock hotSwapTransitionLock = HotSwapTransitionLock.TryEnter(gtaRoot, DisarmLockWait);
		if (hotSwapTransitionLock == null)
		{
			return Busy("disarm", out error);
		}
		return DisarmUnlocked(gtaRoot, method, out error);
	}

	private static bool DisarmUnlocked(string gtaRoot, HotSwapMethod method, out string? error)
	{
		error = null;
		List<string> list = ReadSet(gtaRoot);
		RockstarRepairWatch.RepairMark repairMark = RockstarRepairWatch.Read(gtaRoot);
		if (repairMark != null)
		{
			string text = repairMark.Rel ?? "?";
			if (!string.Equals(text, _lastDisarmBlocked, StringComparison.Ordinal))
			{
				_lastDisarmBlocked = text;
				HotSwapLog.Write("disarm", "пропуск целиком: зафиксирован ремонт Rockstar (" + text + ") - файлы игры новее образа, не трогаю их");
			}
			return true;
		}
		_lastDisarmBlocked = null;
		RockstarRepairWatch.Snapshot snapshot = RockstarRepairWatch.Probe(gtaRoot);
		if (snapshot.RepairInProgress)
		{
			error = Loc.T("error.hotSwapRepairInProgress");
			HotSwapLog.Write("disarm", "отказ: рядом с файлами игры свежие временные файлы лаунчера (" + snapshot.Describe() + ") - возврат отложен до конца докачки");
			return false;
		}
		HotSwapLog.Write("disarm", $"старт: способ {(int)method} ({HotSwapPlan.For(method).Title}), файлов в наборе {list.Count}");
		try
		{
			ISwapEngine swapEngine = SwapEngines.For(method);
			Dictionary<string, string> dictionary = ReadArmedStamps(gtaRoot);
			bool flag = false;
			Stopwatch stopwatch = Stopwatch.StartNew();
			HotSwapJournal.Write(gtaRoot, HotSwapPhase.Disarming);
			foreach (string item in HotSwapPaths.TowardClean(list))
			{
				if (dictionary.TryGetValue(item, out var value) && !string.IsNullOrEmpty(value))
				{
					string text2 = HotSwapFileOps.Stamp(HotSwapPaths.GamePath(gtaRoot, item));
					if (!string.IsNullOrEmpty(text2) && !string.Equals(text2, value, StringComparison.Ordinal))
					{
						flag = true;
						RockstarRepairWatch.Mark(gtaRoot, item, value, text2, RockstarRepairWatch.Probe(gtaRoot).Describe());
						HotSwapLog.Write("disarm", $"{item}: ОТКАЗ возврата - файл игры подменён не нами (был {value}, стал {text2}). " + "Оставляю файл игры как есть, образ помечен протухшим.");
						continue;
					}
				}
				if (!swapEngine.CanDisarm(gtaRoot, item))
				{
					HotSwapLog.Write("disarm", item + ": пропуск, CanDisarm=false (" + swapEngine.Describe(gtaRoot, item) + ")");
					continue;
				}
				Stopwatch stopwatch2 = Stopwatch.StartNew();
				swapEngine.DisarmOne(gtaRoot, item);
				HotSwapLog.Write("disarm", $"{item}: чистый файл возвращён за {stopwatch2.ElapsedMilliseconds} мс");
			}
			if (!flag)
			{
				DropArmedStamps(gtaRoot);
			}
			HotSwapJournal.Write(gtaRoot, HotSwapPhase.Idle);
			HotSwapLog.Write("disarm", $"готово за {stopwatch.ElapsedMilliseconds} мс");
			return true;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			HotSwapLog.Write("disarm", "ошибка возврата чистых файлов", ex);
			return false;
		}
	}

	public static bool Freeze(string gtaRoot, IDictionary<string, string> cleanSources, out string? error)
	{
		HotSwapMode hotSwapMode = HotSwapModeStore.Read();
		return Freeze(gtaRoot, cleanSources, HotSwapPlan.Normalize(hotSwapMode.Method), hotSwapMode.StoreRoot, out error);
	}

	public static BrokenPlan PlanForBroken(string rel, bool cleanOk, bool gameOk)
	{
		if (cleanOk & gameOk)
		{
			return BrokenPlan.Freeze;
		}
		if (!HotSwapPaths.IsSfx(rel))
		{
			return BrokenPlan.Refuse;
		}
		if (!cleanOk)
		{
			return BrokenPlan.LeaveAlone;
		}
		return BrokenPlan.RestoreStock;
	}

	internal static void DropOrphanImageCopies(string gtaRoot, IDictionary<string, string> cleanSources, HotSwapMethod method, string? storeRoot)
	{
		string path;
		try
		{
			path = HotSwapPaths.ImageRoot(gtaRoot, method, storeRoot);
		}
		catch
		{
			return;
		}
		string[] array = new string[2] { "modded", "clean" };
		foreach (string text in array)
		{
			string text2 = Path.Combine(path, text);
			if (!Directory.Exists(text2))
			{
				continue;
			}
			List<string> list;
			try
			{
				list = Directory.EnumerateFiles(text2, "*", SearchOption.AllDirectories).ToList();
			}
			catch (Exception ex)
			{
				HotSwapLog.Write("freeze", $"сироты образа: не прочитал {text2} ({ex.Message})");
				continue;
			}
			foreach (string item in list)
			{
				string relativePath = Path.GetRelativePath(text2, item);
				try
				{
					if (!(text == "modded") || item.EndsWith(".mgswap.tmp", StringComparison.OrdinalIgnoreCase))
					{
						goto IL_019c;
					}
					string text3 = HotSwapPaths.GamePath(gtaRoot, relativePath);
					bool flag = !File.Exists(text3);
					bool flag2 = !flag && cleanSources.TryGetValue(relativePath, out string value) && !string.IsNullOrWhiteSpace(value) && File.Exists(value) && new FileInfo(text3).Length == new FileInfo(value).Length && FilesIdentical(text3, value);
					if (!(flag | flag2))
					{
						goto IL_019c;
					}
					HotSwapFileOps.MoveOverwriteWithRetry(item, text3);
					HotSwapLog.Write("freeze", flag ? (relativePath + ": сирота прошлой заморозки, файла игры нет - вернул моды в игру") : (relativePath + ": сирота прошлой заморозки, в игре чистый файл - вернул моды в игру"));
					goto end_IL_00de;
					IL_019c:
					File.Delete(item);
					HotSwapLog.Write("freeze", relativePath + ": сирота прошлой заморозки (" + text + ") - удалил, в игре своя версия файла");
					end_IL_00de:;
				}
				catch (Exception ex2)
				{
					HotSwapLog.Write("freeze", $"{relativePath}: сироту прошлой заморозки ({text}) убрать не вышло: {ex2.Message}");
				}
			}
		}
	}

	internal static string? FullScanRefusal(string rel, string game, string cleanSrc, TimeSpan budget)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		RpfFullScan.Report report;
		try
		{
			report = RpfFullScan.Scan(game, budget, cleanSrc);
		}
		catch (Exception ex)
		{
			HotSwapLog.Write("freeze", rel + ": полная проверка упала (" + ex.Message + ") - решаю по выборке");
			return null;
		}
		HotSwapLog.Write("freeze", $"{rel}: полная проверка ({stopwatch.ElapsedMilliseconds} мс) - {RpfFullScan.Summary(report)}" + ((report.OpenError != null) ? ("; архив не открылся (" + report.OpenError + ") - решаю по выборке") : ""));
		foreach (RpfFullScan.BrokenEntry item in report.Broken.Where((RpfFullScan.BrokenEntry b) => !b.Vanilla).Take(10))
		{
			HotSwapLog.Write("freeze", $"{rel}: битая {item.Path} [{item.Size} б, смещение {item.FileOffset}]" + (item.SameRecordAsClean ? " [запись как в чистом - байты чужие]" : "") + " " + item.Error);
		}
		return RefusalFor(report);
	}

	internal static string? RefusalFor(RpfFullScan.Report r)
	{
		if (r.OpenError != null || r.BrokenTotal == 0)
		{
			return null;
		}
		RpfFullScan.BrokenEntry brokenEntry = r.Broken.FirstOrDefault((RpfFullScan.BrokenEntry b) => !b.Vanilla);
		return Loc.T("error.probe.entriesNotInflatable", ("count", r.BrokenTotal), ("path", brokenEntry?.Path ?? "?"));
	}

	private static RpfIntegrityProbe.Verdict ProbeGameFile(string rel, string game)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		if (HotSwapPaths.IsSfx(rel) && RpfIntegrityProbe.IsSoundCut(game, Path.GetFileName(rel)))
		{
			HotSwapLog.Write("freeze", rel + ": вырезка звука (пустой архив) - беру в образ как мод");
			return new RpfIntegrityProbe.Verdict(Ok: true, "", 0, null, Array.Empty<RpfIntegrityProbe.Entry>());
		}
		RpfIntegrityProbe.Verdict verdict = RpfIntegrityProbe.CheckFile(game);
		HotSwapLog.Write("freeze", $"{rel}: проверка кандидата ({stopwatch.ElapsedMilliseconds} мс) - {RpfIntegrityProbe.Describe(verdict)}");
		return verdict;
	}

	public static PairGap Update2Pair(bool updateInImage, bool update2InImage, int? update2Refs)
	{
		if (updateInImage == update2InImage || !update2Refs.HasValue || update2Refs.GetValueOrDefault() <= 0)
		{
			return PairGap.None;
		}
		if (!updateInImage)
		{
			return PairGap.UpdateMissing;
		}
		return PairGap.Update2Missing;
	}

	internal static string? Update2PairRefusal(string gtaRoot, IReadOnlyCollection<string> planned)
	{
		bool flag = planned.Any((string r) => HotSwapPaths.NormalizeRel(r).Equals("update\\update.rpf", StringComparison.OrdinalIgnoreCase));
		bool flag2 = planned.Any((string r) => HotSwapPaths.NormalizeRel(r).Equals("update\\update2.rpf", StringComparison.OrdinalIgnoreCase));
		if (flag == flag2)
		{
			return null;
		}
		List<string> list = UpdatePair.Update2Refs(HotSwapPaths.GamePath(gtaRoot, "update\\update.rpf"));
		PairGap pairGap = Update2Pair(flag, flag2, list?.Count);
		if (pairGap == PairGap.None)
		{
			if (list == null)
			{
				HotSwapLog.Write("freeze", "content.xml update.rpf не прочитан - правило пары update.rpf / update2.rpf не проверено");
			}
			return null;
		}
		HotSwapLog.Write("freeze", (pairGap == PairGap.Update2Missing) ? $"отказ: update.rpf ссылается на места в update2.rpf ({list.Count}: {string.Join(", ", list.Take(5))}), а update2.rpf в образ не попадает (нет чистой копии или он равен ей)" : $"отказ: update2.rpf уходит в образ, а update.rpf со ссылками на него ({list.Count}) - нет (нет чистого update.rpf или он равен ему)");
		return Loc.T((pairGap == PairGap.Update2Missing) ? "error.hotSwapUpdate2PairMissing" : "error.hotSwapUpdatePairMissing", ("count", list.Count));
	}

	public static bool Freeze(string gtaRoot, IDictionary<string, string> cleanSources, HotSwapMethod method, string? storeRoot, out string? error)
	{
		using HotSwapTransitionLock hotSwapTransitionLock = HotSwapTransitionLock.TryEnter(gtaRoot, FreezeLockWait);
		if (hotSwapTransitionLock == null)
		{
			return Busy("freeze", out error);
		}
		return FreezeUnlocked(gtaRoot, cleanSources, method, storeRoot, out error);
	}

	private static bool FreezeUnlocked(string gtaRoot, IDictionary<string, string> cleanSources, HotSwapMethod method, string? storeRoot, out string? error)
	{
		error = null;
		HotSwapLog.Write("freeze", $"старт: способ {(int)method} ({HotSwapPlan.For(method).Title}), gta {gtaRoot}, storeRoot {(string.IsNullOrWhiteSpace(storeRoot) ? "(дефолт)" : storeRoot)}, чистых источников {cleanSources.Count}");
		if (ReadSet(gtaRoot).Count > 0)
		{
			error = Loc.T("error.hotSwapAlreadyFrozen");
			HotSwapLog.Write("freeze", "отказ: образ уже собран (swapset.json не пустой)");
			return false;
		}
		DropOrphanImageCopies(gtaRoot, cleanSources, method, storeRoot);
		Dictionary<string, bool> identicalToClean = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> brokenSfx = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> badCleanSfx = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in HotSwapPaths.ExistingRelPaths(gtaRoot))
		{
			if (!cleanSources.TryGetValue(item, out string value) || string.IsNullOrWhiteSpace(value) || !File.Exists(value))
			{
				continue;
			}
			string text = HotSwapPaths.GamePath(gtaRoot, item);
			if (new FileInfo(text).Length == new FileInfo(value).Length && FilesIdentical(text, value))
			{
				identicalToClean[item] = true;
				continue;
			}
			identicalToClean[item] = false;
			if (!item.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			Stopwatch stopwatch = Stopwatch.StartNew();
			RpfIntegrityProbe.Verdict verdict = RpfIntegrityProbe.CheckFile(value, 24, Path.GetFileName(item));
			if (!verdict.Ok)
			{
				HotSwapLog.Write("freeze", $"{item}: ЧИСТЫЙ ИСТОЧНИК битый ({stopwatch.ElapsedMilliseconds} мс): {verdict.Reason} ({value})");
			}
			RpfIntegrityProbe.Verdict verdict2 = (verdict.Ok ? ProbeGameFile(item, text) : verdict);
			switch (PlanForBroken(item, verdict.Ok, verdict2.Ok))
			{
			case BrokenPlan.Freeze:
				if (!HotSwapPaths.IsSfx(item))
				{
					string text2 = FullScanRefusal(item, text, value, FullScanBudget);
					if (text2 != null)
					{
						error = Loc.T("error.hotSwapCandidateBroken", ("file", item), ("why", text2));
						HotSwapLog.Write("freeze", $"отказ: {item} не замораживаю - записи не распаковываются ({text2})");
						return false;
					}
				}
				break;
			case BrokenPlan.LeaveAlone:
				badCleanSfx.Add(item);
				HotSwapLog.Write("freeze", item + ": чистая копия негодна - файл игры не трогаю вовсе");
				break;
			case BrokenPlan.RestoreStock:
				brokenSfx.Add(item);
				HotSwapLog.Write("freeze", item + ": звук из пака битый (" + verdict2.Reason + ") - в образ не берём, верну сток");
				break;
			default:
				error = (verdict.Ok ? Loc.T("error.hotSwapCandidateBroken", ("file", item), ("why", verdict2.Reason)) : Loc.T("error.hotSwapCleanSourceBroken", ("file", item), ("why", verdict.Reason)));
				HotSwapLog.Write("freeze", verdict.Ok ? $"отказ: {item} не чистый и не наш - в образ не берём ({verdict2.Reason})" : $"отказ: чистая копия {item} негодна ({verdict.Reason})");
				return false;
			}
		}
		List<string> planned = (from rel in HotSwapPaths.ExistingRelPaths(gtaRoot)
			where cleanSources.TryGetValue(rel, out string value4) && !string.IsNullOrWhiteSpace(value4) && File.Exists(value4) && !badCleanSfx.Contains(rel) && !brokenSfx.Contains(rel) && !(identicalToClean.TryGetValue(rel, out var value5) & value5)
			select rel).ToList();
		string text3 = Update2PairRefusal(gtaRoot, planned);
		if (text3 != null)
		{
			error = text3;
			return false;
		}
		try
		{
			string text4 = HotSwapStore.Bind(gtaRoot, method, storeRoot);
			Directory.CreateDirectory(text4);
			HotSwapLog.Write("freeze", "корень образа: " + text4);
			RockstarRepairWatch.Clear(gtaRoot);
			DropArmedStamps(gtaRoot);
			ISwapEngine swapEngine = SwapEngines.For(method);
			List<string> list = new List<string>();
			Stopwatch stopwatch2 = Stopwatch.StartNew();
			HotSwapJournal.Write(gtaRoot, HotSwapPhase.Freezing);
			foreach (string item2 in HotSwapPaths.TowardClean(HotSwapPaths.ExistingRelPaths(gtaRoot)))
			{
				if (!cleanSources.TryGetValue(item2, out string value2) || string.IsNullOrWhiteSpace(value2) || !File.Exists(value2))
				{
					HotSwapLog.Write("freeze", item2 + ": пропуск - нет чистого источника" + (string.IsNullOrWhiteSpace(value2) ? "" : (" (файл не найден: " + value2 + ")")));
					continue;
				}
				string text5 = HotSwapPaths.GamePath(gtaRoot, item2);
				if (badCleanSfx.Contains(item2))
				{
					HotSwapLog.Write("freeze", item2 + ": пропуск - чистая копия битая, файл игры оставляю как есть");
					continue;
				}
				if (brokenSfx.Contains(item2))
				{
					try
					{
						GovernedCopy.CopyFile(value2, text5, overwrite: true);
						HotSwapLog.Write("freeze", item2 + ": вернул сток вместо битого звука (" + value2 + ")");
					}
					catch (Exception ex)
					{
						HotSwapLog.Write("freeze", item2 + ": сток вернуть не вышло (" + ex.Message + ") - пропускаю");
					}
					continue;
				}
				long length = new FileInfo(text5).Length;
				if (length == new FileInfo(value2).Length)
				{
					Stopwatch stopwatch3 = Stopwatch.StartNew();
					if (identicalToClean.TryGetValue(item2, out var value3) ? value3 : FilesIdentical(text5, value2))
					{
						HotSwapLog.Write("freeze", $"{item2}: пропуск - не модифицирован (совпал с чистым побайтно, {length} байт, {stopwatch3.ElapsedMilliseconds} мс)");
						continue;
					}
					HotSwapLog.Write("freeze", $"{item2}: длина как у чистого ({length} байт), но содержимое другое - замораживаю");
				}
				HotSwapLog.Write("freeze", $"{item2}: замораживаю ({length} байт, чистый источник: {value2})");
				Stopwatch stopwatch4 = Stopwatch.StartNew();
				list.Add(item2);
				WriteSet(gtaRoot, list);
				swapEngine.FreezeOne(gtaRoot, item2, value2);
				HotSwapLog.Write("freeze", $"{item2}: готово за {stopwatch4.ElapsedMilliseconds} мс");
			}
			if (list.Count == 0)
			{
				HotSwapJournal.Write(gtaRoot, HotSwapPhase.Idle);
				HotSwapStore.Unbind(gtaRoot);
				error = Loc.T("error.hotSwapNothingToFreeze");
				HotSwapLog.Write("freeze", "отказ: нечего замораживать - ни один файл игры не отличается от чистого");
				return false;
			}
			WriteSet(gtaRoot, list);
			WriteBaseline(gtaRoot, list);
			HotSwapJournal.Write(gtaRoot, HotSwapPhase.Idle);
			HotSwapLog.Write("freeze", $"готово: {list.Count} файл(ов) [{string.Join(", ", list)}] за {stopwatch2.ElapsedMilliseconds} мс");
			return true;
		}
		catch (Exception ex2)
		{
			error = ex2.Message;
			HotSwapLog.Write("freeze", "ошибка заморозки, зову восстановление", ex2);
			try
			{
				HotSwapRecovery.EnsureConsistent(gtaRoot, out string _);
			}
			catch
			{
			}
			return false;
		}
	}

	private static bool GameFileIsForeign(string gtaRoot, string rel)
	{
		string text = HotSwapFileOps.Stamp(HotSwapPaths.GamePath(gtaRoot, rel));
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		if (HotSwapPaths.IsSfx(rel))
		{
			return false;
		}
		string gamePath = HotSwapPaths.GamePath(gtaRoot, rel);
		string text2 = HotSwapPaths.ModdedPath(gtaRoot, rel);
		string text3 = HotSwapPaths.CleanPath(gtaRoot, rel);
		string text4 = HotSwapFileOps.Stamp(text2);
		string text5 = HotSwapFileOps.Stamp(text3);
		bool flag = ReadBaseline(gtaRoot).TryGetValue(rel, out string value) && !string.IsNullOrEmpty(value);
		string b = "";
		string bSig = "";
		if (flag)
		{
			int num = value.IndexOf('|');
			b = ((num < 0) ? value : value.Substring(0, num));
			bSig = ((num < 0) ? "" : value.Substring(num + 1));
		}
		if (SwapEngines.ForActive(gtaRoot).IsArmed(gtaRoot, rel))
		{
			if (!ReadArmedStamps(gtaRoot).TryGetValue(rel, out string value2) || string.IsNullOrEmpty(value2))
			{
				return false;
			}
			if (string.Equals(text, value2, StringComparison.Ordinal))
			{
				return false;
			}
			string text6 = HotSwapFileOps.ContentSig(text2);
			if (text6.Length == 0)
			{
				return false;
			}
			string text7 = HotSwapFileOps.ContentSig(gamePath);
			if (text7.Length == 0)
			{
				return false;
			}
			return !string.Equals(text6, text7, StringComparison.Ordinal);
		}
		if (string.Equals(text, text4, StringComparison.Ordinal))
		{
			return false;
		}
		if (string.Equals(text, text5, StringComparison.Ordinal))
		{
			return false;
		}
		if (flag && string.Equals(text, b, StringComparison.Ordinal))
		{
			return false;
		}
		if (!flag && text4.Length <= 0 && text5.Length <= 0)
		{
			return false;
		}
		return !SameContentAsAny(new string[2] { text2, text3 });
		bool SameContentAsAny(string[] refs)
		{
			string text8 = HotSwapFileOps.ContentSig(gamePath);
			if (text8.Length == 0)
			{
				return true;
			}
			foreach (string text9 in refs)
			{
				if (!string.IsNullOrEmpty(text9) && File.Exists(text9))
				{
					string text10 = HotSwapFileOps.ContentSig(text9);
					if (text10.Length > 0 && string.Equals(text10, text8, StringComparison.Ordinal))
					{
						return true;
					}
				}
			}
			if (bSig.Length > 0)
			{
				return string.Equals(bSig, text8, StringComparison.Ordinal);
			}
			return false;
		}
	}

	public static SfxStockPlan PlanSfxStock(bool changedSinceFreeze, bool sameAsStock, bool sameAsModded, bool claimedByPack, bool gameOk)
	{
		if (!changedSinceFreeze | sameAsStock)
		{
			return SfxStockPlan.Keep;
		}
		if (sameAsModded & claimedByPack)
		{
			return SfxStockPlan.ModInGame;
		}
		if (!gameOk)
		{
			return SfxStockPlan.GameBroken;
		}
		return SfxStockPlan.Adopt;
	}

	public static List<string> AdoptRockstarSfxStock(string gtaRoot, Func<string, bool> claimedByPack)
	{
		List<string> released;
		return SettleRewrittenSfx(gtaRoot, claimedByPack, out released);
	}

	public static List<string> SettleRewrittenSfx(string gtaRoot, Func<string, bool> claimedByPack, out List<string> released)
	{
		List<string> list = new List<string>();
		released = new List<string>();
		try
		{
			List<string> list2 = ReadSet(gtaRoot);
			if (!list2.Any(HotSwapPaths.IsSfx))
			{
				return list;
			}
			RockstarRepairWatch.Snapshot snapshot = RockstarRepairWatch.Probe(gtaRoot);
			if (snapshot.RepairInProgress)
			{
				HotSwapLog.Write("sfx-stock", "Rockstar Launcher докачивает файлы (" + snapshot.Describe() + ") - сток звуков не трогаю");
				return list;
			}
			Dictionary<string, string> dictionary = ReadBaseline(gtaRoot);
			ISwapEngine swapEngine = SwapEngines.ForActive(gtaRoot);
			bool flag = false;
			foreach (string rel in list2)
			{
				if (!HotSwapPaths.IsSfx(rel) || swapEngine.IsArmed(gtaRoot, rel) || !dictionary.TryGetValue(rel, out var value) || string.IsNullOrEmpty(value))
				{
					continue;
				}
				string text = HotSwapPaths.SfxCleanSource(gtaRoot, rel);
				string text2 = HotSwapPaths.GamePath(gtaRoot, rel);
				if (text != null && File.Exists(text2))
				{
					SfxSettle sfxSettle = SettleSfxStockFile(rel, text2, text, HotSwapPaths.ModdedPath(gtaRoot, rel), value, claimedByPack(Path.GetFileName(rel)), (string path) => RpfIntegrityProbe.CheckFile(path, 24, Path.GetFileName(rel)).Ok, out string newBaseline);
					if (sfxSettle == SfxSettle.Adopted && newBaseline != null)
					{
						dictionary[rel] = newBaseline;
						flag = true;
						list.Add(rel);
						RefreshCleanCopy(gtaRoot, rel, text2);
					}
					else if (sfxSettle == SfxSettle.StockRejected && ReleaseSfxToMods(gtaRoot, rel))
					{
						ParkRejectedStock(rel, text);
						dictionary.Remove(rel);
						flag = true;
						released.Add(rel);
					}
				}
			}
			if (flag)
			{
				File.WriteAllText(BaselinePath(gtaRoot), JsonSerializer.Serialize(dictionary));
			}
			if (released.Count > 0)
			{
				HashSet<string> gone = new HashSet<string>(released, StringComparer.OrdinalIgnoreCase);
				List<string> list3 = list2.Where((string r) => !gone.Contains(r)).ToList();
				if (list3.Count == 0)
				{
					ClearSet(gtaRoot, "sfx-stock");
				}
				else
				{
					WriteSet(gtaRoot, list3);
				}
			}
		}
		catch (Exception ex)
		{
			HotSwapLog.Write("sfx-stock", "обновление стока звуков не удалось", ex);
		}
		return list;
	}

	internal static string? AdoptSfxStockFile(string rel, string game, string stock, string? modded, string baselineEntry, bool claimed, Func<string, bool> probeOk)
	{
		if (SettleSfxStockFile(rel, game, stock, modded, baselineEntry, claimed, probeOk, out string newBaseline) != SfxSettle.Adopted)
		{
			return null;
		}
		return newBaseline;
	}

	internal static SfxSettle SettleSfxStockFile(string rel, string game, string stock, string? modded, string baselineEntry, bool claimed, Func<string, bool> probeOk, out string? newBaseline)
	{
		newBaseline = null;
		int num = baselineEntry.IndexOf('|');
		string st = ((num < 0) ? baselineEntry : baselineEntry.Substring(0, num));
		string text = ((num < 0) ? "" : baselineEntry.Substring(num + 1));
		string text2 = HotSwapFileOps.ContentSig(game);
		if (text2.Length == 0)
		{
			return SfxSettle.Kept;
		}
		bool flag = ((text.Length > 0) ? (!string.Equals(text2, text, StringComparison.Ordinal)) : (!string.Equals(LenOf(HotSwapFileOps.Stamp(game)), LenOf(st), StringComparison.Ordinal)));
		if (!flag)
		{
			return SfxSettle.Kept;
		}
		string text3 = HotSwapFileOps.ContentSig(stock);
		bool flag2 = string.Equals(text3, text2, StringComparison.Ordinal);
		bool flag3 = modded != null && File.Exists(modded) && string.Equals(HotSwapFileOps.ContentSig(modded), text2, StringComparison.Ordinal);
		bool gameOk = flag2 || (flag3 & claimed) || probeOk(game);
		switch (PlanSfxStock(flag, flag2, flag3, claimed, gameOk))
		{
		case SfxStockPlan.Keep:
			return SfxSettle.Kept;
		case SfxStockPlan.ModInGame:
			HotSwapLog.Write("sfx-stock", rel + ": в игре мод пака (как в копии образа) - сток не трогаю");
			return SfxSettle.Kept;
		case SfxStockPlan.GameBroken:
			HotSwapLog.Write("sfx-stock", $"{rel}: Rockstar переписал наш «оригинал», и файл в игре не читается целиком ({text2}, сток {((text3.Length > 0) ? text3 : "подпись не снялась")}) - " + "сток не от этой игры, в игру его больше не кладём");
			return SfxSettle.StockRejected;
		default:
		{
			string text4 = stock + ".new";
			GovernedCopy.CopyFile(game, text4, overwrite: true);
			if (!string.Equals(HotSwapFileOps.ContentSig(text4), text2, StringComparison.Ordinal))
			{
				HotSwapFileOps.DeleteQuiet(text4);
				HotSwapLog.Write("sfx-stock", rel + ": копия файла игры не сошлась по подписи - сток не трогаю");
				return SfxSettle.Kept;
			}
			HotSwapFileOps.DeleteQuiet(stock + ".stale");
			File.Replace(text4, stock, stock + ".stale", ignoreMetadataErrors: true);
			try
			{
				File.SetLastWriteTimeUtc(stock + ".stale", DateTime.UtcNow);
			}
			catch
			{
			}
			HotSwapLog.Write("sfx-stock", $"{rel}: Rockstar Launcher положил свой файл ({text2}) вместо нашего «оригинала» ({((text3.Length > 0) ? text3 : "подпись не снялась")}) - принимаю его как сток, прежний бэкап отложен в {Path.GetFileName(stock)}.stale" + (claimed ? "" : "; пак этот файл не держит"));
			newBaseline = HotSwapFileOps.Stamp(game) + "|" + text2;
			return SfxSettle.Adopted;
		}
		}
		static string LenOf(string text5)
		{
			int num2 = text5.IndexOf('-');
			if (num2 >= 0)
			{
				return text5.Substring(0, num2);
			}
			return text5;
		}
	}

	internal static void ParkRejectedStock(string rel, string stock)
	{
		try
		{
			string text = stock + ".stale";
			HotSwapFileOps.DeleteQuiet(text);
			File.Move(stock, text);
			try
			{
				File.SetLastWriteTimeUtc(text, DateTime.UtcNow);
			}
			catch
			{
			}
			HotSwapLog.Write("sfx-stock", rel + ": негодный сток отложен в " + Path.GetFileName(text));
		}
		catch (Exception ex)
		{
			HotSwapLog.Write("sfx-stock", rel + ": сток отложить не вышло", ex);
		}
	}

	private static void RefreshCleanCopy(string gtaRoot, string rel, string game)
	{
		string text = HotSwapPaths.CleanPath(gtaRoot, rel);
		if (!File.Exists(text))
		{
			return;
		}
		try
		{
			HotSwapFileOps.CopyThroughTemp(game, text);
			HotSwapLog.Write("sfx-stock", rel + ": чистая копия образа обновлена файлом Rockstar");
		}
		catch (Exception ex)
		{
			HotSwapLog.Write("sfx-stock", rel + ": чистую копию образа обновить не вышло", ex);
		}
	}

	private static bool ReleaseSfxToMods(string gtaRoot, string rel)
	{
		string dest = HotSwapPaths.GamePath(gtaRoot, rel);
		string text = HotSwapPaths.ModdedPath(gtaRoot, rel);
		try
		{
			if (!File.Exists(text))
			{
				DropImageOne(gtaRoot, rel);
				HotSwapLog.Write("sfx-stock", rel + ": копии звука пака в образе нет - убираю файл из набора, в игре остаётся текущий");
				return true;
			}
			HotSwapFileOps.CopyThroughTemp(text, dest);
			DropImageOne(gtaRoot, rel);
			HotSwapLog.Write("sfx-stock", rel + ": звук пака возвращён в игру насовсем и убран из набора - режим этот файл больше не трогает");
			return true;
		}
		catch (Exception ex)
		{
			HotSwapLog.Write("sfx-stock", rel + ": вернуть звук пака не вышло - файл остаётся в наборе", ex);
			return false;
		}
	}

	private static void DropImageOne(string gtaRoot, string rel)
	{
		HotSwapFileOps.DeleteQuiet(HotSwapPaths.ModdedPath(gtaRoot, rel));
		HotSwapFileOps.DeleteQuiet(HotSwapPaths.CleanPath(gtaRoot, rel));
		HotSwapFileOps.DeleteQuiet(HotSwapFileOps.TempFor(HotSwapPaths.ModdedPath(gtaRoot, rel)));
		HotSwapFileOps.DeleteQuiet(HotSwapFileOps.TempFor(HotSwapPaths.CleanPath(gtaRoot, rel)));
		HotSwapFileOps.DeleteQuiet(HotSwapFileOps.TempFor(HotSwapPaths.GamePath(gtaRoot, rel)));
	}

	public static void DropImage(string gtaRoot)
	{
		foreach (string item in ReadSet(gtaRoot))
		{
			DropImageOne(gtaRoot, item);
		}
		ClearSet(gtaRoot, "unfreeze");
		try
		{
			File.Delete(BaselinePath(gtaRoot));
		}
		catch
		{
		}
		DropArmedStamps(gtaRoot);
		RockstarRepairWatch.Clear(gtaRoot);
		HotSwapJournal.Write(gtaRoot, HotSwapPhase.Idle);
		HotSwapStore.Unbind(gtaRoot);
		HotSwapLog.Write("unfreeze", "образ снесён без возврата: игры по замороженному корню больше нет");
	}

	public static bool Unfreeze(string gtaRoot, out string? error)
	{
		return Unfreeze(gtaRoot, HotSwapStore.ActiveMethod(gtaRoot), out error);
	}

	public static bool Unfreeze(string gtaRoot, HotSwapMethod method, out string? error)
	{
		List<string> dropped;
		List<string> lost;
		return Unfreeze(gtaRoot, method, out error, out dropped, out lost);
	}

	public static bool Unfreeze(string gtaRoot, HotSwapMethod method, out string? error, out List<string> dropped)
	{
		List<string> lost;
		return Unfreeze(gtaRoot, method, out error, out dropped, out lost);
	}

	public static bool Unfreeze(string gtaRoot, HotSwapMethod method, out string? error, out List<string> dropped, out List<string> lost)
	{
		using HotSwapTransitionLock hotSwapTransitionLock = HotSwapTransitionLock.TryEnter(gtaRoot, FreezeLockWait);
		if (hotSwapTransitionLock == null)
		{
			dropped = new List<string>();
			lost = new List<string>();
			return Busy("unfreeze", out error);
		}
		return UnfreezeUnlocked(gtaRoot, method, out error, out dropped, out lost);
	}

	private static bool UnfreezeUnlocked(string gtaRoot, HotSwapMethod method, out string? error, out List<string> dropped, out List<string> lost)
	{
		error = null;
		dropped = new List<string>();
		lost = new List<string>();
		RockstarRepairWatch.Snapshot snapshot = RockstarRepairWatch.Probe(gtaRoot);
		if (snapshot.RepairInProgress)
		{
			error = Loc.T("error.hotSwapRepairInProgress");
			HotSwapLog.Write("unfreeze", "отказ: Rockstar Launcher докачивает файлы игры (" + snapshot.Describe() + ") - выключение режима отложено, повтори после докачки");
			return false;
		}
		try
		{
			ISwapEngine swapEngine = SwapEngines.For(method);
			List<string> list = ReadSet(gtaRoot);
			HotSwapLog.Write("unfreeze", $"старт: способ {(int)method} ({HotSwapPlan.For(method).Title}), файлов в наборе {list.Count}");
			Stopwatch stopwatch = Stopwatch.StartNew();
			HotSwapJournal.Write(gtaRoot, HotSwapPhase.Arming);
			foreach (string item in HotSwapPaths.TowardMods(list))
			{
				if (GameFileIsForeign(gtaRoot, item))
				{
					DropImageOne(gtaRoot, item);
					dropped.Add(item);
					HotSwapLog.Write("unfreeze", item + ": в игре лежит ЧУЖОЙ файл (перекачан Rockstar Launcher'ом) - оставляю его, копии образа выброшены. Моды для этого файла надо ставить заново.");
					continue;
				}
				Stopwatch stopwatch2 = Stopwatch.StartNew();
				bool flag = swapEngine.HasImage(gtaRoot, item);
				swapEngine.UnfreezeOne(gtaRoot, item);
				DropImageOne(gtaRoot, item);
				if (flag)
				{
					HotSwapLog.Write("unfreeze", $"{item}: моды возвращены в игру за {stopwatch2.ElapsedMilliseconds} мс");
				}
				else
				{
					lost.Add(item);
					HotSwapLog.Write("unfreeze", item + ": копии модов в образе НЕТ - файл игры переписали, пока моды были подставлены; возвращать нечего, в игре остаётся то, что лежит сейчас");
				}
			}
			ClearSet(gtaRoot, "unfreeze");
			try
			{
				File.Delete(BaselinePath(gtaRoot));
			}
			catch
			{
			}
			DropArmedStamps(gtaRoot);
			RockstarRepairWatch.Clear(gtaRoot);
			HotSwapJournal.Write(gtaRoot, HotSwapPhase.Idle);
			HotSwapStore.Unbind(gtaRoot);
			HotSwapLog.Write("unfreeze", $"готово за {stopwatch.ElapsedMilliseconds} мс");
			return true;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			HotSwapLog.Write("unfreeze", "ошибка разморозки", ex);
			return false;
		}
	}
}
