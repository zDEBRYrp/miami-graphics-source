using System;
using System.Runtime.CompilerServices;
using MiamiGraphics.Installer.Services;

namespace MiamiGraphics.Installer;

internal static class Program
{
	[STAThread]
	public static int Main(string[] args)
	{
		if (!SafeExtract.IsRelaunchedChild && !BundleLooksIntact())
		{
			return 3;
		}
		try
		{
			if (SafeExtract.RelaunchIfNeeded(args, out var exitCode))
			{
				return exitCode;
			}
		}
		catch (Exception ex)
		{
			Log($"[extract] relaunch: {ex.GetType().Name}: {ex.Message} - running in place");
		}
		try
		{
			return RunApp();
		}
		catch (Exception ex2)
		{
			Log("[start] cannot start", ex2);
			if (StartupError.Shown)
			{
				return 4;
			}
			if (SafeExtract.IsRelaunchedChild && !SafeExtract.ChildReported)
			{
				return 5;
			}
			bool flag = StartupError.IsBrokenAssembly(ex2);
			StartupError.Show((!flag) ? StartupError.Kind.CannotStart : StartupError.Kind.Damaged, StartupError.Describe(ex2));
			return flag ? 3 : 4;
		}
	}

	private static bool BundleLooksIntact()
	{
		if (!string.IsNullOrEmpty(typeof(Program).Assembly.Location))
		{
			return true;
		}
		string processPath = Environment.ProcessPath;
		if (string.IsNullOrEmpty(processPath))
		{
			return true;
		}
		BundleCheck.Verdict verdict;
		string detail;
		try
		{
			verdict = BundleCheck.Run(processPath, out detail);
		}
		catch (Exception ex)
		{
			verdict = (StartupError.IsBrokenAssembly(ex) ? BundleCheck.Verdict.Damaged : BundleCheck.Verdict.Unknown);
			detail = "check failed: " + StartupError.Describe(ex);
		}
		Log("[bundle] " + verdict switch
		{
			BundleCheck.Verdict.Damaged => "DAMAGED", 
			BundleCheck.Verdict.Ok => "intact", 
			_ => "not checked", 
		} + ": " + detail);
		if (verdict != BundleCheck.Verdict.Damaged)
		{
			return true;
		}
		StartupError.Show(StartupError.Kind.Damaged, null);
		return false;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void Log(string line)
	{
		try
		{
			LogCore(line);
		}
		catch
		{
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void LogCore(string line)
	{
		StubLog.Line(line);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void Log(string what, Exception ex)
	{
		try
		{
			LogCore($"{what}: {ex}");
		}
		catch
		{
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int RunApp()
	{
		App app = new App();
		app.InitializeComponent();
		app.Run();
		return Environment.ExitCode;
	}
}
