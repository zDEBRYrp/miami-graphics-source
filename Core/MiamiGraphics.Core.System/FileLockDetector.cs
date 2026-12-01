using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace MiamiGraphics.Core.System;

public static class FileLockDetector
{
	public sealed record LockerProcess(int Pid, string ProcessName, string? FriendlyName);

	private struct RM_UNIQUE_PROCESS
	{
		public int dwProcessId;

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

		public int ApplicationType;

		public uint AppStatus;

		public uint TSSessionId;

		[MarshalAs(UnmanagedType.Bool)]
		public bool bRestartable;
	}

	private const int RmRebootReasonNone = 0;

	private const int CCH_RM_MAX_APP_NAME = 255;

	private const int CCH_RM_MAX_SVC_NAME = 63;

	private const int ERROR_MORE_DATA = 234;

	private const int ERROR_SUCCESS = 0;

	[DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
	private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, string strSessionKey);

	[DllImport("rstrtmgr.dll")]
	private static extern int RmEndSession(uint pSessionHandle);

	[DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
	private static extern int RmRegisterResources(uint pSessionHandle, uint nFiles, string[] rgsFilenames, uint nApplications, [In] RM_UNIQUE_PROCESS[]? rgApplications, uint nServices, string[]? rgsServiceNames);

	[DllImport("rstrtmgr.dll")]
	private static extern int RmGetList(uint dwSessionHandle, out uint pnProcInfoNeeded, ref uint pnProcInfo, [In][Out] RM_PROCESS_INFO[]? rgAffectedApps, ref uint lpdwRebootReasons);

	public static IReadOnlyList<LockerProcess> WhoIsLocking(string filePath)
	{
		int processId = Environment.ProcessId;
		string strSessionKey = Guid.NewGuid().ToString();
		if (RmStartSession(out var pSessionHandle, 0, strSessionKey) != 0)
		{
			return Array.Empty<LockerProcess>();
		}
		try
		{
			string[] array = new string[1] { filePath };
			if (RmRegisterResources(pSessionHandle, (uint)array.Length, array, 0u, null, 0u, null) != 0)
			{
				return Array.Empty<LockerProcess>();
			}
			uint pnProcInfo = 0u;
			uint lpdwRebootReasons = 0u;
			uint pnProcInfoNeeded;
			switch (RmGetList(pSessionHandle, out pnProcInfoNeeded, ref pnProcInfo, null, ref lpdwRebootReasons))
			{
			case 0:
				return Array.Empty<LockerProcess>();
			case 234:
				if (pnProcInfoNeeded != 0)
				{
					RM_PROCESS_INFO[] array2 = new RM_PROCESS_INFO[pnProcInfoNeeded];
					pnProcInfo = pnProcInfoNeeded;
					if (RmGetList(pSessionHandle, out var _, ref pnProcInfo, array2, ref lpdwRebootReasons) != 0)
					{
						return Array.Empty<LockerProcess>();
					}
					List<LockerProcess> list = new List<LockerProcess>((int)pnProcInfo);
					for (int i = 0; i < pnProcInfo; i++)
					{
						int dwProcessId = array2[i].Process.dwProcessId;
						if (dwProcessId == processId)
						{
							continue;
						}
						string strAppName = array2[i].strAppName;
						string processName;
						try
						{
							using Process process = Process.GetProcessById(dwProcessId);
							processName = process.ProcessName + ".exe";
						}
						catch
						{
							processName = (string.IsNullOrEmpty(strAppName) ? $"pid:{dwProcessId}" : Path.GetFileName(strAppName));
						}
						list.Add(new LockerProcess(dwProcessId, processName, string.IsNullOrEmpty(strAppName) ? null : strAppName));
					}
					return list;
				}
				goto default;
			default:
				return Array.Empty<LockerProcess>();
			}
		}
		catch (Exception)
		{
			return Array.Empty<LockerProcess>();
		}
		finally
		{
			try
			{
				RmEndSession(pSessionHandle);
			}
			catch
			{
			}
		}
	}

	public static int KillProcesses(IEnumerable<int> pids)
	{
		int processId = Environment.ProcessId;
		int num = 0;
		foreach (int pid in pids)
		{
			if (pid == processId)
			{
				continue;
			}
			try
			{
				using Process process = Process.GetProcessById(pid);
				if (!process.HasExited)
				{
					process.Kill(entireProcessTree: true);
					process.WaitForExit(5000);
					num++;
				}
			}
			catch (Exception)
			{
			}
		}
		return num;
	}
}
