using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace MiamiGraphics.Core.Update;

public static class BootGuard
{
	public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1.0);

	public static BootWatchResult Watch(IBootProbe probe, string toVersion, DateTime trialStartUtc, Func<DateTime>? utcNow = null, Action<TimeSpan>? sleep = null, Action<string>? log = null)
	{
		if (utcNow == null)
		{
			utcNow = () => DateTime.UtcNow;
		}
		if (sleep == null)
		{
			sleep = Thread.Sleep;
		}
		DateTime? dateTime = null;
		TimeSpan elapsed;
		BootDecision bootDecision;
		while (true)
		{
			DateTime dateTime2 = utcNow();
			elapsed = dateTime2 - trialStartUtc;
			bool flag = BootTrial.IsBootOkFor(probe.ReadBootOk(), toVersion, trialStartUtc);
			bool flag2;
			bool responding;
			if (!flag)
			{
				(flag2, responding) = probe.Observe();
			}
			else
			{
				flag2 = true;
				responding = true;
			}
			if (flag2)
			{
				dateTime = null;
			}
			else
			{
				DateTime valueOrDefault = dateTime.GetValueOrDefault();
				if (!dateTime.HasValue)
				{
					valueOrDefault = dateTime2;
					dateTime = valueOrDefault;
				}
			}
			TimeSpan timeSpan;
			if (dateTime.HasValue)
			{
				DateTime valueOrDefault2 = dateTime.GetValueOrDefault();
				timeSpan = dateTime2 - valueOrDefault2;
			}
			else
			{
				timeSpan = TimeSpan.Zero;
			}
			TimeSpan deadFor = timeSpan;
			if (!flag2 && BootTrial.IsBootOkFor(probe.ReadBootOk(), toVersion, trialStartUtc))
			{
				flag = true;
			}
			bootDecision = BootTrial.Decide(elapsed, flag, deadFor, responding, flag2 ? ((int?)null) : probe.ExitCode);
			if (bootDecision.Verdict != BootVerdict.Wait)
			{
				break;
			}
			sleep(PollInterval);
		}
		log?.Invoke($"проба {toVersion}: {bootDecision.Verdict} через {(int)elapsed.TotalSeconds} с - {bootDecision.Reason}");
		return new BootWatchResult(bootDecision.Verdict, bootDecision.Reason, elapsed);
	}

	public static BootWatchResult WatchAndRecover(IBootProbe probe, string appDir, string toVersion, string fromVersion, DateTime trialStartUtc, bool allowDirSwap, Action<string> log, Action<string, string>? notifyRolledBack, Func<DateTime>? utcNow = null, Action<TimeSpan>? sleep = null, string? badVersionsPath = null)
	{
		using (TryTakeWatchMutex())
		{
			BootWatchResult bootWatchResult = Watch(probe, toVersion, trialStartUtc, utcNow, sleep, log);
			if (bootWatchResult.Verdict == BootVerdict.Confirmed)
			{
				BadVersions.Remove(toVersion, badVersionsPath);
				if (allowDirSwap)
				{
					AppBackup.DeleteDir(AppBackup.PrevDirFor(appDir));
				}
				return bootWatchResult;
			}
			log($"откат {toVersion} -> {fromVersion}: {bootWatchResult.Reason}");
			try
			{
				probe.KillNew();
			}
			catch (Exception ex)
			{
				log("откат: не удалось закрыть новую версию: " + ex.Message);
			}
			(sleep ?? new Action<TimeSpan>(Thread.Sleep))(TimeSpan.FromMilliseconds(700.0));
			BadVersions.Add(toVersion, bootWatchResult.Reason, badVersionsPath);
			string text = AppBackup.Restore(appDir, allowDirSwap, log);
			if (text != null)
			{
				log("откат не полный: " + text);
			}
			TryLaunch(Path.Combine(appDir, "Miami Graphics.exe"), log);
			try
			{
				notifyRolledBack?.Invoke(toVersion, fromVersion);
			}
			catch (Exception ex2)
			{
				log("откат: сообщение не показалось: " + ex2.Message);
			}
			return bootWatchResult;
		}
	}

	private static Mutex? TryTakeWatchMutex()
	{
		try
		{
			bool createdNew;
			return new Mutex(initiallyOwned: true, BootTrial.WatchMutexName, out createdNew);
		}
		catch
		{
			return null;
		}
	}

	public static bool WatcherRunning()
	{
		try
		{
			if (!Mutex.TryOpenExisting(BootTrial.WatchMutexName, out Mutex result))
			{
				return false;
			}
			result.Dispose();
			return true;
		}
		catch (UnauthorizedAccessException)
		{
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static void TryLaunch(string exe, Action<string> log)
	{
		try
		{
			if (!File.Exists(exe))
			{
				log("откат: нет " + exe);
				return;
			}
			Process.Start(new ProcessStartInfo
			{
				FileName = exe,
				UseShellExecute = true,
				WorkingDirectory = Path.GetDirectoryName(exe)
			})?.Dispose();
			log("откат: прежняя версия запущена");
		}
		catch (Exception ex)
		{
			log("откат: прежнюю версию не запустить: " + ex.Message);
		}
	}
}
