using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace MiamiGraphics.Installer.Services;

public sealed class UninstallPipeline
{
	private const string AppName = "Miami Graphics";

	private bool _rootTrusted;

	private readonly List<string> _rootNotes = new List<string>();

	private double _done;

	public string InstallRoot { get; }

	public bool WipeUserData { get; set; }

	public IReadOnlyList<(string Id, string LabelKey)> Plan { get; } = new (string, string)[3]
	{
		("stop", "step.stop"),
		("rm", "step.remove"),
		("clean", "step.final")
	};

	public event Action<string, string>? StepStarted;

	public event Action<double>? OverallProgress;

	public event Action<string>? DetailUpdated;

	public UninstallPipeline()
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		string defaultInstallRoot = InstallPipeline.DefaultInstallRoot;
		string text = Path.Combine(folderPath, "Miami Graphics");
		string text2 = DetectInstallRoot(_rootNotes) ?? (InstallRootGuard.IsPlausibleInstallRoot(defaultInstallRoot) ? defaultInstallRoot : null) ?? (InstallRootGuard.IsPlausibleInstallRoot(text) ? text : null);
		_rootTrusted = text2 != null;
		InstallRoot = ((text2 != null) ? InstallRootGuard.Normalize(text2) : defaultInstallRoot);
		_rootNotes.Add(_rootTrusted ? ("корень установки: " + InstallRoot) : "корень установки не найден или не прошёл проверку - файлы не удаляю");
	}

	private static string? DetectInstallRoot(List<string> notes)
	{
		string text = InstallRootGuard.ReadMachineInstallRoot();
		if (text != null)
		{
			if (InstallRootGuard.IsPlausibleInstallRoot(text, out string reason))
			{
				notes.Add("HKLM install root: " + text);
				return text;
			}
			notes.Add("HKLM install root rejected (" + reason + "): " + text);
		}
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\MiamiGraphics");
			if (!(registryKey?.GetValue("InstallLocation") is string text2) || string.IsNullOrWhiteSpace(text2) || !Directory.Exists(text2))
			{
				return null;
			}
			if (!InstallRootGuard.IsPlausibleInstallRoot(text2, out string reason2))
			{
				notes.Add("registry install root rejected (" + reason2 + "): " + text2);
				return null;
			}
			notes.Add("registry install root: " + text2);
			return text2;
		}
		catch (Exception ex)
		{
			notes.Add("registry probe failed: " + ex.Message);
			return null;
		}
	}

	public async Task RunAsync()
	{
		await Step("stop", Strings.T("step.stop"), 10, RunStopProcess);
		await Step("rm", Strings.T("step.remove"), 75, RunRemoveFiles);
		await Step("clean", Strings.T("step.final"), 15, RunCleanup);
	}

	private async Task Step(string id, string label, int weight, Func<Action<double>, Task> body)
	{
		StepStarted?.Invoke(id, label);
		double prev = _done;
		await body((double p) =>
		{
			OverallProgress?.Invoke(prev + (double)weight * p / 100.0);
		});
		_done += weight;
		OverallProgress?.Invoke(_done);
	}

	private async Task RunStopProcess(Action<double> progress)
	{
		progress(20.0);
		Process[] procs = Process.GetProcessesByName("Miami Graphics").Concat(Process.GetProcessesByName("MiamiGraphics.Shell")).ToArray();
		Process[] array = procs;
		foreach (Process process in array)
		{
			try
			{
				DetailUpdated?.Invoke(Strings.T("status.closingApp"));
				process.CloseMainWindow();
			}
			catch
			{
			}
		}
		if (procs.Length != 0)
		{
			await Task.Delay(2500);
		}
		array = procs;
		foreach (Process process2 in array)
		{
			try
			{
				if (!process2.HasExited)
				{
					process2.Kill(entireProcessTree: true);
				}
				process2.Dispose();
			}
			catch
			{
			}
		}
		progress(100.0);
	}

	private async Task RunRemoveFiles(Action<double> progress)
	{
		DetailUpdated?.Invoke(Strings.T("status.removingFiles"));
		string myExe = Process.GetCurrentProcess().MainModule?.FileName;
		foreach (string rootNote in _rootNotes)
		{
			StubLog.Line("[uninstall] " + rootNote);
		}
		await Task.Run(() =>
		{
			if (_rootTrusted && Directory.Exists(InstallRoot))
			{
				if (InstallRootGuard.IsPlausibleInstallRoot(InstallRoot, out string reason))
				{
					using (InstallRootGuard.RootPin rootPin = InstallRootGuard.TryPin(InstallRoot, out reason))
					{
						if (rootPin == null)
						{
							StubLog.Line("[uninstall] корень не пришпилился (" + reason + ") - файлы не удаляю: " + InstallRoot);
							_rootTrusted = false;
						}
						else
						{
							List<string> list = Directory.EnumerateFileSystemEntries(rootPin.Path, "*", SearchOption.TopDirectoryOnly).ToList();
							for (int i = 0; i < list.Count; i++)
							{
								string text2 = list[i];
								if (myExe == null || !string.Equals(text2, myExe, StringComparison.OrdinalIgnoreCase))
								{
									InstallRootGuard.DeleteTreeNoFollow(text2, (string m) =>
									{
										StubLog.Line("[uninstall] " + m);
									});
									progress((double)(i + 1) * 90.0 / (double)Math.Max(1, list.Count));
								}
							}
						}
						return;
					}
				}
				StubLog.Line("[uninstall] корень не прошёл повторную проверку (" + reason + ") - файлы не удаляю: " + InstallRoot);
				_rootTrusted = false;
			}
		});
		if (WipeUserData)
		{
			DetailUpdated?.Invoke(Strings.T("status.removingUserData"));
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
			string folderPath2 = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
			string tempPath = Path.GetTempPath();
			string[] array = new string[2] { "MiamiGraphics", "Miami Graphics" };
			foreach (string path in array)
			{
				string[] array2 = new string[3] { folderPath, folderPath2, tempPath };
				for (int num2 = 0; num2 < array2.Length; num2++)
				{
					string text = Path.Combine(array2[num2], path);
					if (Directory.Exists(text) && !string.Equals(text, InstallRoot, StringComparison.OrdinalIgnoreCase))
					{
						InstallRootGuard.DeleteTreeNoFollow(text, (string m) =>
						{
							StubLog.Line("[uninstall] wipe " + m);
						});
					}
				}
			}
		}
		progress(100.0);
	}

	private Task RunCleanup(Action<double> progress)
	{
		return Task.Run(() =>
		{
			DetailUpdated?.Invoke(Strings.T("status.cleaningUp"));
			try
			{
				string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
				string folderPath2 = Environment.GetFolderPath(Environment.SpecialFolder.StartMenu);
				string[] array = new string[2]
				{
					Path.Combine(folderPath, "Miami Graphics.lnk"),
					Path.Combine(folderPath2, "Programs", "Miami Graphics.lnk")
				};
				foreach (string path in array)
				{
					try
					{
						if (File.Exists(path))
						{
							File.Delete(path);
						}
					}
					catch
					{
					}
				}
			}
			catch (Exception)
			{
			}
			progress(50.0);
			try
			{
				using RegistryKey registryKey = Registry.CurrentUser;
				registryKey.DeleteSubKeyTree("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\MiamiGraphics", throwOnMissingSubKey: false);
			}
			catch (Exception)
			{
			}
			InstallRootGuard.DeleteMachineInstallRoot();
			progress(100.0);
			ScheduleSelfDelete();
		});
	}

	private void ScheduleSelfDelete()
	{
		try
		{
			if (!_rootTrusted)
			{
				return;
			}
			string text = Process.GetCurrentProcess().MainModule?.FileName;
			if (text == null)
			{
				return;
			}
			string text2 = InstallRootGuard.Normalize(InstallRoot);
			if (!InstallRootGuard.IsCmdSafePath(text2))
			{
				StubLog.Line("[uninstall] self-delete: недопустимый корень, пропускаю (" + text2 + ")");
				return;
			}
			bool flag = InstallRootGuard.IsCmdSafePath(text) && string.Equals(Path.GetDirectoryName(Path.GetFullPath(text)), text2, StringComparison.OrdinalIgnoreCase);
			bool flag2 = InstallRootGuard.IsTrustedWithoutMachineRecord(text2);
			string systemDirectory = Environment.SystemDirectory;
			string text3 = Path.Combine(systemDirectory, "timeout.exe");
			if (InstallRootGuard.IsCmdSafePath(text3))
			{
				string text4 = "\"" + text3 + "\" /t 1 /nobreak >nul" + (flag ? " & del /f /q \"%MG_UNINSTALL_SELF%\"" : "") + (flag2 ? " & rd /s /q \"%MG_UNINSTALL_ROOT%\"" : " & rd \"%MG_UNINSTALL_ROOT%\"");
				ProcessStartInfo processStartInfo = new ProcessStartInfo();
				processStartInfo.FileName = Path.Combine(systemDirectory, "cmd.exe");
				processStartInfo.Arguments = "/d /v:off /c \"" + text4 + "\"";
				processStartInfo.WorkingDirectory = systemDirectory;
				processStartInfo.CreateNoWindow = true;
				processStartInfo.UseShellExecute = false;
				processStartInfo.WindowStyle = ProcessWindowStyle.Hidden;
				processStartInfo.Environment["MG_UNINSTALL_SELF"] = (flag ? Path.GetFullPath(text) : "");
				processStartInfo.Environment["MG_UNINSTALL_ROOT"] = text2;
				Process.Start(processStartInfo);
			}
		}
		catch (Exception ex)
		{
			StubLog.Line("[uninstall] self-delete: " + ex.Message);
		}
	}
}
