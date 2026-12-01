using System;
using System.IO;
using System.Management;

namespace MiamiGraphics.Core.HotSwap;

public static class HotSwapAgentIdentity
{
	public const string AgentFlag = "--hotswap-agent";

	public static bool Matches(string? processPath, string? commandLine, string? ourExe)
	{
		if (string.IsNullOrWhiteSpace(processPath) || string.IsNullOrWhiteSpace(commandLine) || string.IsNullOrWhiteSpace(ourExe))
		{
			return false;
		}
		bool flag;
		try
		{
			flag = string.Equals(Path.GetFullPath(processPath), Path.GetFullPath(ourExe), StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
		if (flag)
		{
			return commandLine.Contains("--hotswap-agent", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static bool IsOurAgent(int pid, string? ourExe = null)
	{
		if (!OperatingSystem.IsWindows())
		{
			return false;
		}
		if (ourExe == null)
		{
			ourExe = Environment.ProcessPath;
		}
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher($"SELECT ExecutablePath, CommandLine FROM Win32_Process WHERE ProcessId = {pid}");
			using (ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectSearcher.Get().GetEnumerator())
			{
				if (managementObjectEnumerator.MoveNext())
				{
					ManagementBaseObject current = managementObjectEnumerator.Current;
					return Matches(current["ExecutablePath"] as string, current["CommandLine"] as string, ourExe);
				}
			}
			return false;
		}
		catch
		{
			return false;
		}
	}
}
