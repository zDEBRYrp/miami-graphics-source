using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using MiamiGraphics.Core.I18n;
using Microsoft.Win32;

namespace MiamiGraphics.Shell.Services;

public static class ZapretIntegration
{
	public sealed record ApplyResult(bool Success, string? ErrorMessage, int DomainLinesAdded, int IpsetLinesAdded, string? ListsDir);

	public sealed record DetectResult(bool Installed, bool ConfiguredForUs, string? DetectedRoot);

	public sealed record RestartResult(bool Restarted, string? Message);

	public const string OurDomain = "miamigraphicsstorage.uk";

	public const string DbHost = "eu.miamigraphicsstorage.uk";

	public const string DbVpsIp = "146.103.42.63/32";

	public static readonly string[] CloudflareRanges = new string[15]
	{
		"103.21.244.0/22", "103.22.200.0/22", "103.31.4.0/22", "104.16.0.0/13", "104.24.0.0/14", "108.162.192.0/18", "131.0.72.0/22", "141.101.64.0/18", "162.158.0.0/15", "172.64.0.0/13",
		"173.245.48.0/20", "188.114.96.0/20", "190.93.240.0/20", "197.234.240.0/22", "198.41.128.0/17"
	};

	public static ApplyResult ApplyWhitelist(string zapretRootPath)
	{
		if (string.IsNullOrWhiteSpace(zapretRootPath))
		{
			return new ApplyResult(Success: false, Loc.T("zapret.pathNotSet"), 0, 0, null);
		}
		if (!Directory.Exists(zapretRootPath))
		{
			return new ApplyResult(Success: false, Loc.T("zapret.folderNotFound", ("path", zapretRootPath)), 0, 0, null);
		}
		string text = Path.Combine(zapretRootPath, "lists");
		if (!Directory.Exists(text))
		{
			return new ApplyResult(Success: false, Loc.T("zapret.listsDirMissing", ("path", zapretRootPath)), 0, 0, null);
		}
		try
		{
			string path = Path.Combine(text, "list-general-user.txt");
			string path2 = Path.Combine(text, "ipset-all.txt");
			int num = EnsureLineInFile(path, "miamigraphicsstorage.uk");
			num += EnsureLineInFile(path, "eu.miamigraphicsstorage.uk");
			int num2 = EnsureLinesInFile(path2, CloudflareRanges);
			num2 += EnsureLineInFile(path2, "146.103.42.63/32");
			return new ApplyResult(Success: true, null, num, num2, text);
		}
		catch (Exception ex)
		{
			return new ApplyResult(Success: false, Loc.T("zapret.writeError", ("reason", ex.Message)), 0, 0, text);
		}
	}

	public static bool IsInstalledAt(string? zapretRootPath)
	{
		if (string.IsNullOrWhiteSpace(zapretRootPath))
		{
			return false;
		}
		try
		{
			return File.Exists(Path.Combine(Path.Combine(zapretRootPath, "lists"), "list-general-user.txt"));
		}
		catch
		{
			return false;
		}
	}

	public static bool IsConfiguredForUs(string? zapretRootPath)
	{
		if (string.IsNullOrWhiteSpace(zapretRootPath))
		{
			return false;
		}
		try
		{
			string path = Path.Combine(zapretRootPath, "lists", "list-general-user.txt");
			if (!File.Exists(path))
			{
				return false;
			}
			return File.ReadLines(path).Any((string l) => string.Equals(l.Trim(), "miamigraphicsstorage.uk", StringComparison.OrdinalIgnoreCase));
		}
		catch
		{
			return false;
		}
	}

	public static string? DetectZapretRootFromRegistry()
	{
		string[] array = new string[4] { "WinDivert", "WinDivert14", "WinDivert1.4", "windivert" };
		foreach (string text in array)
		{
			try
			{
				using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\" + text);
				if (registryKey?.GetValue("ImagePath") is string imagePath)
				{
					string text2 = ZapretRootFromImagePath(imagePath);
					if (text2 != null)
					{
						return text2;
					}
				}
			}
			catch
			{
			}
		}
		return null;
	}

