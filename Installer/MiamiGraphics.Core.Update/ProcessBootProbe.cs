using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace MiamiGraphics.Core.Update;

public sealed class ProcessBootProbe : IBootProbe, IDisposable
{
	private readonly string _exePath;

	private readonly Process? _watched;

	private readonly string? _bootOkPath;

	public int? ExitCode
	{
		get
		{
			try
			{
				Process watched = _watched;
				return (watched != null && watched.HasExited) ? new int?(_watched.ExitCode) : ((int?)null);
			}
			catch
			{
				return null;
			}
		}
	}

	public ProcessBootProbe(string appDir, int? pid, string? bootOkPath = null)
	{
		_exePath = Path.GetFullPath(Path.Combine(appDir, "Miami Graphics.exe"));
		_bootOkPath = bootOkPath;
		if (!pid.HasValue)
		{
			return;
		}
		int valueOrDefault = pid.GetValueOrDefault();
		if (valueOrDefault > 0)
		{
			try
			{
				_watched = Process.GetProcessById(valueOrDefault);
			}
			catch
			{
				_watched = null;
			}
		}
	}

	public BootTrial.BootOk? ReadBootOk()
	{
		return BootTrial.ReadBootOk(_bootOkPath);
	}

	public (bool Alive, bool Responding) Observe()
	{
		bool item = false;
		bool item2 = true;
		try
		{
			if (_watched != null && !_watched.HasExited)
			{
				item = true;
				_watched.Refresh();
				if (_watched.MainWindowHandle != IntPtr.Zero && !_watched.Responding)
				{
					item2 = false;
				}
			}
		}
		catch
		{
		}
		foreach (Process item3 in NewVersionProcesses())
		{
			using (item3)
			{
				try
				{
					if (item3.MainWindowHandle != IntPtr.Zero)
					{
						item = true;
						if (!item3.Responding)
						{
							item2 = false;
						}
					}
				}
				catch
				{
				}
			}
		}
		return (Alive: item, Responding: item2);
	}

	public void KillNew()
	{
		try
		{
			Process watched = _watched;
			if (watched != null && !watched.HasExited)
			{
				_watched.Kill(entireProcessTree: true);
			}
		}
		catch
		{
		}
		foreach (Process item in NewVersionProcesses())
		{
			using (item)
			{
				try
				{
					item.Kill(entireProcessTree: true);
					item.WaitForExit(3000);
				}
				catch
				{
				}
			}
		}
	}

	private IEnumerable<Process> NewVersionProcesses()
	{
		int self = Environment.ProcessId;
		Process[] processesByName = Process.GetProcessesByName("Miami Graphics");
		foreach (Process process in processesByName)
		{
			string text = null;
			try
			{
				if (process.Id != self)
				{
					text = process.MainModule?.FileName;
				}
			}
			catch
			{
			}
			if (text != null && string.Equals(Path.GetFullPath(text), _exePath, StringComparison.OrdinalIgnoreCase))
			{
				yield return process;
			}
			else
			{
				process.Dispose();
			}
		}
	}

	public void Dispose()
	{
		_watched?.Dispose();
	}
}
