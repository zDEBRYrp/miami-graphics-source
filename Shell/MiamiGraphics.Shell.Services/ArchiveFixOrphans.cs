using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using MiamiGraphics.Core.Injector;

namespace MiamiGraphics.Shell.Services;

public static class ArchiveFixOrphans
{
	public static List<int> Kill(string path)
	{
		List<int> list = new List<int>();
		if (ArchiveFixer.Running || !File.Exists(path))
		{
			return list;
		}
		try
		{
			string fullPath = Path.GetFullPath(ArchiveFixer.ResolveExePath());
			foreach (FileLockFinder.Locker locker in FileLockFinder.Scan(path).Lockers)
			{
				if (!locker.ProcessName.StartsWith("ArchiveFix", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				try
				{
					using Process process = Process.GetProcessById(locker.Pid);
					string text = process.MainModule?.FileName;
					if (text != null && string.Equals(Path.GetFullPath(text), fullPath, StringComparison.OrdinalIgnoreCase))
					{
						process.Kill(entireProcessTree: true);
						process.WaitForExit(5000);
						list.Add(locker.Pid);
						SessionLog.Info("lock", $"закрыт зависший ArchiveFix (PID {locker.Pid}), держал {Path.GetFileName(path)}");
					}
				}
				catch (Exception)
				{
				}
			}
		}
		catch (Exception)
		{
		}
		return list;
	}
}
