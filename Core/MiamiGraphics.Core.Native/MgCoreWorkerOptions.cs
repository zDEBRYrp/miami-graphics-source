using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace MiamiGraphics.Core.Native;

public sealed class MgCoreWorkerOptions
{
	private struct MemoryStatusEx
	{
		public uint Length;

		public uint MemoryLoad;

		public ulong TotalPhys;

		public ulong AvailPhys;

		public ulong TotalPageFile;

		public ulong AvailPageFile;

		public ulong TotalVirtual;

		public ulong AvailVirtual;

		public ulong AvailExtendedVirtual;
	}

	public string WorkerExe { get; set; } = "";

	public string DllPath { get; set; } = "";

	public string? ExpectedSha256 { get; set; }

	public string? ExpectedVersion { get; set; }

	public bool HonorEnvSwitch { get; set; } = true;

	public long? MemoryLimitBytes { get; set; }

	public TimeSpan StartTimeout { get; set; } = TimeSpan.FromSeconds(20.0);

	public TimeSpan JobTimeout { get; set; } = EnvMinutes("MG_CORE_JOB_TIMEOUT_MIN") ?? TimeSpan.FromMinutes(30.0);

	public TimeSpan CancelGrace { get; set; } = TimeSpan.FromSeconds(60.0);

	public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromMinutes(5.0);

	public int MaxCrashes { get; set; } = 3;

	public TimeSpan CrashWindow { get; set; } = TimeSpan.FromMinutes(10.0);

	internal bool FakeCore { get; set; }

	public static long DefaultMemoryLimit(long physical)
	{
		return Math.Clamp(physical / 10 * 4, 2147483648L, 8589934592L);
	}

	internal long ResolveMemoryLimit()
	{
		long? memoryLimitBytes = MemoryLimitBytes;
		if (memoryLimitBytes.HasValue)
		{
			long valueOrDefault = memoryLimitBytes.GetValueOrDefault();
			return Math.Max(0L, valueOrDefault);
		}
		if (long.TryParse(Environment.GetEnvironmentVariable("MG_CORE_WORKER_MEMORY_MB"), out var result) && result >= 0)
		{
			return result * 1048576;
		}
		return DefaultMemoryLimit(PhysicalMemory());
	}

	private static TimeSpan? EnvMinutes(string name)
	{
		if (!double.TryParse(Environment.GetEnvironmentVariable(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || !(result > 0.0))
		{
			return null;
		}
		return TimeSpan.FromMinutes(result);
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

	private static long PhysicalMemory()
	{
		MemoryStatusEx status = new MemoryStatusEx
		{
			Length = (uint)Marshal.SizeOf<MemoryStatusEx>()
		};
		if (!GlobalMemoryStatusEx(ref status) || status.TotalPhys == 0)
		{
			return 8589934592L;
		}
		return (long)status.TotalPhys;
	}
}