	private static string? ZapretRootFromImagePath(string? imagePath)
	{
		if (string.IsNullOrWhiteSpace(imagePath))
		{
			return null;
		}
		string text = imagePath.Trim().Trim('"');
		if (text.StartsWith("\\??\\", StringComparison.Ordinal))
		{
			text = text.Substring(4);
		}
		try
		{
			string directoryName = Path.GetDirectoryName(text);
			if (string.IsNullOrEmpty(directoryName))
			{
				return null;
			}
			string text2 = (string.Equals(Path.GetFileName(directoryName), "bin", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(directoryName) : directoryName);
			return (!string.IsNullOrEmpty(text2) && Directory.Exists(text2)) ? text2 : null;
		}
		catch
		{
			return null;
		}
	}

	public static bool IsWinwsRunning()
	{
		try
		{
			Process[] processesByName = Process.GetProcessesByName("winws");
			try
			{
				return processesByName.Length != 0;
			}
			finally
			{
				Process[] array = processesByName;
				for (int i = 0; i < array.Length; i++)
				{
					array[i].Dispose();
				}
			}
		}
		catch
		{
			return false;
		}
	}

	public static DetectResult Detect(string? fallbackPath)
	{
		string text = DetectZapretRootFromRegistry();
		bool flag = text != null;
		if (text == null && IsInstalledAt(fallbackPath))
		{
			text = fallbackPath;
		}
		return new DetectResult(ConfiguredForUs: IsConfiguredForUs(text) && IsWinwsRunning(), Installed: flag || IsInstalledAt(text), DetectedRoot: text);
	}

	public static RestartResult RestartRunning(string zapretRootPath)
	{
		List<(int, string, string)> list;
		try
		{
			list = QueryWinws();
		}
		catch (Exception ex)
		{
			return new RestartResult(Restarted: false, Loc.T("zapret.queryProcessesFailed", ("reason", ex.Message)));
		}
		if (list.Count == 0)
		{
			return new RestartResult(Restarted: false, Loc.T("zapret.winwsNotRunning"));
		}
		(int, string, string) tuple = list.FirstOrDefault(((int Pid, string Exe, string Cmd) p) => !string.IsNullOrWhiteSpace(p.Exe) && !string.IsNullOrWhiteSpace(p.Cmd));
		if (tuple.Item2 == null || tuple.Item3 == null)
		{
			return new RestartResult(Restarted: false, Loc.T("zapret.cannotReadCommandLine"));
		}
		string item = tuple.Item2;
		if (!IsInsideZapretRoot(item, zapretRootPath))
		{
			return new RestartResult(Restarted: false, Loc.T("zapret.cannotReadCommandLine"));
		}
		string arguments = StripLeadingExe(tuple.Item3, item);
		string workingDirectory = Path.GetDirectoryName(item) ?? Environment.CurrentDirectory;
		foreach (var item2 in list)
		{
			try
			{
				using Process process = Process.GetProcessById(item2.Item1);
				process.Kill(entireProcessTree: true);
				process.WaitForExit(4000);
			}
			catch
			{
			}
		}
		try
		{
			Process.Start(new ProcessStartInfo
			{
				FileName = item,
				Arguments = arguments,
				WorkingDirectory = workingDirectory,
				UseShellExecute = false,
				CreateNoWindow = true
			});
		}
		catch (Exception ex2)
		{
			return new RestartResult(Restarted: false, Loc.T("zapret.stoppedButRelaunchFailed", ("reason", ex2.Message)));
		}
		for (int num = 0; num < 10; num++)
		{
			Thread.Sleep(400);
			try
			{
				if (QueryWinws().Count > 0)
				{
					return new RestartResult(Restarted: true, null);
				}
			}
			catch
			{
				break;
			}
		}
		return new RestartResult(Restarted: false, Loc.T("zapret.relaunchedButNotUp"));
	}

	private static bool IsInsideZapretRoot(string exe, string zapretRootPath)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(zapretRootPath) || !Path.IsPathFullyQualified(exe))
			{
				return false;
			}
			if (!string.Equals(Path.GetFileName(exe), "winws.exe", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			string value = Path.GetFullPath(zapretRootPath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
			return Path.GetFullPath(exe).StartsWith(value, StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	private static List<(int Pid, string? Exe, string? Cmd)> QueryWinws()
	{
		using Process process = Process.Start(new ProcessStartInfo
		{
			FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			CreateNoWindow = true,
			ArgumentList = { "-NoProfile", "-NonInteractive", "-Command", "Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'winws.exe' } | Select-Object ProcessId,ExecutablePath,CommandLine | ConvertTo-Json -Compress" }
		});
		string text = process.StandardOutput.ReadToEnd();
		process.WaitForExit(8000);
		List<(int, string?, string?)> list = new List<(int, string, string)>();
		string text2 = text.Trim();
		if (string.IsNullOrEmpty(text2))
		{
			return list;
		}
		using (JsonDocument jsonDocument = JsonDocument.Parse(text2))
		{
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item3 in rootElement.EnumerateArray())
				{
					Add(item3);
				}
			}
			else if (rootElement.ValueKind == JsonValueKind.Object)
			{
				Add(rootElement);
			}
			return list;
		}
		void Add(JsonElement el)
		{
			int num = ((el.TryGetProperty("ProcessId", out var value) && value.TryGetInt32(out var value2)) ? value2 : 0);
			string item = (el.TryGetProperty("ExecutablePath", out var value3) ? value3.GetString() : null);
			string item2 = (el.TryGetProperty("CommandLine", out var value4) ? value4.GetString() : null);
			if (num != 0)
			{
				list.Add((num, item, item2));
			}
		}
	}

	private static string StripLeadingExe(string commandLine, string exePath)
	{
		string text = commandLine.TrimStart();
		string text2;
		int num2;
		if (text.StartsWith('"'))
		{
			int num = text.IndexOf('"', 1);
			if (num < 0)
			{
				return "";
			}
			text2 = text;
			num2 = num + 1;
			return text2.Substring(num2, text2.Length - num2).TrimStart();
		}
		string fileName = Path.GetFileName(exePath);
		int num3 = text.IndexOf(fileName, StringComparison.OrdinalIgnoreCase);
		if (num3 >= 0)
		{
			int num4 = num3 + fileName.Length;
			if (num4 >= text.Length)
			{
				return "";
			}
			text2 = text;
			num2 = num4;
			return text2.Substring(num2, text2.Length - num2).TrimStart();
		}
		int num5 = text.IndexOf(' ');
		if (num5 < 0)
		{
			return "";
		}
		text2 = text;
		num2 = num5 + 1;
		return text2.Substring(num2, text2.Length - num2).TrimStart();
	}

	private static int EnsureLineInFile(string path, string line)
	{
		string[] array = (File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>());
		if (array.Any((string l) => string.Equals(l.Trim(), line, StringComparison.OrdinalIgnoreCase)))
		{
			return 0;
		}
		string text = ((array.Length != 0 && !string.IsNullOrEmpty(array[^1]) && !File.ReadAllText(path).EndsWith("\n")) ? Environment.NewLine : string.Empty);
		File.AppendAllText(path, text + line + Environment.NewLine);
		return 1;
	}

	private static int EnsureLinesInFile(string path, string[] lines)
	{
		IEnumerable<string> collection;
		if (!File.Exists(path))
		{
			IEnumerable<string> enumerable = Array.Empty<string>();
			collection = enumerable;
		}
		else
		{
			collection = from l in File.ReadAllLines(path)
				select l.Trim();
		}
		HashSet<string> existing = new HashSet<string>(collection, StringComparer.OrdinalIgnoreCase);
		List<string> list = lines.Where((string l) => !existing.Contains(l.Trim())).ToList();
		if (list.Count == 0)
		{
			return 0;
		}
		string text = ((File.Exists(path) && new FileInfo(path).Length > 0 && !File.ReadAllText(path).EndsWith("\n")) ? Environment.NewLine : string.Empty);
		File.AppendAllText(path, text + string.Join(Environment.NewLine, list) + Environment.NewLine);
		return list.Count;
	}
}
