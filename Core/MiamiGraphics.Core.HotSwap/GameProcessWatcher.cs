using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MiamiGraphics.Core.Services;

namespace MiamiGraphics.Core.HotSwap;

public static class GameProcessWatcher
{
	public readonly record struct GameProcessInfo(int Pid, string Name);

	public static readonly string[] ArmProcesses = new string[11]
	{
		"PlayGTAV", "GTA5_BE", "GTA5", "GTA5_Enhanced", "GTA5_Enhanced_BE", "EACLauncher", "RageMP", "ragemp_v", "altv", "altv-client",
		"FiveM_*GTAProcess"
	};

	public const string FiveMGameProcess = "FiveM_*GTAProcess";

	private static readonly string[] ThirdPartyLaunchers = new string[5] { "EACLauncher", "RageMP", "ragemp_v", "altv", "altv-client" };

	private static readonly string[] RockstarEarlyTriggers = new string[1] { "PlayGTAV" };

	private static readonly object PlatformGate = new object();

	private static string? PlatformRoot;

	private static GamePlatformKind PlatformKind;

	public static readonly string[] RpfHolderProcesses = new string[9] { "GTA5", "GTA5_Enhanced", "GTA5_Enhanced_BE", "EACLauncher", "RageMP", "ragemp_v", "altv", "altv-client", "FiveM_*GTAProcess" };

	public static readonly string[] ReplaceXArmProcesses = new string[11]
	{
		"GTA5", "GTA5_Enhanced", "GTA5_Enhanced_BE", "EACLauncher", "EasyAntiCheat_Launcher", "RageMP", "ragemp_v", "altv", "altv-client", "FiveM_*GTAProcess",
		"Launcher"
	};

	private static readonly string[] AmbiguousNames = new string[2] { "Launcher", "EasyAntiCheat_Launcher" };

	public static readonly string[] ReturnBlockers = new string[9] { "GTA5", "GTA5_Enhanced", "GTA5_Enhanced_BE", "SocialClubHelper", "Launcher", "RockstarService", "PlayGTAV", "LauncherPatcher", "FiveM_*GTAProcess" };

	private static readonly string[] LauncherStubs = new string[2] { "PlayGTAV", "GTA5_BE" };

	public static readonly TimeSpan LauncherStubMaxAge = TimeSpan.FromMinutes(10.0);

	private static readonly object StubGate = new object();

	private static readonly Dictionary<int, DateTime> StubFirstSeen = new Dictionary<int, DateTime>();

	private static readonly HashSet<int> StubStaleLogged = new HashSet<int>();

