using System;
using System.IO;
using System.Threading;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.HotSwap;

public static class HotSwapManual
{
	private static readonly object _gate = new object();

	private static CancellationTokenSource? _watch;

	private static readonly TimeSpan WaitLimit = TimeSpan.FromMinutes(30.0);

	private const int ArmRetryPauseSec = 10;

	public static bool IsWaiting
	{
		get
		{
			lock (_gate)
			{
				CancellationTokenSource watch = _watch;
				return watch != null && !watch.IsCancellationRequested;
			}
		}
	}

	private static string? ConfiguredRoot()
	{
		return HotSwapModeStore.Read().GtaRoot;
	}

	public static bool ArmNow(out string? error)
	{
		return ArmNow(ConfiguredRoot() ?? "", out error);
	}

	public static bool DisarmNow(out string? error)
	{
		return DisarmNow(ConfiguredRoot() ?? "", out error);
	}

	public static bool ArmNow(string gtaRoot, out string? error)
	{
		HotSwapLog.Write("manual", "кнопка «Захожу в игру»: запрос подмены");
		if (!Precheck(gtaRoot, out var method, out error))
		{
			HotSwapLog.Write("manual", "отказ проверки: " + error);
			return false;
		}
		if (GameProcessWatcher.FindRpfHolderProcess().HasValue)
		{
			error = Loc.T("error.gtaAlreadyRunningArm");
			HotSwapLog.Write("manual", "отказ: игра уже запущена");
			return false;
		}
		HotSwapRecovery.EnsureConsistent(gtaRoot, out string _);
		lock (_gate)
		{
			CancellationTokenSource watch = _watch;
			if (watch != null && !watch.IsCancellationRequested)
			{
				HotSwapLog.Write("manual", "ожидание старта игры уже идёт - второй раз не завожу");
				return true;
			}
			_watch = new CancellationTokenSource();
			CancellationTokenSource cts = _watch;
			Thread thread = new Thread(() =>
			{
				WatchLoop(gtaRoot, method, cts);
			});
			thread.IsBackground = true;
			thread.Name = "hotswap-manual-wait";
			thread.Start();
		}
		HotSwapLog.Write("manual", $"жду старт игры (до {WaitLimit.TotalMinutes:0} мин), лаунчер Rockstar {(GameProcessWatcher.RockstarLauncherRunning() ? "запущен" : "не запущен")}; " + "моды подставлю в момент появления процесса игры");
		return true;
	}

	public static void CancelWait(string reason)
	{
		CancellationTokenSource watch;
		lock (_gate)
		{
			watch = _watch;
			_watch = null;
		}
		if (watch == null || watch.IsCancellationRequested)
		{
			return;
		}
		HotSwapLog.Write("manual", "ожидание старта игры снято: " + reason);
		try
		{
			watch.Cancel();
		}
		catch
		{
		}
	}

