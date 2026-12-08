using System;
using System.CodeDom.Compiler;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MiamiGraphics.Core.Elevation;
using MiamiGraphics.Core.HotSwap;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.InstallEngine;
using MiamiGraphics.Core.System;
using MiamiGraphics.Core.System.Disk;
using MiamiGraphics.Core.Update;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell;

public class App : Application
{
	private static class NativeMethods
	{
		[DllImport("user32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		public static extern bool SetForegroundWindow(nint hWnd);

		[DllImport("user32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		public static extern bool ShowWindow(nint hWnd, int nCmdShow);

		[DllImport("user32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		public static extern bool IsIconic(nint hWnd);
	}

	private const string ElevatedReentryFlag = "--elevated-reentry";

	private const string WaitPidPrefix = "--wait-pid=";

	private const string UpdateWatchFlag = "--update-watch";

	private Mutex? _singleInstanceMutex;

	private static int _appControlReported;

	private static readonly string[] LooseOwnAssemblies;

	private static string? ArgValue(string[] args, string prefix)
	{
		return Array.Find(args, (string x) => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))?.Substring(prefix.Length);
	}

	private static void RunUpdateWatch(string[] args)
	{
		try
		{
			string text = Path.GetDirectoryName(Environment.ProcessPath ?? "") ?? "";
			string text2 = AppBackup.AppDirForPrev(text);
			string text3 = ArgValue(args, "--to=") ?? "";
			string text4 = ArgValue(args, "--from=") ?? "";
			if (text2 == null || string.IsNullOrWhiteSpace(text3))
			{
				Log("сторож запущен не из app.prev (" + text + ") или без версии - выхожу");
				return;
			}
			int? num = (int.TryParse(ArgValue(args, "--watch-pid="), out var result) ? new int?(result) : ((int?)null));
			DateTime trialStartUtc = (long.TryParse(ArgValue(args, "--since="), out var result2) ? DateTimeOffset.FromUnixTimeMilliseconds(result2).UtcDateTime : DateTime.UtcNow);
			Log($"сторож: жду boot-ok {text3} (прежняя {text4}, pid {num}), папка {text2}");
			using ProcessBootProbe probe = new ProcessBootProbe(text2, num);
			BootGuard.WatchAndRecover(probe, text2, text3, text4, trialStartUtc, allowDirSwap: false, Log, (string bad, string prev) =>
			{
				MessageBox.Show(Loc.T("update.rollback.text", ("version", bad), ("previous", prev)), Loc.T("update.rollback.caption"), MessageBoxButton.OK, MessageBoxImage.Exclamation, MessageBoxResult.OK, MessageBoxOptions.DefaultDesktopOnly);
			});
		}
		catch (Exception ex)
		{
			Log("сторож упал: " + ex);
		}
		static void Log(string line)
		{
			try
			{
				string updatesDir = BootTrial.UpdatesDir;
				Directory.CreateDirectory(updatesDir);
				File.AppendAllText(Path.Combine(updatesDir, "boot_watch.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{Environment.ProcessId}] {line}{Environment.NewLine}");
			}
			catch
			{
			}
		}
	}

	private static void WaitForPredecessor(string[] args)
	{
		string text = Array.Find(args, (string x) => x.StartsWith("--wait-pid=", StringComparison.OrdinalIgnoreCase));
		if (text == null || !int.TryParse(text.Substring("--wait-pid=".Length), out var result) || result <= 0)
		{
			return;
		}
		try
		{
			using Process process = Process.GetProcessById(result);
			if (!process.WaitForExit(30000))
			{
				SessionLog.Warn("startup", $"предшественник pid {result} не вышел за 30 с - идём дальше");
			}
		}
		catch
		{
		}
	}

	static App()
	{
		LooseOwnAssemblies = new string[2] { "RageLib", "RageLib.GTA5" };
		Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata
		{
			DefaultValue = 120
		});
	}

	protected override void OnStartup(StartupEventArgs e)
	{
		MagickSecurity.EnsureInitialized();
		Loc.InitFromSavedOrSystem();
		if (Array.Exists(e.Args, (string a) => a.StartsWith("--update-watch", StringComparison.OrdinalIgnoreCase)))
		{
			RunUpdateWatch(e.Args);
			Shutdown(0);
			return;
		}
		if (Array.Exists(e.Args, (string a) => string.Equals(a, "--game-backups-remove", StringComparison.OrdinalIgnoreCase)))
		{
			bool restoreGame = Array.Exists(e.Args, (string a) => string.Equals(a, "--restore-game", StringComparison.OrdinalIgnoreCase));
			int exitCode = 0;
			try
			{
				GameBackupMigration.Uninstall(restoreGame);
			}
			catch (Exception)
			{
				exitCode = 1;
			}
			Shutdown(exitCode);
			return;
		}
		if (Array.Exists(e.Args, (string a) => string.Equals(a, "--hotswap-agent", StringComparison.OrdinalIgnoreCase)))
		{
			HotSwapLog.Origin = "агент";
			FileSwap.DescribeHolders = (string path) => FileLockFinder.Holders(path, includeSelf: true);
			FileSwap.Log = (string line) =>
			{
				HotSwapLog.Write("lock", line);
			};
			DiskGovernor.Log = (string line) =>
			{
				HotSwapLog.Write("disk", line);
			};
			bool createdNew;
			using (new Mutex(initiallyOwned: true, "Global\\MiamiGraphicsAgent_SingleInstance", out createdNew))
			{
				if (!createdNew)
				{
					HotSwapLog.Write("агент", $"второй экземпляр агента (pid {Environment.ProcessId}) - выходим, работает первый");
					Shutdown(0);
					return;
				}
				try
				{
					HotSwapAgentLoop.Run();
				}
				catch (Exception ex2)
				{
					HotSwapLog.Write("агент", "цикл умер", ex2);
				}
				HotSwapLog.Write("агент", "процесс агента завершается");
				Shutdown(0);
				return;
			}
		}
		if (Array.Exists(e.Args, (string a) => string.Equals(a, "--elevated-broker", StringComparison.Ordinal)))
		{
			Shutdown(RunElevatedBroker(e.Args));
			return;
		}
		try
		{
			SessionLog.SessionStart(e.Args);
			HookGlobalExceptionLogging();
			ElevatedBroker.Log = (string line) =>
			{
				SessionLog.Info("elevation", line);
			};
			CrashReporter.Init(Dispatcher);
		}
		catch (Exception)
		{
		}
		if (!OwnAssembliesLoadable())
		{
			Shutdown(1);
			return;
		}
		try
		{
			TextWriter textWriter = TextWriter.Synchronized(new StreamWriter(new FileStream(Path.Combine(SessionLog.LogDir, "console.log"), FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
			{
				AutoFlush = true
			});
			Console.SetOut(textWriter);
			Console.SetError(textWriter);
			textWriter.WriteLine($"===== console session start {DateTime.Now:yyyy-MM-dd HH:mm:ss} pid={Environment.ProcessId} =====");
		}
		catch (Exception)
		{
		}
		try
		{
			Environment.SetEnvironmentVariable("MIAMI_RENDERER_DIR", RendererBootstrapper.RendererDirPath);
		}
		catch (Exception)
		{
		}
		try
		{
			SessionLog.Info("startup", "begin path migration");
			MiamiPathMigration.EnsureMiamiLayout();
			SessionLog.Info("startup", "end path migration");
		}
		catch (Exception)
		{
		}
		try
		{
			InstallTransaction.Log = (string line) =>
			{
				SessionLog.Info("install-tx", line);
			};
			InstallTransaction.RegisterUndoGuard();
		}
		catch (Exception)
		{
		}
		RpfUndoLog.Log = (string m) =>
		{
			SessionLog.Info("undo", m);
		};
		try
		{
			SessionLog.Info("startup", "begin backup recovery");
			OrphanBackupRecovery.Run();
			SessionLog.Info("startup", "end backup recovery");
		}
		catch (Exception)
		{
		}
		SessionLog.Info("startup", "begin predecessor wait");
		WaitForPredecessor(e.Args);
		SessionLog.Info("startup", "end predecessor wait");
		try
		{
			SessionLog.Info("startup", "begin update leftovers");
			DeltaUpdater.SweepDeltaLeftovers();
			SessionLog.Info("startup", "end update leftovers");
		}
		catch (Exception)
		{
		}
		Task.Run(() => AppBackup.SweepStale(DeltaUpdater.AppDir, TimeSpan.FromMinutes(10.0), BootGuard.WatcherRunning, (string m) =>
		{
			SessionLog.Info("app-update", m);
		}));
		ProtectInstallRootInBackground();
		try
		{
			DataQuota.Logger = (string message) =>
			{
				SessionLog.Info("quota", message);
			};
		}
		catch (Exception)
		{
		}
		DiskGovernor.Log = (string message) =>
		{
			SessionLog.Info("disk", message);
		};
		try
		{
			DataQuota.SweepInBackground("старт лаунчера");
		}
		catch (Exception)
		{
		}
		try
		{
			HotSwapMode hotSwapMode = HotSwapModeStore.Read();
			if (hotSwapMode.Enabled && !string.IsNullOrWhiteSpace(hotSwapMode.GtaRoot) && Directory.Exists(hotSwapMode.GtaRoot))
			{
				HotSwapRecovery.EnsureConsistent(hotSwapMode.GtaRoot, out string _);
				EnsureHotSwapAgentRunning(hotSwapMode);
			}
		}
		catch (Exception)
		{
		}
		try
		{
			_singleInstanceMutex = new Mutex(initiallyOwned: false, "Local\\MiamiGraphicsLauncher_SingleInstance");
			TimeSpan timeout = (HasReentryFlag(e.Args) ? TimeSpan.FromSeconds(10.0) : TimeSpan.Zero);
			bool flag;
			try
			{
				flag = _singleInstanceMutex.WaitOne(timeout, exitContext: false);
			}
			catch (AbandonedMutexException)
			{
				flag = true;
			}
			if (!flag)
			{
				if (TryActivateExistingInstance())
				{
					SessionLog.Info("startup", "duplicate instance detected - activating the existing window and exiting");
					_singleInstanceMutex.Dispose();
					_singleInstanceMutex = null;
					Shutdown(0);
					return;
				}
				int num = KillWindowlessZombieSiblings();
				if (num > 0)
				{
					SessionLog.Info("startup", $"killed {num} windowless zombie instance(s) - retrying the lock");
					try
					{
						flag = _singleInstanceMutex.WaitOne(TimeSpan.FromSeconds(3.0), exitContext: false);
					}
					catch (AbandonedMutexException)
					{
						flag = true;
					}
				}
				if (!flag)
				{
					SessionLog.Info("startup", "duplicate instance (no window to activate) - exiting");
					_singleInstanceMutex.Dispose();
					_singleInstanceMutex = null;
					Shutdown(0);
					return;
				}
			}
		}
		catch (Exception)
		{
		}
		try
		{
			if (!IsRunningElevated() && !HasReentryFlag(e.Args) && GtaPathRequiresElevation() && TryRelaunchElevated())
			{
				Shutdown(0);
				return;
			}
		}
		catch (Exception)
		{
		}
		try
		{
			foreach (InstallTransaction.RecoveredTransaction item in InstallTransaction.RecoverAll().Items)
			{
				SessionLog.Warn("install-tx", $"оборванная установка {item.Id} ({item.Section}, {item.ModId}): {item.Outcome}");
			}
		}
		catch (Exception ex17)
		{
			SessionLog.Warn("install-tx", "восстановление установок упало: " + ex17.Message);
		}
		base.OnStartup(e);
	}

	protected override void OnExit(ExitEventArgs e)
	{
		try
		{
			_singleInstanceMutex?.ReleaseMutex();
		}
		catch
		{
		}
		try
		{
			_singleInstanceMutex?.Dispose();
		}
		catch
		{
		}
		_singleInstanceMutex = null;
		try
		{
			string text = JavaLaunch.Summary();
			Console.WriteLine(text);
			SessionLog.Info("java", text);
		}
		catch
		{
		}
		try
		{
			SessionLog.SessionEnd($"exit code {e.ApplicationExitCode}");
		}
		catch
		{
		}
		base.OnExit(e);
	}

	private static void ProtectInstallRootInBackground()
	{
		Task.Run(() =>
		{
			try
			{
				string text = ElevatedFolders.FindInstallRoot(Environment.ProcessPath, out string reason);
				bool wasProtected;
				string error;
				if (text == null)
				{
					SessionLog.Info("install-root", "корень установки не запираем: " + reason);
				}
				else if (ElevatedFolders.EnsureProtected(text, out wasProtected, out error))
				{
					if (!wasProtected)
					{
						SessionLog.Info("install-root", "корень установки закрыт от записи без прав администратора: " + text);
					}
				}
				else
				{
					SessionLog.Warn("install-root", "защитить корень установки не вышло (" + error + ") - работаем без защиты: " + text);
				}
			}
			catch (Exception ex)
			{
				SessionLog.Warn("install-root", "проверка защиты корня упала: " + ex.Message);
			}
		});
	}

	private static bool TryActivateExistingInstance()
	{
		try
		{
			Process currentProcess = Process.GetCurrentProcess();
			Process[] processesByName = Process.GetProcessesByName(currentProcess.ProcessName);
			foreach (Process process in processesByName)
			{
				try
				{
					if (process.Id == currentProcess.Id)
					{
						continue;
					}
					nint mainWindowHandle = process.MainWindowHandle;
					if (mainWindowHandle == IntPtr.Zero)
					{
						continue;
					}
					if (NativeMethods.IsIconic(mainWindowHandle))
					{
						NativeMethods.ShowWindow(mainWindowHandle, 9);
					}
					NativeMethods.SetForegroundWindow(mainWindowHandle);
					return true;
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
		catch (Exception)
		{
		}
		return false;
	}

	private static int KillWindowlessZombieSiblings()
	{
		int num = 0;
		try
		{
			Process currentProcess = Process.GetCurrentProcess();
			Process[] processesByName = Process.GetProcessesByName(currentProcess.ProcessName);
			foreach (Process process in processesByName)
			{
				try
				{
					if (process.Id != currentProcess.Id && process.MainWindowHandle == IntPtr.Zero && !(DateTime.Now - process.StartTime < TimeSpan.FromSeconds(30.0)) && !IsHotSwapAgentProcess(process.Id))
					{
						SessionLog.Info("startup", $"windowless zombie pid={process.Id} started {process.StartTime:HH:mm:ss} - killing");
						process.Kill(entireProcessTree: true);
						process.WaitForExit(3000);
						num++;
					}
				}
				catch (Exception)
				{
				}
				finally
				{
					process.Dispose();
				}
			}
		}
		catch (Exception)
		{
		}
		return num;
	}

	private static void EnsureHotSwapAgentRunning(HotSwapMode mode)
	{
		try
		{
			HotSwapMethod hotSwapMethod = HotSwapPlan.Normalize(mode.Method);
			if (!HotSwapPlan.NeedsAgent(hotSwapMethod))
			{
				return;
			}
			bool flag;
			try
			{
				flag = Mutex.TryOpenExisting("Global\\MiamiGraphicsAgent_SingleInstance", out Mutex result);
				result?.Dispose();
			}
			catch (UnauthorizedAccessException)
			{
				flag = true;
			}
			if (!flag)
			{
				string processPath = Environment.ProcessPath;
				if (!string.IsNullOrEmpty(processPath))
				{
					Process.Start(new ProcessStartInfo(processPath)
					{
						Arguments = "--hotswap-agent",
						UseShellExecute = true
					});
					HotSwapLog.Write("лаунчер", $"старт: режим Rockstar включён (способ {(int)hotSwapMethod}), агента нет - поднят ({processPath})");
				}
			}
		}
		catch (Exception ex2)
		{
			HotSwapLog.Write("лаунчер", "старт: агента поднять не вышло (поднимется при входе в систему)", ex2);
		}
	}

	private static bool IsHotSwapAgentProcess(int pid)
	{
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher($"SELECT CommandLine FROM Win32_Process WHERE ProcessId = {pid}");
			using (ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectSearcher.Get().GetEnumerator())
			{
				if (managementObjectEnumerator.MoveNext())
				{
					if (!(managementObjectEnumerator.Current["CommandLine"] is string text))
					{
						return true;
					}
					return text.Contains("--hotswap-agent", StringComparison.OrdinalIgnoreCase) || text.Contains("--update-watch", StringComparison.OrdinalIgnoreCase);
				}
			}
			return true;
		}
		catch
		{
			return true;
		}
	}

	private void HookGlobalExceptionLogging()
	{
		DispatcherUnhandledException += (object _, DispatcherUnhandledExceptionEventArgs args) =>
		{
			SessionLog.Error("crash", "DispatcherUnhandledException", args.Exception);
			CrashReporter.ReportException("dispatcher", args.Exception, !args.Handled);
			ReportAppControlBlockIfAny(args.Exception);
		};
		AppDomain.CurrentDomain.UnhandledException += (object _, UnhandledExceptionEventArgs args) =>
		{
			SessionLog.Error("crash", $"AppDomain.UnhandledException (terminating={args.IsTerminating})", args.ExceptionObject as Exception);
			CrashReporter.ReportException("appdomain", args.ExceptionObject as Exception, args.IsTerminating);
			ReportAppControlBlockIfAny(args.ExceptionObject as Exception);
		};
		TaskScheduler.UnobservedTaskException += (object? _, UnobservedTaskExceptionEventArgs args) =>
		{
			SessionLog.Error("crash", "UnobservedTaskException", args.Exception);
			CrashReporter.ReportException("task", args.Exception, fatal: false);
			args.SetObserved();
		};
	}

	private static bool OwnAssembliesLoadable()
	{
		string[] looseOwnAssemblies = LooseOwnAssemblies;
		foreach (string text in looseOwnAssemblies)
		{
			try
			{
				Assembly.Load(new AssemblyName(text));
			}
			catch (Exception ex) when (AppControlPolicy.LooksBlocked(ex))
			{
				ReportAppControlBlockIfAny(ex);
				return false;
			}
			catch (Exception ex2)
			{
				try
				{
					SessionLog.Error("startup", "проверка сборки " + text + " не прошла", ex2);
				}
				catch
				{
				}
			}
		}
		return true;
	}

	private static void ReportAppControlBlockIfAny(Exception? ex)
	{
		try
		{
			if (AppControlPolicy.LooksBlocked(ex) && Interlocked.Exchange(ref _appControlReported, 1) == 0)
			{
				AppControlPolicy.Log("crash", ex);
				MessageBox.Show(AppControlPolicy.Explain(ex?.Message), "Miami Graphics", MessageBoxButton.OK, MessageBoxImage.Hand);
			}
		}
		catch
		{
		}
	}

	private static int RunElevatedBroker(string[] args)
	{
		try
		{
			if (!BrokerServer.TryParseArgs(args, out int parentPid, out string pipeName))
			{
				Log("негодные ключи командной строки - выходим");
				return 2;
			}
			BrokerServer.ExitReason exitReason = new BrokerServer(pipeName, parentPid, Environment.ProcessPath, BrokerOps.Default, Log).Run();
			Log($"помощник завершается: {exitReason}");
			bool flag = (uint)exitReason <= 1u;
			return (!flag) ? 1 : 0;
		}
		catch (Exception ex)
		{
			Log("помощник упал: " + ex.Message);
			return 1;
		}
		static void Log(string line)
		{
			BrokerLog.Write(line);
		}
	}

	private static bool IsRunningElevated()
	{
		try
		{
			using WindowsIdentity ntIdentity = WindowsIdentity.GetCurrent();
			return new WindowsPrincipal(ntIdentity).IsInRole(WindowsBuiltInRole.Administrator);
		}
		catch
		{
			return false;
		}
	}

	private static bool HasReentryFlag(string[] args)
	{
		return args.Any((string a) => string.Equals(a, "--elevated-reentry", StringComparison.Ordinal));
	}

	private static bool GtaPathRequiresElevation()
	{
		string text;
		try
		{
			Task<string> task = Task.Run(() => new HardwareLocator().FindGtaPath());
			text = (task.Wait(TimeSpan.FromSeconds(5.0)) ? task.Result : null);
		}
		catch
		{
			return false;
		}
		if (string.IsNullOrWhiteSpace(text))
		{
			return false;
		}
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
		string folderPath2 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
		if (!PathStartsWith(text, folderPath))
		{
			return PathStartsWith(text, folderPath2);
		}
		return true;
	}

	private static bool PathStartsWith(string path, string root)
	{
		if (string.IsNullOrWhiteSpace(root))
		{
			return false;
		}
		try
		{
			string text = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
			string text2 = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
			return text.StartsWith(text2 + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	private static bool TryRelaunchElevated()
	{
		try
		{
			string text = Process.GetCurrentProcess().MainModule?.FileName;
			if (string.IsNullOrWhiteSpace(text) || !File.Exists(text))
			{
				return false;
			}
			Process.Start(new ProcessStartInfo
			{
				FileName = text,
				Verb = "runas",
				UseShellExecute = true,
				Arguments = Environment.GetCommandLineArgs().Any(a => string.Equals(a, "--web", StringComparison.OrdinalIgnoreCase)) ? "--elevated-reentry --web" : "--elevated-reentry",
				WorkingDirectory = (Path.GetDirectoryName(text) ?? string.Empty)
			});
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	[DebuggerNonUserCode]
	[GeneratedCode("PresentationBuildTasks", "8.0.34.0")]
	public void InitializeComponent()
	{
		StartupUri = new Uri("MainWindow.xaml", UriKind.Relative);
	}

	[STAThread]
	[DebuggerNonUserCode]
	[GeneratedCode("PresentationBuildTasks", "8.0.34.0")]
	public static void Main()
	{
		App app = new App();
		app.InitializeComponent();
		app.Run();
	}
}