	public static readonly IReadOnlyDictionary<string, string> CloseTargets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["GTA5"] = "GTA V",
		["GTA5_BE"] = "GTA V",
		["GTA5_Enhanced"] = "GTA V Enhanced",
		["GTA5_Enhanced_BE"] = "GTA V Enhanced",
		["PlayGTAV"] = "GTA V",
		["GTAVLauncher"] = "GTA V",
		["Launcher"] = "Rockstar Games Launcher",
		["LauncherPatcher"] = "Rockstar Games Launcher",
		["RockstarService"] = "Rockstar Games Launcher",
		["RockstarErrorHandler"] = "Rockstar Games Launcher",
		["SocialClubHelper"] = "Social Club",
		["altv"] = "alt:V",
		["altv-client"] = "alt:V",
		["RageMP"] = "RAGE MP",
		["ragemp_v"] = "RAGE MP",
		["EACLauncher"] = "EasyAntiCheat",
		["EasyAntiCheat_Launcher"] = "EasyAntiCheat",
		["FiveM_*GTAProcess"] = "FiveM"
	};

	public static bool NameMatches(string processName, string pattern)
	{
		int num = pattern.IndexOf('*');
		if (num < 0)
		{
			return string.Equals(processName, pattern, StringComparison.OrdinalIgnoreCase);
		}
		string text = pattern.Substring(0, num);
		string text2 = pattern.Substring(num + 1);
		if (processName.Length >= text.Length + text2.Length && processName.StartsWith(text, StringComparison.OrdinalIgnoreCase))
		{
			return processName.EndsWith(text2, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static bool MatchesAny(string processName, IEnumerable<string> patterns)
	{
		return patterns.Any((string n) => NameMatches(processName, n));
	}

	public static string[] ArmProcessesFor(string? gtaRoot)
	{
		if (string.IsNullOrWhiteSpace(gtaRoot))
		{
			return ArmProcesses;
		}
		if (!IsRockstarVersion(gtaRoot))
		{
			return ArmProcesses;
		}
		return ArmProcesses.Where((string n) => !ThirdPartyLaunchers.Contains(n, StringComparer.OrdinalIgnoreCase) && !RockstarEarlyTriggers.Contains(n, StringComparer.OrdinalIgnoreCase)).ToArray();
	}

	public static IReadOnlyList<string> GameProcessesFor(HotSwapPlan plan, string? gtaRoot)
	{
		if (!plan.UseReplaceXProcessList)
		{
			return ArmProcessesFor(gtaRoot);
		}
		return ReplaceXArmProcesses;
	}

	public static GameProcessInfo? FindGameFor(HotSwapPlan plan, string? gtaRoot)
	{
		return FindGameProcessInfo(GameProcessesFor(plan, gtaRoot), gtaRoot);
	}

	public static bool IsRockstarVersion(string? gtaRoot)
	{
		if (string.IsNullOrWhiteSpace(gtaRoot))
		{
			return false;
		}
		lock (PlatformGate)
		{
			if (!string.Equals(PlatformRoot, gtaRoot, StringComparison.OrdinalIgnoreCase))
			{
				PlatformKind = GamePlatform.Detect(gtaRoot);
				PlatformRoot = gtaRoot;
			}
			return PlatformKind == GamePlatformKind.Rockstar;
		}
	}

	public static int? FindRpfHolderProcess()
	{
		return FindGameProcess(RpfHolderProcesses, null);
	}

	public static bool RockstarLauncherRunning()
	{
		bool flag = false;
		try
		{
			Process[] processes = Process.GetProcesses();
			foreach (Process process in processes)
			{
				try
				{
					if (!flag)
					{
						string processName = process.ProcessName;
						flag = processName.Equals("Launcher", StringComparison.OrdinalIgnoreCase) || processName.Equals("RockstarService", StringComparison.OrdinalIgnoreCase) || processName.Equals("PlayGTAV", StringComparison.OrdinalIgnoreCase);
					}
				}
				catch
				{
				}
				finally
				{
					process.Dispose();
				}
			}
		}
		catch
		{
		}
		return flag;
	}

	public static int? FindGameProcess()
	{
		return FindGameProcess(ArmProcesses, null);
	}

	public static int? FindGameProcess(IReadOnlyList<string> names, string? gtaRoot)
	{
		return FindGameProcessInfo(names, gtaRoot)?.Pid;
	}

	public static GameProcessInfo? FindGameProcessInfo(IReadOnlyList<string> names, string? gtaRoot)
	{
		DateTime utcNow = DateTime.UtcNow;
		HashSet<int> hashSet = new HashSet<int>();
		GameProcessInfo? result = null;
		Process[] processes = Process.GetProcesses();
		foreach (Process process in processes)
		{
			try
			{
				if (!MatchesAny(process.ProcessName, names))
				{
					continue;
				}
				bool flag = IsLauncherStub(process.ProcessName);
				if (flag)
				{
					hashSet.Add(process.Id);
				}
				if (!result.HasValue && (!IsAmbiguous(process.ProcessName) || LooksLikeGtaPath(process, gtaRoot)))
				{
					if (!flag)
					{
						goto IL_00b0;
					}
					DateTime? startUtc = StubStartUtc(process, utcNow);
					if (!IsStaleStub(startUtc, utcNow))
					{
						goto IL_00b0;
					}
					LogStaleStub(process.Id, process.ProcessName, startUtc);
				}
				goto end_IL_0028;
				IL_00b0:
				result = new GameProcessInfo(process.Id, process.ProcessName);
				end_IL_0028:;
			}
			catch
			{
			}
			finally
			{
				process.Dispose();
			}
		}
		ForgetStubs(hashSet);
		return result;
	}

	private static bool IsLauncherStub(string name)
	{
		return LauncherStubs.Any((string n) => string.Equals(name, n, StringComparison.OrdinalIgnoreCase));
	}

	internal static bool IsStaleStub(DateTime? startUtc, DateTime nowUtc)
	{
		if (startUtc.HasValue)
		{
			DateTime valueOrDefault = startUtc.GetValueOrDefault();
			return nowUtc - valueOrDefault > LauncherStubMaxAge;
		}
		return false;
	}

	private static DateTime? StubStartUtc(Process p, DateTime nowUtc)
	{
		try
		{
			return p.StartTime.ToUniversalTime();
		}
		catch
		{
			lock (StubGate)
			{
				if (!StubFirstSeen.TryGetValue(p.Id, out var value))
				{
					value = (StubFirstSeen[p.Id] = nowUtc);
				}
				return value;
			}
		}
	}

	private static void ForgetStubs(HashSet<int> seen)
	{
		lock (StubGate)
		{
			foreach (int item in StubFirstSeen.Keys.Where((int k) => !seen.Contains(k)).ToList())
			{
				StubFirstSeen.Remove(item);
			}
			StubStaleLogged.RemoveWhere((int k) => !seen.Contains(k));
		}
	}

	private static void LogStaleStub(int pid, string name, DateTime? startUtc)
	{
		lock (StubGate)
		{
			if (!StubStaleLogged.Add(pid))
			{
				return;
			}
		}
		HotSwapLog.Write("watcher", $"{name} (pid {pid}) висит с {startUtc?.ToLocalTime():dd.MM HH:mm} без игры - не считаю запуском (стаб старше {LauncherStubMaxAge.TotalMinutes:0} мин)");
	}

	private static bool IsAmbiguous(string name)
	{
		return AmbiguousNames.Any((string n) => string.Equals(name, n, StringComparison.OrdinalIgnoreCase));
	}

	private static bool LooksLikeGtaPath(Process p, string? gtaRoot)
	{
		string text = null;
		try
		{
			text = p.MainModule?.FileName;
		}
		catch
		{
		}
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		if (!string.IsNullOrWhiteSpace(gtaRoot) && text.StartsWith(gtaRoot.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		string[] array = new string[6] { "Rockstar", "Grand Theft Auto", "GTAV", "RAGEMP", "ragemp", "altv" };
		foreach (string value in array)
		{
			if (text.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return true;
			}
		}
		return false;
	}

	private static string? CloseTargetName(string processName)
	{
		foreach (KeyValuePair<string, string> closeTarget in CloseTargets)
		{
			if (NameMatches(processName, closeTarget.Key))
			{
				return closeTarget.Value;
			}
		}
		return null;
	}

	private static IEnumerable<Process> CloseTargetProcesses(string? gtaRoot)
	{
		Process[] processes = Process.GetProcesses();
		foreach (Process process in processes)
		{
			bool flag = false;
			try
			{
				flag = process.Id != Environment.ProcessId && CloseTargetName(process.ProcessName) != null && (!IsAmbiguous(process.ProcessName) || LooksLikeGtaPath(process, gtaRoot));
			}
			catch
			{
			}
			if (flag)
			{
				yield return process;
			}
			else
			{
				process.Dispose();
			}
		}
	}

	public static List<string> RunningCloseTargets(string? gtaRoot)
	{
		List<string> list = new List<string>();
		foreach (Process item in CloseTargetProcesses(gtaRoot))
		{
			try
			{
				string text = CloseTargetName(item.ProcessName);
				if (text != null && !list.Contains(text))
				{
					list.Add(text);
				}
			}
			catch
			{
			}
			finally
			{
				item.Dispose();
			}
		}
		return list;
	}

	public static int KillCloseTargets(string? gtaRoot)
	{
		int num = 0;
		foreach (Process item in CloseTargetProcesses(gtaRoot))
		{
			try
			{
				string processName = item.ProcessName;
				int id = item.Id;
				item.Kill(entireProcessTree: true);
				num++;
				HotSwapLog.Write("watcher", $"закрыт по кнопке «Закрыть игру»: {processName} (pid {id})");
			}
			catch
			{
			}
			finally
			{
				item.Dispose();
			}
		}
		return num;
	}

	public static int KillReturnBlockers(string? gtaRoot)
	{
		int num = 0;
		Process[] processes = Process.GetProcesses();
		foreach (Process process in processes)
		{
			try
			{
				if (process.Id != Environment.ProcessId && MatchesAny(process.ProcessName, ReturnBlockers) && (!IsAmbiguous(process.ProcessName) || LooksLikeGtaPath(process, gtaRoot)))
				{
					string processName = process.ProcessName;
					int id = process.Id;
					process.Kill();
					num++;
					HotSwapLog.Write("watcher", $"погашен блокер возврата: {processName} (pid {id})");
				}
			}
			catch
			{
			}
			finally
			{
				process.Dispose();
			}
		}
		return num;
	}
}