	private static void WatchLoop(string gtaRoot, HotSwapMethod method, CancellationTokenSource cts)
	{
		CancellationToken token = cts.Token;
		HotSwapPlan hotSwapPlan = HotSwapPlan.For(method);
		DateTime utcNow = DateTime.UtcNow;
		bool flag = false;
		DateTime dateTime = DateTime.MaxValue;
		DateTime dateTime2 = DateTime.MinValue;
		string text = null;
		try
		{
			while (!token.IsCancellationRequested)
			{
				if (!HotSwapModeStore.Read().Enabled || GameFileSwapper.ReadSet(gtaRoot).Count == 0)
				{
					HotSwapLog.Write("manual", "режим выключен или образа нет - ожидание снято");
					return;
				}
				GameProcessWatcher.GameProcessInfo? gameProcessInfo = GameProcessWatcher.FindGameProcessInfo(GameProcessWatcher.ArmProcessesFor(gtaRoot), null);
				int? num = gameProcessInfo?.Pid;
				if (!flag)
				{
					if (!num.HasValue)
					{
						if (DateTime.UtcNow - utcNow > WaitLimit)
						{
							HotSwapLog.Write("manual", $"игра не стартовала за {WaitLimit.TotalMinutes:0} мин - ожидание снято, файлы игры чистые");
							return;
						}
						text = null;
						dateTime2 = DateTime.MinValue;
					}
					else if (DateTime.UtcNow >= dateTime2)
					{
						if (text == null)
						{
							HotSwapLog.Write("manual", $"обнаружена игра: {gameProcessInfo.Value.Name} (pid {num}) - подставляю моды");
						}
						if (GameFileSwapper.Arm(gtaRoot, num, method, out string error))
						{
							flag = true;
							dateTime = DateTime.MaxValue;
							HotSwapLog.Write("manual", "моды подставлены, слежу за выходом из игры");
						}
						else
						{
							string text2 = error ?? "без причины";
							if (!string.Equals(text2, text, StringComparison.Ordinal))
							{
								HotSwapLog.Write("manual", $"подмена не удалась: {text2} - повторю через {10} с, пока игра открыта");
							}
							text = text2;
							dateTime2 = DateTime.UtcNow.AddSeconds(10.0);
						}
					}
				}
				else if (!num.HasValue)
				{
					int num2 = hotSwapPlan.ReturnPauseMs(GameProcessWatcher.IsRockstarVersion(gtaRoot));
					if (dateTime == DateTime.MaxValue)
					{
						dateTime = DateTime.UtcNow;
						HotSwapLog.Write("manual", $"игра пропала из процессов - жду {num2} мс тишины перед возвратом");
					}
					if ((DateTime.UtcNow - dateTime).TotalMilliseconds >= (double)num2)
					{
						if (hotSwapPlan.KillGameBeforeReturn)
						{
							int value = GameProcessWatcher.KillReturnBlockers(gtaRoot);
							HotSwapLog.Write("manual", $"погашено блокеров возврата: {value}, жду 1 с");
							Thread.Sleep(1000);
						}
						if (GameFileSwapper.Disarm(gtaRoot, method, out string error2))
						{
							HotSwapLog.Write("manual", "игра закрыта - чистые файлы возвращены");
							return;
						}
						HotSwapLog.Write("manual", "возврат не удался: " + (error2 ?? "без причины") + " - повторю");
						dateTime = DateTime.UtcNow;
					}
				}
				else if (dateTime != DateTime.MaxValue)
				{
					HotSwapLog.Write("manual", $"игра снова видна ({gameProcessInfo.Value.Name}, pid {num}) - возврат отменён, сессия продолжается");
					dateTime = DateTime.MaxValue;
				}
				int millisecondsTimeout = (GameProcessWatcher.RockstarLauncherRunning() ? Math.Min(hotSwapPlan.PollMs, 30) : Math.Min(hotSwapPlan.PollMs, 250));
				if (token.WaitHandle.WaitOne(millisecondsTimeout))
				{
					break;
				}
			}
			HotSwapLog.Write("manual", flag ? "ожидание снято во время сессии: моды остаются в игре, вернуть их - кнопкой «Вышел из игры»" : "ожидание снято до старта игры: файлы игры чистые");
		}
		catch (Exception ex)
		{
			HotSwapLog.Write("manual", "ошибка ожидания старта игры", ex);
		}
		finally
		{
			lock (_gate)
			{
				if (_watch == cts)
				{
					_watch = null;
				}
			}
			cts.Dispose();
		}
	}

	public static bool DisarmNow(string gtaRoot, out string? error)
	{
		HotSwapLog.Write("manual", "кнопка «Вышел из игры»: запрос возврата чистых файлов");
		if (!Precheck(gtaRoot, out var method, out error))
		{
			HotSwapLog.Write("manual", "отказ проверки: " + error);
			return false;
		}
		bool isWaiting = IsWaiting;
		CancelWait("кнопка «Вышел из игры»");
		if (GameProcessWatcher.FindRpfHolderProcess().HasValue)
		{
			error = Loc.T("error.gtaStillRunningDisarm");
			HotSwapLog.Write("manual", "отказ: игра ещё запущена");
			return false;
		}
		if (isWaiting && HotSwapJournal.Read(gtaRoot).Phase == HotSwapPhase.Idle)
		{
			HotSwapLog.Write("manual", "ожидание снято, моды не подставлялись - файлы игры и так чистые");
			return true;
		}
		if (HotSwapPlan.For(method).KillGameBeforeReturn)
		{
			int value = GameProcessWatcher.KillReturnBlockers(gtaRoot);
			HotSwapLog.Write("manual", $"погашено блокеров возврата: {value}, жду 1 с");
			Thread.Sleep(1000);
		}
		bool flag = GameFileSwapper.Disarm(gtaRoot, method, out error);
		HotSwapLog.Write("manual", flag ? "чистые файлы возвращены" : ("не удалось вернуть: " + error));
		return flag;
	}

	public static bool IsManualMode(string gtaRoot)
	{
		return HotSwapPlan.IsManual(HotSwapStore.ActiveMethod(gtaRoot));
	}

	private static bool Precheck(string gtaRoot, out HotSwapMethod method, out string? error)
	{
		method = HotSwapMethod.AgentSameFolder;
		error = null;
		if (string.IsNullOrWhiteSpace(gtaRoot) || !Directory.Exists(gtaRoot))
		{
			error = Loc.T("error.gtaNotFoundShort");
			return false;
		}
		if (!HotSwapModeStore.Read().Enabled)
		{
			error = Loc.T("error.rockstarModeOff");
			return false;
		}
		method = HotSwapStore.ActiveMethod(gtaRoot);
		if (!HotSwapPlan.IsManual(method))
		{
			error = Loc.T("error.hotSwapMethodIsAutomatic", ("method", HotSwapPlan.For(method).LocalizedTitle));
			return false;
		}
		if (GameFileSwapper.ReadSet(gtaRoot).Count == 0)
		{
			error = Loc.T("error.hotSwapImageMissingReenable");
			return false;
		}
		return true;
	}
}
