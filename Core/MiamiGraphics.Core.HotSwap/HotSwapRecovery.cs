using System;
using System.Collections.Generic;
using System.Linq;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.HotSwap;

public static class HotSwapRecovery
{
	private static string? _lastDecision;

	private static void LogDecision(string msg)
	{
		if (!string.Equals(msg, _lastDecision, StringComparison.Ordinal))
		{
			_lastDecision = msg;
			HotSwapLog.Write("recovery", msg);
		}
	}

	public static bool EnsureConsistent(string gtaRoot, out string msg)
	{
		using HotSwapTransitionLock hotSwapTransitionLock = HotSwapTransitionLock.TryEnter(gtaRoot, TimeSpan.Zero);
		if (hotSwapTransitionLock == null)
		{
			msg = Loc.T("misc.hotswapRecovery.ok");
			LogDecision("пропуск: идёт другой переход режима (замок занят), проверю в следующий раз");
			return true;
		}
		return EnsureConsistentUnlocked(gtaRoot, out msg);
	}

	private static bool EnsureConsistentUnlocked(string gtaRoot, out string msg)
	{
		msg = Loc.T("misc.hotswapRecovery.ok");
		try
		{
			HotSwapMethod hotSwapMethod = HotSwapStore.ActiveMethod(gtaRoot);
			ISwapEngine eng = SwapEngines.For(hotSwapMethod);
			HotSwapJournalState hotSwapJournalState = HotSwapJournal.Read(gtaRoot);
			List<string> list = GameFileSwapper.ReadSet(gtaRoot);
			bool flag = list.Any((string r) => eng.CanDisarm(gtaRoot, r));
			string text = $"вход: фаза {hotSwapJournalState.Phase}, способ {(int)hotSwapMethod}, набор {list.Count}, есть что возвращать: {(flag ? "да" : "нет")}";
			RockstarRepairWatch.RepairMark repairMark = RockstarRepairWatch.Read(gtaRoot);
			if (repairMark != null)
			{
				LogDecision(text + " -> зафиксирован ремонт Rockstar (" + repairMark.Rel + "): файлы игры не трогаю, жду пересборки образа");
				if (hotSwapJournalState.Phase != HotSwapPhase.Idle)
				{
					HotSwapJournal.Write(gtaRoot, HotSwapPhase.Idle);
				}
				msg = Loc.T("misc.hotswapRecovery.rockstarRepairImageStale");
				return true;
			}
			switch (hotSwapJournalState.Phase)
			{
			case HotSwapPhase.Freezing:
			{
				LogDecision(text + " -> прерванная заморозка: откатываю уехавшие файлы обратно в игру");
				int num = 0;
				foreach (string item in HotSwapPaths.TowardMods(HotSwapPaths.RelPaths.Concat(list).Concat(HotSwapPaths.SfxImageRelPaths(gtaRoot)).Concat(HotSwapPaths.DlcImageRelPaths(gtaRoot))
					.Distinct(StringComparer.OrdinalIgnoreCase)))
				{
					if (eng.HasImage(gtaRoot, item))
					{
						eng.RollbackFreezeOne(gtaRoot, item);
						HotSwapLog.Write("recovery", item + ": мод возвращён в игру (откат заморозки)");
						num++;
					}
				}
				GameFileSwapper.ClearSet(gtaRoot, "recovery");
				HotSwapJournal.Write(gtaRoot, HotSwapPhase.Idle);
				HotSwapStore.Unbind(gtaRoot);
				msg = ((num > 0) ? Loc.T("misc.hotswapRecovery.returnedAfterInterruptedFreeze", ("back", num)) : Loc.T("misc.hotswapRecovery.interruptedFreezeFilesIntact"));
				LogDecision("итог отката заморозки: " + msg);
				return true;
			}
			case HotSwapPhase.Arming:
			case HotSwapPhase.Armed:
				if (HotSwapPlan.IsManual(hotSwapMethod))
				{
					msg = Loc.T("misc.hotswapRecovery.manualLeftAsIs");
					LogDecision(text + " -> ручной способ: не трогаю (решение за человеком)");
					return true;
				}
				if (!FindGameForMethod(hotSwapMethod, gtaRoot).HasValue)
				{
					SanitizeAll(eng, gtaRoot, list);
					if (flag)
					{
						LogDecision(text + " -> игры нет, моды в игре: возвращаю чистый файл");
						if (GameFileSwapper.Disarm(gtaRoot, hotSwapMethod, out string error))
						{
							msg = Loc.T("misc.hotswapRecovery.returnedCleanAfterSession");
							LogDecision(Loc.T("misc.hotswapRecovery.summaryPrefix") + msg);
							return true;
						}
						msg = Loc.T("misc.hotswapRecovery.disarmFailedPrefix") + error;
						LogDecision("итог: " + msg);
						return false;
					}
					LogDecision(text + " -> игры нет, возвращать нечего: фаза сброшена в Idle");
					HotSwapJournal.Write(gtaRoot, HotSwapPhase.Idle);
					return true;
				}
				LogDecision(text + " -> игра запущена: не трогаю");
				return true;
			case HotSwapPhase.Disarming:
				if (flag && !FindGameForMethod(hotSwapMethod, gtaRoot).HasValue)
				{
					LogDecision(text + " -> прерванный возврат: довершаю disarm");
					SanitizeAll(eng, gtaRoot, list);
					if (GameFileSwapper.Disarm(gtaRoot, hotSwapMethod, out string error2))
					{
						msg = Loc.T("misc.hotswapRecovery.completedCleanReturn");
						LogDecision(Loc.T("misc.hotswapRecovery.summaryPrefix") + msg);
						return true;
					}
					msg = Loc.T("misc.hotswapRecovery.completionFailedPrefix") + error2;
					LogDecision("итог: " + msg);
					return false;
				}
				LogDecision(text + " -> возврат уже довершён (или игра бежит): фаза сброшена в Idle");
				HotSwapJournal.Write(gtaRoot, HotSwapPhase.Idle);
				return true;
			default:
				LogDecision(text + " -> штатно, ничего не делаю");
				if (HotSwapPlan.For(hotSwapMethod).Primitive == HotSwapPrimitive.SafeCopy && !FindGameForMethod(hotSwapMethod, gtaRoot).HasValue)
				{
					SanitizeAll(eng, gtaRoot, list);
				}
				return true;
			}
		}
		catch (Exception ex)
		{
			msg = ex.Message;
			HotSwapLog.Write("recovery", "ошибка EnsureConsistent", ex);
			return false;
		}
	}

	private static int? FindGameForMethod(HotSwapMethod method, string gtaRoot)
	{
		if (!HotSwapPlan.For(method).UseReplaceXProcessList)
		{
			return GameProcessWatcher.FindGameProcess();
		}
		return GameProcessWatcher.FindGameProcess(GameProcessWatcher.ReplaceXArmProcesses, gtaRoot);
	}

	private static void SanitizeAll(ISwapEngine eng, string gtaRoot, List<string> set)
	{
		foreach (string item in (set.Count > 0) ? set : HotSwapPaths.RelPaths.ToList())
		{
			try
			{
				eng.SanitizeOne(gtaRoot, item);
			}
			catch
			{
			}
		}
	}
}
