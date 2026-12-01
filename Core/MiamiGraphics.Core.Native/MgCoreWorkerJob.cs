using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MiamiGraphics.Core.Native;

internal sealed class MgCoreWorkerJob : IDisposable
{
	private struct BasicLimits
	{
		public long PerProcessUserTimeLimit;

		public long PerJobUserTimeLimit;

		public uint LimitFlags;

		public nuint MinimumWorkingSetSize;

		public nuint MaximumWorkingSetSize;

		public uint ActiveProcessLimit;

		public nuint Affinity;

		public uint PriorityClass;

		public uint SchedulingClass;
	}

	private struct IoCounters
	{
		public ulong ReadOperationCount;

		public ulong WriteOperationCount;

		public ulong OtherOperationCount;

		public ulong ReadTransferCount;

		public ulong WriteTransferCount;

		public ulong OtherTransferCount;
	}

	private struct ExtendedLimits
	{
		public BasicLimits Basic;

		public IoCounters Io;

		public nuint ProcessMemoryLimit;

		public nuint JobMemoryLimit;

		public nuint PeakProcessMemoryUsed;

		public nuint PeakJobMemoryUsed;
	}

	private struct CompletionPort
	{
		public nint CompletionKey;

		public nint Port;
	}

	private const int JobObjectExtendedLimitInformation = 9;

	private const int JobObjectAssociateCompletionPortInformation = 7;

	private const uint LimitProcessMemory = 256u;

	private const uint LimitDieOnUnhandledException = 1024u;

	private const uint LimitKillOnJobClose = 8192u;

	private const uint MsgProcessMemoryLimit = 9u;

	private readonly SafeFileHandle _job;

	private readonly SafeFileHandle? _port;

	private bool _memoryLimitHit;

	public long Limit { get; }

	public bool MemoryLimitHit
	{
		get
		{
			lock (this)
			{
				try
				{
					while (true)
					{
						SafeFileHandle port = _port;
						if (port != null && !port.IsClosed && GetQueuedCompletionStatus(_port, out var bytes, out var _, out var _, 0u))
						{
							if (bytes == 9)
							{
								_memoryLimitHit = true;
							}
							continue;
						}
						break;
					}
				}
				catch
				{
				}
				return _memoryLimitHit;
			}
		}
	}

	public long PeakProcessMemory
	{
		get
		{
			try
			{
				ExtendedLimits info;
				return (long)(QueryInformationJobObject(_job, 9, out info, Marshal.SizeOf<ExtendedLimits>(), IntPtr.Zero) ? info.PeakProcessMemoryUsed : 0);
			}
			catch
			{
				return 0L;
			}
		}
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateJobObjectW(nint attributes, string? name);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetInformationJobObject(SafeFileHandle job, int infoClass, ref ExtendedLimits info, int size);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetInformationJobObject(SafeFileHandle job, int infoClass, ref CompletionPort info, int size);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool QueryInformationJobObject(SafeFileHandle job, int infoClass, out ExtendedLimits info, int size, nint returned);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool AssignProcessToJobObject(SafeFileHandle job, nint process);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern SafeFileHandle CreateIoCompletionPort(nint file, nint existingPort, nuint key, uint threads);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetQueuedCompletionStatus(SafeFileHandle port, out uint bytes, out nuint key, out nint overlapped, uint timeoutMs);

	private MgCoreWorkerJob(SafeFileHandle job, SafeFileHandle? port, long limit)
	{
		_job = job;
		_port = port;
		Limit = limit;
	}

	public static MgCoreWorkerJob Attach(nint process, long memoryLimit)
	{
		SafeFileHandle safeFileHandle = CreateJobObjectW(IntPtr.Zero, null);
		if (safeFileHandle.IsInvalid)
		{
			throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateJobObject");
		}
		try
		{
			ExtendedLimits info = new ExtendedLimits
			{
				Basic = 
				{
					LimitFlags = 9216u
				}
			};
			if (memoryLimit > 0)
			{
				info.Basic.LimitFlags |= 256u;
				info.ProcessMemoryLimit = (nuint)memoryLimit;
			}
			if (!SetInformationJobObject(safeFileHandle, 9, ref info, Marshal.SizeOf<ExtendedLimits>()))
			{
				throw new Win32Exception(Marshal.GetLastWin32Error(), "SetInformationJobObject");
			}
			SafeFileHandle safeFileHandle2 = CreateIoCompletionPort(new IntPtr(-1), IntPtr.Zero, UIntPtr.Zero, 1u);
			if (safeFileHandle2.IsInvalid)
			{
				safeFileHandle2.Dispose();
				safeFileHandle2 = null;
			}
			else
			{
				CompletionPort info2 = new CompletionPort
				{
					CompletionKey = IntPtr.Zero,
					Port = safeFileHandle2.DangerousGetHandle()
				};
				if (!SetInformationJobObject(safeFileHandle, 7, ref info2, Marshal.SizeOf<CompletionPort>()))
				{
					safeFileHandle2.Dispose();
					safeFileHandle2 = null;
				}
			}
			if (!AssignProcessToJobObject(safeFileHandle, process))
			{
				int lastWin32Error = Marshal.GetLastWin32Error();
				safeFileHandle2?.Dispose();
				throw new Win32Exception(lastWin32Error, "AssignProcessToJobObject");
			}
			return new MgCoreWorkerJob(safeFileHandle, safeFileHandle2, memoryLimit);
		}
		catch
		{
			safeFileHandle.Dispose();
			throw;
		}
	}

	public void Dispose()
	{
		_job.Dispose();
		lock (this)
		{
			_port?.Dispose();
		}
	}
}
