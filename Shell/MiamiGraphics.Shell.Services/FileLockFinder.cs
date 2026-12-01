using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Shell.Services;

public static class FileLockFinder
{
	public sealed record Locker(int Pid, string ProcessName, string Friendly);

	public sealed record LockScan(IReadOnlyList<Locker> Lockers, bool RebootRequired, bool SelfHeld = false);

	private struct RM_UNIQUE_PROCESS
	{
		public uint dwProcessId;

		public FILETIME ProcessStartTime;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct RM_PROCESS_INFO
	{
		public RM_UNIQUE_PROCESS Process;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
		public string strAppName;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
		public string strServiceShortName;

		public uint ApplicationType;

		public uint AppStatus;

		public uint TSSessionId;

		[MarshalAs(UnmanagedType.Bool)]
		public bool bRestartable;
	}

	private static readonly (string exe, string noteKey)[] KnownNotes = new (string, string)[16]
	{
		("MsMpEng", "locker.windowsDefender"),
		("SearchProtocolHost", "locker.windowsIndexer"),
		("SearchIndexer", "locker.windowsIndexer"),
		("RockstarService", "locker.rockstarService"),
		("SocialClubHelper", "locker.rockstarSocialClub"),
		("Launcher", "locker.rockstarLauncher"),
		("GTA5", "locker.gtaV"),
		("GTA5_Enhanced", "locker.gtaVEnhanced"),
		("PlayGTAV", "locker.gtaV"),
		("OneDrive", "locker.oneDriveSync"),
		("Dropbox", "locker.dropboxSync"),
		("steam", "locker.steam"),
		("EpicGamesLauncher", "locker.epicGamesLauncher"),
		("Miami Graphics", "locker.anotherMiamiGraphics"),
		(AppIdentity.TesterExeName, "locker.anotherMiamiGraphics"),
		("explorer", "locker.explorerPreview")
	};

	private const int ERROR_MORE_DATA = 234;

	private const int RM_SESSION_KEY_LEN = 32;

	public static IReadOnlyList<Locker> FindLockers(string filePath)
	{
		return Scan(filePath).Lockers;
	}

	public static LockScan Scan(string filePath)
	{
		List<Locker> list = new List<Locker>();
		bool rebootRequired = false;
		bool selfHeld = false;
		if (string.IsNullOrWhiteSpace(filePath))
		{
			return new LockScan(list, RebootRequired: false);
		}
		int processId = Environment.ProcessId;
		string strSessionKey = Guid.NewGuid().ToString("N");
		if (RmStartSession(out var pSessionHandle, 0, strSessionKey) != 0)
		{
			return new LockScan(list, RebootRequired: false);
		}
		try
		{
			string[] array = new string[1] { filePath };
			if (RmRegisterResources(pSessionHandle, (uint)array.Length, array, 0u, IntPtr.Zero, 0u, IntPtr.Zero) != 0)
			{
				return new LockScan(list, RebootRequired: false);
			}
			uint pnProcInfoNeeded = 0u;
			uint pnProcInfo = 0u;
			uint lpdwRebootReasons = 0u;
			int num = RmGetList(pSessionHandle, out pnProcInfoNeeded, ref pnProcInfo, null, out lpdwRebootReasons);
			rebootRequired = lpdwRebootReasons != 0;
			if (num == 234 && pnProcInfoNeeded != 0)
			{
				RM_PROCESS_INFO[] array2 = new RM_PROCESS_INFO[pnProcInfoNeeded];
				pnProcInfo = pnProcInfoNeeded;
				int num2 = RmGetList(pSessionHandle, out pnProcInfoNeeded, ref pnProcInfo, array2, out lpdwRebootReasons);
				rebootRequired = lpdwRebootReasons != 0;
				if (num2 == 0)
				{
					for (int i = 0; i < pnProcInfo; i++)
					{
						int dwProcessId = (int)array2[i].Process.dwProcessId;
						if (dwProcessId == processId)
						{
							selfHeld = true;
							continue;
						}
						string processName = SafeProcessName(dwProcessId) ?? array2[i].strAppName ?? $"PID {dwProcessId}";
						list.Add(new Locker(dwProcessId, processName, Annotate(processName)));
					}
				}
			}
		}
		catch
		{
		}
		finally
		{
			RmEndSession(pSessionHandle);
		}
		return new LockScan((from g in list.GroupBy((Locker l) => l.ProcessName, StringComparer.OrdinalIgnoreCase)
			select g.First()).ToList(), rebootRequired, selfHeld);
	}

	public static string Describe(string filePath)
	{
		string text = Holders(filePath, includeSelf: false);
		if (text.Length != 0)
		{
			return Loc.T("errors.lock.heldBy", ("who", text));
		}
		return string.Empty;
	}

	public static string Holders(string filePath)
	{
		return Holders(filePath, includeSelf: true);
	}

	public static string Holders(string filePath, bool includeSelf)
	{
		LockScan lockScan = Scan(filePath);
		List<string> list = lockScan.Lockers.Select((Locker l) => string.IsNullOrEmpty(l.Friendly) ? $"{l.ProcessName} (PID {l.Pid})" : (l.ProcessName + " - " + l.Friendly)).ToList();
		if (includeSelf && lockScan.SelfHeld)
		{
			list.Add(Loc.T("locker.self"));
		}
		return string.Join(", ", list);
	}

	private static string Annotate(string processName)
	{
		(string, string)[] knownNotes = KnownNotes;
		for (int i = 0; i < knownNotes.Length; i++)
		{
			var (value, key) = knownNotes[i];
			if (processName.StartsWith(value, StringComparison.OrdinalIgnoreCase))
			{
				return Loc.T(key);
			}
		}
		return string.Empty;
	}

	private static string? SafeProcessName(int pid)
	{
		try
		{
			return Process.GetProcessById(pid).ProcessName;
		}
		catch
		{
			return null;
		}
	}

	[DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
	private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, string strSessionKey);

	[DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
	private static extern int RmRegisterResources(uint pSessionHandle, uint nFiles, string[] rgsFilenames, uint nApplications, nint rgApplications, uint nServices, nint rgsServiceNames);

	[DllImport("rstrtmgr.dll")]
	private static extern int RmGetList(uint dwSessionHandle, out uint pnProcInfoNeeded, ref uint pnProcInfo, [In][Out] RM_PROCESS_INFO[]? rgAffectedApps, out uint lpdwRebootReasons);

	[DllImport("rstrtmgr.dll")]
	private static extern int RmEndSession(uint pSessionHandle);
}
