using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using MiamiGraphics.Installer.Services;

namespace MiamiGraphics.Installer;

public partial class App : Application
{
	private static int _fatalShown;

	public bool IsUninstallMode { get; private set; }

	public bool IsSilentMode { get; private set; }

	public int WaitForPid { get; private set; }

	public string? Demo { get; private set; }

	protected override void OnStartup(StartupEventArgs e)
	{
		//IL_0029: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Expected Obj, but got Unknown
		StubLog.Line("[start] args: " + string.Join(' ', e.Args));
		SafeExtract.SignalReady();
		DispatcherUnhandledException += (object _, DispatcherUnhandledExceptionEventArgs ev) =>
		{
			ev.Handled = true;
			ReportFatal("ui", ev.Exception);
			Shutdown(1);
		};
		AppDomain.CurrentDomain.UnhandledException += (object _, UnhandledExceptionEventArgs ev) =>
		{
			ReportFatal("domain", ev.ExceptionObject as Exception);
		};
		TaskScheduler.UnobservedTaskException += (object? _, UnobservedTaskExceptionEventArgs ev) =>
		{
			StubLog.Line($"[unobserved] {ev.Exception}");
			ev.SetObserved();
		};
		string text = null;
		string[] args = e.Args;
		for (int num = 0; num < args.Length; num++)
		{
			string text2 = args[num].ToLowerInvariant();
			if (text2.StartsWith("--wait-pid=") && int.TryParse(text2.Substring("--wait-pid=".Length), out var result) && result > 0)
			{
				WaitForPid = result;
				continue;
			}
			if (text2.StartsWith("--lang="))
			{
				text = text2.Substring("--lang=".Length);
				continue;
			}
			switch (text2)
			{
			case "--uninstall":
				IsUninstallMode = true;
				break;
			case "/verysilent":
			case "-silent":
			case "/silent":
			case "--silent":
				IsSilentMode = true;
				break;
			}
		}
		Strings.Init(text);
		StubLog.Line("[lang] " + Strings.Language + " (Windows: " + CultureInfo.CurrentUICulture.Name + ((text == null) ? ")" : (", --lang=" + text + ")")));
		base.OnStartup(e);
	}

	private static void ReportFatal(string where, Exception? ex)
	{
		StubLog.Line($"[fatal] {where}: {ex}");
		if (Interlocked.Exchange(ref _fatalShown, 1) != 0)
		{
			return;
		}
		StartupError.MarkShown();
		try
		{
			MessageBox.Show(Strings.T("fatal.text", ("error", ex?.GetType().Name + ": " + ex?.Message), ("log", StubLog.Path)), "Miami Setup", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
		catch
		{
		}
	}
}
