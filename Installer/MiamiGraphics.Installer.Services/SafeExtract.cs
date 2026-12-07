using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace MiamiGraphics.Installer.Services;

internal static class SafeExtract
{
	private const string EnvVar = "DOTNET_BUNDLE_EXTRACT_BASE_DIR";

	private const string ReadyEnvVar = "MIAMI_SETUP_READY_EVENT";

	private static readonly string? ReadyEventName = Environment.GetEnvironmentVariable("MIAMI_SETUP_READY_EVENT");

	private const int AsfwAny = -1;

	public static bool IsRelaunchedChild => !string.IsNullOrEmpty(ReadyEventName);

	public static bool ChildReported { get; private set; }

	public static void SignalReady()
	{
		if (string.IsNullOrEmpty(ReadyEventName) || ChildReported)
		{
			return;
		}
		ChildReported = true;
		try
		{
			Environment.SetEnvironmentVariable("MIAMI_SETUP_READY_EVENT", null);
		}
		catch
		{
		}
		try
		{
			if (EventWaitHandle.TryOpenExisting(ReadyEventName, out EventWaitHandle result))
			{
				using (result)
				{
					result.Set();
					return;
				}
			}
		}
		catch (Exception ex)
		{
			StubLog.Line("[extract] ready signal: " + ex.GetType().Name + ": " + ex.Message);
		}
	}

	public static bool RelaunchIfNeeded(string[] args, out int exitCode)
	{
		exitCode = 0;
		if (!string.IsNullOrEmpty(typeof(SafeExtract).Assembly.Location))
		{
			return false;
		}
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MiamiGraphics");
		string text2 = Path.Combine(text, "extract");
		string environmentVariable = Environment.GetEnvironmentVariable("DOTNET_BUNDLE_EXTRACT_BASE_DIR");
		if (!string.IsNullOrEmpty(environmentVariable) && IsUnder(environmentVariable, text2) && ProtectedFolder.IsProtected(environmentVariable))
		{
			StubLog.Line("[extract] protected: " + environmentVariable);
			return false;
		}
		string text3;
		try
		{
			DropLink(text);
			ProtectedFolder.Protect(text);
			DropLink(text2);
			ProtectedFolder.Protect(text2);
			CleanupOld(text2);
			text3 = Path.Combine(text2, Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(text3);
			if (!ProtectedFolder.IsProtected(text3))
			{
				StubLog.Line("[extract] " + text3 + " is not protected - running in place");
				return false;
			}
		}
		catch (Exception ex)
		{
			StubLog.Line($"[extract] cannot prepare protected dir ({ex.GetType().Name}: {ex.Message}) - running in place");
			return false;
		}
		string processPath = Environment.ProcessPath;
		if (string.IsNullOrEmpty(processPath))
		{
			return false;
		}
		ProcessStartInfo processStartInfo = new ProcessStartInfo(processPath)
		{
			UseShellExecute = false
		};
		foreach (string item in args)
		{
			processStartInfo.ArgumentList.Add(item);
		}
		processStartInfo.Environment["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = text3;
		string text4 = "Local\\MiamiSetupReady_" + Path.GetFileName(text3);
		processStartInfo.Environment["MIAMI_SETUP_READY_EVENT"] = text4;
		bool flag;
		try
		{
			using EventWaitHandle eventWaitHandle = new EventWaitHandle(initialState: false, EventResetMode.ManualReset, text4);
			AllowSetForegroundWindow(-1);
			using Process process = Process.Start(processStartInfo);
			if (process == null)
			{
				return false;
			}
			StubLog.Line($"[extract] relaunched pid {process.Id} with {"DOTNET_BUNDLE_EXTRACT_BASE_DIR"}={text3}");
			process.WaitForExit();
			exitCode = process.ExitCode;
			flag = eventWaitHandle.WaitOne(0);
		}
		catch (Exception ex2)
		{
			StubLog.Line($"[extract] relaunch failed ({ex2.GetType().Name}: {ex2.Message}) - running in place");
			return false;
		}
		try
		{
			Directory.Delete(text3, recursive: true);
		}
		catch
		{
		}
		if (!flag && exitCode != 0)
		{
			StubLog.Line($"[extract] relaunched copy exited 0x{exitCode:X8} before its window - running in place");
			exitCode = 0;
			return false;
		}
		return true;
	}

	private static bool IsUnder(string path, string root)
	{
		try
		{
			string text = Path.GetFullPath(path).TrimEnd('\\') + "\\";
			string text2 = Path.GetFullPath(root).TrimEnd('\\') + "\\";
			return text.StartsWith(text2, StringComparison.OrdinalIgnoreCase) && text.Length > text2.Length;
		}
		catch
		{
			return false;
		}
	}

	private static void DropLink(string dir)
	{
		if (Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != FileAttributes.None)
		{
			Directory.Delete(dir, recursive: false);
		}
	}

	private static void CleanupOld(string root)
	{
		try
		{
			foreach (string item in Directory.EnumerateDirectories(root))
			{
				try
				{
					if (Directory.GetLastWriteTimeUtc(item) < DateTime.UtcNow.AddDays(-1.0))
					{
						Directory.Delete(item, recursive: true);
					}
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
	}

	[DllImport("user32.dll")]
	private static extern bool AllowSetForegroundWindow(int dwProcessId);
}
