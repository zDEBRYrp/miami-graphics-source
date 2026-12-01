using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace MiamiGraphics.Core.Elevation;

[SupportedOSPlatform("windows")]
internal static class BrokerNative
{
	private const uint ProcessQueryLimitedInformation = 4096u;

	private const uint TokenQuery = 8u;

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint clientProcessId);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, int flags, StringBuilder name, ref int size);

	[DllImport("advapi32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);

	public static int ClientPid(SafePipeHandle pipe)
	{
		if (!GetNamedPipeClientProcessId(pipe, out var clientProcessId))
		{
			throw new Win32Exception();
		}
		return (int)clientProcessId;
	}

	public static int ServerPid(SafePipeHandle pipe)
	{
		if (!GetNamedPipeServerProcessId(pipe, out var serverProcessId))
		{
			throw new Win32Exception();
		}
		return (int)serverProcessId;
	}

	public static string? ImagePath(int pid)
	{
		using SafeProcessHandle safeProcessHandle = OpenProcess(4096u, inherit: false, pid);
		if (safeProcessHandle.IsInvalid)
		{
			return null;
		}
		StringBuilder stringBuilder = new StringBuilder(1024);
		int size = stringBuilder.Capacity;
		return QueryFullProcessImageNameW(safeProcessHandle, 0, stringBuilder, ref size) ? stringBuilder.ToString(0, size) : null;
	}

	public static SecurityIdentifier? ProcessUser(int pid)
	{
		using SafeProcessHandle safeProcessHandle = OpenProcess(4096u, inherit: false, pid);
		if (safeProcessHandle.IsInvalid)
		{
			return null;
		}
		if (!OpenProcessToken(safeProcessHandle, 8u, out SafeAccessTokenHandle token))
		{
			return null;
		}
		using (token)
		{
			using WindowsIdentity windowsIdentity = new WindowsIdentity(token.DangerousGetHandle());
			return windowsIdentity.User;
		}
	}
}
