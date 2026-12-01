using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.HotSwap;

public static class HotSwapAgentLoop
{
	private static string? _lastBeatError;

	private const int HeartbeatBudgetMs = 1500;

	public static void Run(CancellationToken ct = default(CancellationToken))
	{
		HotSwapLog.Write("агент", $"старт цикла: pid {Environment.ProcessId}, exe {Environment.ProcessPath}");
		bool flag = false;
		DateTime dateTime = DateTime.MinValue;
		DateTime dateTime2 = DateTime.MaxValue;
		bool flag2 = false;
		HotSwapMethod? hotSwapMethod = null;
		string b = null;
		DateTime dateTime3 = DateTime.MinValue;
		DateTime dateTime4 = DateTime.MinValue;
		bool flag3 = false;
		DateTime dateTime5 = DateTime.MinValue;
		string text = null;
		DateTime dateTime6 = DateTime.MinValue;
		string text2 = null;
		while (!ct.IsCancellationRequested)
		{
			int millisecondsTimeout = 250;
			try
			{
				HotSwapMode hotSwapMode = HotSwapModeStore.Read();
				if (!hotSwapMode.Enabled || string.IsNullOrWhiteSpace(hotSwapMode.GtaRoot) || !Directory.Exists(hotSwapMode.GtaRoot))
				{
					if (!flag2)
					{
						flag2 = true;
						HotSwapLog.Write("агент", "режим выключен или GtaRoot не задан/не существует " + $"(Enabled={hotSwapMode.Enabled}, GtaRoot={hotSwapMode.GtaRoot ?? "(нет)"}) - сплю по 3 с");
					}
					Thread.Sleep(3000);
					continue;
				}
				if (flag2)
				{
					flag2 = false;
					HotSwapLog.Write("агент", "режим включён, gta " + hotSwapMode.GtaRoot);
				}
				string gtaRoot = hotSwapMode.GtaRoot;
				HotSwapPlan hotSwapPlan = HotSwapPlan.For(HotSwapStore.ActiveMethod(gtaRoot));
				bool flag4 = GameProcessWatcher.IsRockstarVersion(gtaRoot);
				int num = hotSwapPlan.ReturnPauseMs(flag4);
				millisecondsTimeout = (GameProcessWatcher.RockstarLauncherRunning() ? Math.Min(hotSwapPlan.PollMs, 30) : hotSwapPlan.PollMs);
				if (hotSwapMethod != hotSwapPlan.Method)
				{
					hotSwapMethod = hotSwapPlan.Method;
					string[] value = (hotSwapPlan.UseReplaceXProcessList ? GameProcessWatcher.ReplaceXArmProcesses : GameProcessWatcher.ArmProcessesFor(gtaRoot));
					HotSwapLog.Write("агент", $"план: способ {(int)hotSwapPlan.Method} ({hotSwapPlan.Title}), опрос {hotSwapPlan.PollMs} мс, триггер {((hotSwapPlan.Trigger == HotSwapTrigger.Manual) ? "ручной" : "агент")}, пауза перед возвратом {num} мс" + ((flag4 && num < hotSwapPlan.DisarmDebounceMs) ? " (Rockstar-версия: лаунчер Rockstar сверяет файлы через 1-2 с после выхода)" : "") + ", гашение процессов перед возвратом: " + (hotSwapPlan.KillGameBeforeReturn ? "да" : "нет") + ", слежу за процессами [" + string.Join(", ", value) + "]" + (hotSwapPlan.UseReplaceXProcessList ? " (список ReplaceX)" : " (боевой список)"));
				}
				if ((DateTime.UtcNow - dateTime).TotalSeconds > 10.0)
				{
					HotSwapRecovery.EnsureConsistent(gtaRoot, out string _);
					string gtaRoot2 = gtaRoot;
					string status;
					if (hotSwapPlan.Trigger == HotSwapTrigger.Manual)
					{
						status = "manual";
					}
					else
					{
						status = (flag ? "armed" : "watching");
					}
					Heartbeat(gtaRoot2, status);
					dateTime = DateTime.UtcNow;
				}
				if (hotSwapPlan.Trigger == HotSwapTrigger.Manual)
				{
					flag = false;
					dateTime2 = DateTime.MaxValue;
					Thread.Sleep(millisecondsTimeout);
					continue;
				}
				GameProcessWatcher.GameProcessInfo? gameProcessInfo = (hotSwapPlan.UseReplaceXProcessList ? GameProcessWatcher.FindGameProcessInfo(GameProcessWatcher.ReplaceXArmProcesses, gtaRoot) : GameProcessWatcher.FindGameProcessInfo(GameProcessWatcher.ArmProcessesFor(gtaRoot), null));
				int? num2 = gameProcessInfo?.Pid;
				if (!num2.HasValue && text != null)
				{
					text = null;
					dateTime5 = DateTime.MinValue;
				}
				if (flag && (DateTime.UtcNow - dateTime4).TotalSeconds > 5.0)
				{
					dateTime4 = DateTime.UtcNow;
					if (GameFileSwapper.DetectRepairWhileArmed(gtaRoot, out string rel) && !flag3)
					{
						flag3 = true;
						HotSwapLog.Write("агент", "ремонт Rockstar прямо во время сессии: " + rel + " больше не наш. Моды в этой сессии уже не действуют, образ помечен протухшим.");
						Heartbeat(gtaRoot, "armed", "Rockstar перекачал файлы игры - моды слетели, нужна пересборка образа");
					}
				}
				if (num2.HasValue && !flag && DateTime.UtcNow >= dateTime5 && GameOwnership.OtherBranchOwnsGame(out GameOwnership.Owner owner))
				{
					if (text == null)
					{
						HotSwapLog.Write("агент", "игра найдена, но в ней моды ветки «" + owner.Branch + "» - образ этой ветки не подставляю");
					}
					text = "foreign-branch";
					dateTime5 = DateTime.UtcNow.AddSeconds(10.0);
				}
				else if (num2.HasValue && !flag && DateTime.UtcNow >= dateTime5)
				{
					if (text == null)
					{
						HotSwapLog.Write("агент", $"обнаружена игра: {gameProcessInfo.Value.Name} (pid {num2}) - решение: армить");
					}
					if (GameFileSwapper.Arm(gtaRoot, num2, hotSwapPlan.Method, out string error))
					{
						flag = true;
						flag3 = false;
						text = null;
						dateTime5 = DateTime.MinValue;
						dateTime4 = DateTime.UtcNow;
						dateTime2 = DateTime.MaxValue;
						Heartbeat(gtaRoot, "armed");
					}
					else
					{
						string text3 = error ?? "без причины";
						if (!string.Equals(text3, text, StringComparison.Ordinal))
						{
							HotSwapLog.Write("агент", $"arm не удался: {text3} - повторю через {10} с, пока игра открыта");
						}
						text = text3;
						dateTime5 = DateTime.UtcNow.AddSeconds(10.0);
						Heartbeat(gtaRoot, "watching", "arm: " + error);
					}
				}
				else if (!num2.HasValue & flag)
				{
					if (dateTime2 == DateTime.MaxValue)
					{
						dateTime2 = DateTime.UtcNow;
						HotSwapLog.Write("агент", $"игра пропала из процессов - жду {num} мс тишины перед возвратом");
					}
					if ((DateTime.UtcNow - dateTime2).TotalMilliseconds >= (double)num && DateTime.UtcNow >= dateTime6)
					{
						if (text2 == null)
						{
							HotSwapLog.Write("агент", "решение: дизармить (тишина выдержана)");
						}
						if (hotSwapPlan.KillGameBeforeReturn)
						{
							int num3 = GameProcessWatcher.KillReturnBlockers(gtaRoot);
							if (text2 == null || num3 > 0)
							{
								HotSwapLog.Write("агент", $"погашено процессов-блокеров: {num3}, жду 1 с");
							}
							Thread.Sleep(1000);
						}
						if (GameFileSwapper.Disarm(gtaRoot, hotSwapPlan.Method, out string error2))
						{
							flag = false;
							text2 = null;
							dateTime6 = DateTime.MinValue;
							Heartbeat(gtaRoot, "watching");
						}
						else
						{
							string text4 = error2 ?? "без причины";
							if (!string.Equals(text4, text2, StringComparison.Ordinal))
							{
								HotSwapLog.Write("агент", $"disarm не удался: {text4} - повторю через {2} с");
							}
							text2 = text4;
							dateTime6 = DateTime.UtcNow.AddSeconds(2.0);
							Heartbeat(gtaRoot, "armed", "disarm: " + error2);
						}
					}
				}
				else if (num2.HasValue)
				{
					if (flag && dateTime2 != DateTime.MaxValue)
					{
						HotSwapLog.Write("агент", $"игра снова видна ({gameProcessInfo.Value.Name}, pid {num2}) - возврат отменён, сессия продолжается");
					}
					dateTime2 = DateTime.MaxValue;
					text2 = null;
					dateTime6 = DateTime.MinValue;
				}
			}
			catch (Exception ex)
			{
				if (!string.Equals(ex.Message, b, StringComparison.Ordinal) || (DateTime.UtcNow - dateTime3).TotalSeconds > 60.0)
				{
					b = ex.Message;
					dateTime3 = DateTime.UtcNow;
					HotSwapLog.Write("агент", "ошибка цикла (цикл живёт)", ex);
				}
			}
			Thread.Sleep(millisecondsTimeout);
		}
		HotSwapLog.Write("агент", "цикл остановлен (отмена)");
	}

	private static void Heartbeat(string gtaRoot, string status, string? note = null)
	{
		try
		{
			FileSwap.WriteAllTextAtomic(HotSwapPaths.AgentStatePath(gtaRoot), JsonSerializer.Serialize(new
			{
				alive = true,
				status = status,
				note = note,
				pid = Environment.ProcessId,
				atUtc = DateTime.UtcNow.ToString("O")
			}), 1500);
			_lastBeatError = null;
		}
		catch (Exception ex)
		{
			if (!string.Equals(ex.Message, _lastBeatError, StringComparison.Ordinal))
			{
				_lastBeatError = ex.Message;
				HotSwapLog.Write("агент", "heartbeat не записался", ex);
			}
		}
	}
}
