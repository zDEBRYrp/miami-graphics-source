using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace MiamiGraphics.Installer.Services;

public static class ZapretManager
{
	public const string OurDomain = "miamigraphicsstorage.uk";

	private static readonly string[] OurHosts = new string[2] { "miamigraphicsstorage.uk", "eu.miamigraphicsstorage.uk" };

	private const string EuVpsIp = "146.103.42.63/32";

	public const string BundledVersion = "1.9.9d";

	public const string DefaultInstallDir = "C:\\Zapret";

	private static readonly string[] ZipMirrors = new string[4] { "https://ru.miamigraphicsstorage.uk/releases/zapret_9adb0a4182f8d185_v1.9.9d.zip", "https://miamigraphicsstorage.uk/releases/zapret_9adb0a4182f8d185_v1.9.9d.zip", "https://cdn.miamigraphicsstorage.uk/releases/zapret_9adb0a4182f8d185_v1.9.9d.zip", "https://github.com/Flowseal/zapret-discord-youtube/releases/download/1.9.9d/zapret-discord-youtube-1.9.9d.zip" };

	private static readonly string[] CloudflareRanges = new string[15]
	{
		"103.21.244.0/22", "103.22.200.0/22", "103.31.4.0/22", "104.16.0.0/13", "104.24.0.0/14", "108.162.192.0/18", "131.0.72.0/22", "141.101.64.0/18", "162.158.0.0/15", "172.64.0.0/13",
		"173.245.48.0/20", "188.114.96.0/20", "190.93.240.0/20", "197.234.240.0/22", "198.41.128.0/17"
	};

	private static string CmdExe => Path.Combine(Environment.SystemDirectory, "cmd.exe");

	private static string NetExe => Path.Combine(Environment.SystemDirectory, "net.exe");

	public static async Task EnsureAsync(string? preferredDir, Action<string>? detail, Action<double>? progress = null)
	{
		string text = DetectRootFromRegistry();
		if (text != null)
		{
			if (!File.Exists(Path.Combine(text, "general.bat")) && !File.Exists(Path.Combine(text, "service.bat")) && !Directory.Exists(Path.Combine(text, "lists")) && !File.Exists(Path.Combine(text, "bin", "winws.exe")))
			{
				progress?.Invoke(100.0);
				return;
			}
			detail?.Invoke(Strings.T("zapret.checking"));
			RepairPriorDamage(text);
			ApplyOurEntries(text);
			progress?.Invoke(100.0);
		}
		else
		{
			string text2 = (string.IsNullOrWhiteSpace(preferredDir) ? "C:\\Zapret" : preferredDir);
			detail?.Invoke(Strings.T("zapret.installingTo", ("dir", text2)));
			await FreshInstallAsync(text2, detail, progress).ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	private static async Task WithCreep(double from, double to, Action<double>? progress, Func<Task> body)
	{
		progress?.Invoke(from);
		CancellationTokenSource cts = new CancellationTokenSource();
		try
		{
			Task creep = Task.Run(async () =>
			{
				double v = from;
				while (!cts.IsCancellationRequested && v < to - 0.5)
				{
					v += (to - v) * 0.06 + 0.2;
					progress?.Invoke(Math.Min(v, to));
					try
					{
						await Task.Delay(500, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch
					{
					}
				}
			});
			try
			{
				await body().ConfigureAwait(continueOnCapturedContext: false);
			}
			finally
			{
				cts.Cancel();
				try
				{
					await creep.ConfigureAwait(continueOnCapturedContext: false);
				}
				catch
				{
				}
				progress?.Invoke(to);
			}
		}
		finally
		{
			if (cts != null)
			{
				((IDisposable)cts).Dispose();
			}
		}
	}

	private static async Task FreshInstallAsync(string dir, Action<string>? detail, Action<double>? progress)
	{
		Directory.CreateDirectory(dir);
		string zip = Path.Combine(Path.GetTempPath(), "miami_zapret.zip");
		detail?.Invoke(Strings.T("zapret.downloading"));
		if (!(await DownloadZipAsync(zip, (double dp) =>
		{
			progress?.Invoke(dp * 0.55);
		}, detail).ConfigureAwait(continueOnCapturedContext: false)))
		{
			return;
		}
		progress?.Invoke(58.0);
		detail?.Invoke(Strings.T("zapret.extracting"));
		ExtractInto(zip, dir);
		TryDelete(zip);
		SanitizeBats(dir);
		ApplyOurEntries(dir);
		progress?.Invoke(64.0);
		detail?.Invoke(Strings.T("zapret.starting"));
		await WithCreep(64.0, 96.0, progress, () => Task.Run(() =>
		{
			StartGeneral(dir);
		})).ConfigureAwait(continueOnCapturedContext: false);
		await Task.Delay(1500).ConfigureAwait(continueOnCapturedContext: false);
		progress?.Invoke(100.0);
	}

	private static async Task UpdateInPlaceAsync(string root, Action<string>? detail, Action<double>? progress)
	{
		string listsDir = Path.Combine(root, "lists");
		string[] oldUserList = ReadLinesSafe(Path.Combine(listsDir, "list-general-user.txt"));
		string[] oldIpset = ReadLinesSafe(Path.Combine(listsDir, "ipset-all.txt"));
		string zip = Path.Combine(Path.GetTempPath(), "miami_zapret.zip");
		detail?.Invoke(Strings.T("zapret.downloadingUpdate"));
		if (!(await DownloadZipAsync(zip, (double dp) =>
		{
			progress?.Invoke(dp * 0.5);
		}, detail).ConfigureAwait(continueOnCapturedContext: false)))
		{
			return;
		}
		progress?.Invoke(55.0);
		detail?.Invoke(Strings.T("zapret.updatingInPlace"));
		ExtractInto(zip, root);
		TryDelete(zip);
		SanitizeBats(root);
		detail?.Invoke(Strings.T("zapret.restoringLists"));
		MergeUnion(Path.Combine(listsDir, "list-general-user.txt"), oldUserList);
		MergeUnion(Path.Combine(listsDir, "ipset-all.txt"), oldIpset);
		ApplyOurEntries(root);
		progress?.Invoke(60.0);
		detail?.Invoke(Strings.T("zapret.restarting"));
		await WithCreep(60.0, 96.0, progress, () => Task.Run(() =>
		{
			RestartZapret(root, detail);
		})).ConfigureAwait(continueOnCapturedContext: false);
		progress?.Invoke(100.0);
	}

	public static string? DetectRootFromRegistry()
	{
		string[] array = new string[4] { "WinDivert", "WinDivert14", "WinDivert1.4", "windivert" };
		foreach (string text in array)
		{
			try
			{
				using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\" + text);
				if (registryKey?.GetValue("ImagePath") is string img)
				{
					string text2 = RootFromImagePath(img);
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
		try
		{
			using RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services");
			if (registryKey2 != null)
			{
				array = registryKey2.GetSubKeyNames();
				foreach (string name in array)
				{
					try
					{
						using RegistryKey registryKey3 = registryKey2.OpenSubKey(name);
						if (!(registryKey3?.GetValue("ImagePath") is string text3))
						{
							continue;
						}
						string text4 = text3.ToLowerInvariant();
						if (text4.Contains("winws") || text4.Contains("windivert"))
						{
							string text5 = RootFromImagePath(text3);
							if (text5 != null)
							{
								return text5;
							}
						}
					}
					catch
					{
					}
				}
			}
		}
		catch (Exception)
		{
		}
		return null;
	}

	private static string? RootFromImagePath(string? img)
	{
		if (string.IsNullOrWhiteSpace(img))
		{
			return null;
		}
		string text = img.Trim();
		if (text.StartsWith("\\??\\", StringComparison.Ordinal))
		{
			text = text.Substring(4);
		}
		string path;
		if (text.StartsWith("\""))
		{
			int num = text.IndexOf('"', 1);
			path = ((num > 0) ? text.Substring(1, num - 1) : text.Trim('"'));
		}
		else
		{
			int num2 = -1;
			string[] array = new string[2] { ".exe", ".sys" };
			foreach (string text2 in array)
			{
				int num3 = text.IndexOf(text2 + " ", StringComparison.OrdinalIgnoreCase);
				if (num3 >= 0)
				{
					num2 = num3 + text2.Length;
					break;
				}
			}
			path = ((num2 > 0) ? text.Substring(0, num2) : text);
		}
		try
		{
			string directoryName = Path.GetDirectoryName(path);
			if (string.IsNullOrEmpty(directoryName))
			{
				return null;
			}
			string text3 = (string.Equals(Path.GetFileName(directoryName), "bin", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(directoryName) : directoryName);
			return (!string.IsNullOrEmpty(text3) && Directory.Exists(text3)) ? text3 : null;
		}
		catch
		{
			return null;
		}
	}

	public static string? ReadInstalledVersion(string root)
	{
		try
		{
			string path = Path.Combine(root, ".service", "version.txt");
			if (!File.Exists(path))
			{
				return null;
			}
			string text = File.ReadAllText(path).Trim();
			return string.IsNullOrWhiteSpace(text) ? null : text;
		}
		catch
		{
			return null;
		}
	}

	public static int CompareVersions(string left, string right)
	{
		(int[], string) tuple = Parse(left);
		(int[], string) tuple2 = Parse(right);
		int num = Math.Max(tuple.Item1.Length, tuple2.Item1.Length);
		for (int i = 0; i < num; i++)
		{
			int num2 = ((i < tuple.Item1.Length) ? tuple.Item1[i] : 0);
			int num3 = ((i < tuple2.Item1.Length) ? tuple2.Item1[i] : 0);
			if (num2 != num3)
			{
				return num2.CompareTo(num3);
			}
		}
		return string.Compare(tuple.Item2, tuple2.Item2, StringComparison.OrdinalIgnoreCase);
		static (int[] nums, string suf) Parse(string s)
		{
			string text = new string(s.TakeWhile((char c) => char.IsDigit(c) || c == '.').ToArray());
			string item = s.Substring(text.Length);
			return (nums: (from x in text.Split('.', StringSplitOptions.RemoveEmptyEntries)
				select int.TryParse(x, out var result) ? result : 0).ToArray(), suf: item);
		}
	}

	private static async Task<bool> DownloadZipAsync(string dest, Action<double>? progress, Action<string>? detail)
	{
		for (int mi = 0; mi < ZipMirrors.Length; mi++)
		{
			string requestUri = ZipMirrors[mi];
			try
			{
				using HttpClient http = new HttpClient(new FragmentingHttpHandler(), disposeHandler: true)
				{
					Timeout = TimeSpan.FromSeconds(60.0)
				};
				http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "MiamiGraphicsInstaller");
				using HttpResponseMessage resp = await http.GetAsync(requestUri, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(continueOnCapturedContext: false);
				if (!resp.IsSuccessStatusCode)
				{
					continue;
				}
				long total = resp.Content.Headers.ContentLength ?? (-1);
				await using (Stream nets = await resp.Content.ReadAsStreamAsync().ConfigureAwait(continueOnCapturedContext: false))
				{
					await using FileStream f = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
					byte[] buf = new byte[65536];
					long done = 0L;
					Stopwatch sw = Stopwatch.StartNew();
					long lastMs = 0L;
					while (true)
					{
						int num;
						int read = (num = await nets.ReadAsync(buf).ConfigureAwait(continueOnCapturedContext: false));
						if (num <= 0)
						{
							break;
						}
						await f.WriteAsync(buf.AsMemory(0, read)).ConfigureAwait(continueOnCapturedContext: false);
						done += read;
						if (sw.ElapsedMilliseconds - lastMs > 150)
						{
							double num2 = (double)done / 1024.0 / 1024.0 / Math.Max(0.001, (double)sw.ElapsedMilliseconds / 1000.0);
							if (total > 0)
							{
								double num3 = (double)done * 100.0 / (double)total;
								progress?.Invoke(num3);
								detail?.Invoke(Strings.T("zapret.downloadingPct", ("pct", (int)num3), ("speed", num2.ToString("F1"))));
							}
							else
							{
								detail?.Invoke(Strings.T("zapret.downloadingKb", ("kb", done / 1024), ("speed", num2.ToString("F1"))));
							}
							lastMs = sw.ElapsedMilliseconds;
						}
					}
					await f.FlushAsync().ConfigureAwait(continueOnCapturedContext: false);
				}
				long length = new FileInfo(dest).Length;
				if (total > 0 && length != total)
				{
					if (mi + 1 < ZipMirrors.Length)
					{
						detail?.Invoke(Strings.T("zapret.brokenArchive"));
					}
				}
				else if (length > 100000)
				{
					if (IsValidZip(dest))
					{
						return true;
					}
					if (mi + 1 < ZipMirrors.Length)
					{
						detail?.Invoke(Strings.T("zapret.brokenArchive"));
					}
				}
			}
			catch (Exception)
			{
				if (mi + 1 < ZipMirrors.Length)
				{
					detail?.Invoke(Strings.T("zapret.fallbackServer"));
				}
			}
		}
		return false;
	}

	private static bool IsValidZip(string path)
	{
		try
		{
			using ZipArchive zipArchive = ZipFile.OpenRead(path);
			return zipArchive.Entries.Count > 0;
		}
		catch
		{
			return false;
		}
	}

	private static void ExtractInto(string zipPath, string targetDir)
	{
		using ZipArchive zipArchive = ZipFile.OpenRead(zipPath);
		string text = null;
		bool flag = true;
		foreach (ZipArchiveEntry entry in zipArchive.Entries)
		{
			string text2 = entry.FullName.Replace('\\', '/').Split('/')[0];
			if (text == null)
			{
				text = text2;
			}
			else if (!string.Equals(text, text2, StringComparison.OrdinalIgnoreCase))
			{
				flag = false;
				break;
			}
		}
		string text3 = ((flag && !string.IsNullOrEmpty(text)) ? (text + "/") : null);
		string fullPath = Path.GetFullPath(targetDir);
		foreach (ZipArchiveEntry entry2 in zipArchive.Entries)
		{
			string text4 = entry2.FullName.Replace('\\', '/');
			if (text3 != null && text4.StartsWith(text3, StringComparison.OrdinalIgnoreCase))
			{
				text4 = text4.Substring(text3.Length);
			}
			if (string.IsNullOrEmpty(text4))
			{
				continue;
			}
			string fullPath2 = Path.GetFullPath(Path.Combine(targetDir, text4));
			if (fullPath2 != fullPath && !fullPath2.StartsWith(fullPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
			{
				throw new IOException(Strings.T("err.archiveEntryOutside", ("entry", entry2.FullName)));
			}
			if (text4.EndsWith("/"))
			{
				Directory.CreateDirectory(fullPath2);
				continue;
			}
			string directoryName = Path.GetDirectoryName(fullPath2);
			if (directoryName != null)
			{
				Directory.CreateDirectory(directoryName);
			}
			try
			{
				entry2.ExtractToFile(fullPath2, overwrite: true);
			}
			catch (Exception)
			{
			}
		}
	}

	private static void SanitizeBats(string root)
	{
		try
		{
			foreach (string item in Directory.EnumerateFiles(root, "*.bat", SearchOption.AllDirectories))
			{
				try
				{
					string[] array = File.ReadAllLines(item);
					bool flag = false;
					for (int i = 0; i < array.Length; i++)
					{
						string text = array[i];
						string text2 = text.TrimStart().ToLowerInvariant();
						if (!text2.StartsWith("rem") && !text2.StartsWith("::") && (text2.Contains("start ") || text2.Contains("start\"") || text2.Contains("explorer")) && (text2.Contains("http://") || text2.Contains("https://")))
						{
							array[i] = "rem [miami-silent] " + text;
							flag = true;
						}
					}
					if (flag)
					{
						File.WriteAllLines(item, array);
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
	}

	private static void RepairPriorDamage(string root)
	{
		try
		{
			if (new DirectoryInfo(root).Parent == null)
			{
				return;
			}
			Stopwatch stopwatch = Stopwatch.StartNew();
			int num = 0;
			foreach (string item in Directory.EnumerateFiles(root, "*.bat", SearchOption.AllDirectories))
			{
				if (++num > 2000 || stopwatch.Elapsed > TimeSpan.FromSeconds(10.0))
				{
					break;
				}
				try
				{
					string text = File.ReadAllText(item);
					if (text.Contains("[miami-silent]"))
					{
						string contents = Regex.Replace(text, "(?m)^(\\s*)rem \\[miami-silent\\] ", "$1");
						File.WriteAllText(item, contents);
					}
				}
				catch (Exception)
				{
				}
			}
			string path = Path.Combine(root, "lists", "ipset-all.txt");
			if (File.Exists(path))
			{
				string[] array = File.ReadAllLines(path);
				string[] array2 = array.Where((string l) => l.Trim() != "179.43.141.202").ToArray();
				if (array2.Length != array.Length)
				{
					File.WriteAllLines(path, array2);
				}
			}
		}
		catch (Exception)
		{
		}
	}

	private static void ApplyOurEntries(string root)
	{
		try
		{
			string text = Path.Combine(root, "lists");
			if (!Directory.Exists(text))
			{
				Directory.CreateDirectory(text);
			}
			string path = Path.Combine(text, "list-general-user.txt");
			string[] ourHosts = OurHosts;
			foreach (string line in ourHosts)
			{
				EnsureLine(path, line);
			}
			string path2 = Path.Combine(text, "ipset-all.txt");
			EnsureLines(path2, CloudflareRanges);
			EnsureLine(path2, "146.103.42.63/32");
		}
		catch (Exception)
		{
		}
	}

	private static void MergeUnion(string path, string[] oldLines)
	{
		if (oldLines.Length == 0)
		{
			return;
		}
		try
		{
			HashSet<string> have = new HashSet<string>(from l in ReadLinesSafe(path)
				select l.Trim(), StringComparer.OrdinalIgnoreCase);
			string[] array = oldLines.Where((string l) => !string.IsNullOrWhiteSpace(l) && !have.Contains(l.Trim())).ToArray();
			if (array.Length != 0)
			{
				string text = ((File.Exists(path) && new FileInfo(path).Length > 0 && !File.ReadAllText(path).EndsWith("\n")) ? Environment.NewLine : "");
				File.AppendAllText(path, text + string.Join(Environment.NewLine, array) + Environment.NewLine);
			}
		}
		catch (Exception)
		{
		}
	}

	private static string[] ReadLinesSafe(string path)
	{
		try
		{
			return File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>();
		}
		catch
		{
			return Array.Empty<string>();
		}
	}

	private static void EnsureLine(string path, string line)
	{
		string[] array = ReadLinesSafe(path);
		if (!array.Any((string l) => string.Equals(l.Trim(), line, StringComparison.OrdinalIgnoreCase)))
		{
			string text = ((array.Length != 0 && File.Exists(path) && !File.ReadAllText(path).EndsWith("\n")) ? Environment.NewLine : "");
			File.AppendAllText(path, text + line + Environment.NewLine);
		}
	}

	private static void EnsureLines(string path, string[] lines)
	{
		HashSet<string> have = new HashSet<string>(from l in ReadLinesSafe(path)
			select l.Trim(), StringComparer.OrdinalIgnoreCase);
		string[] array = lines.Where((string l) => !have.Contains(l.Trim())).ToArray();
		if (array.Length != 0)
		{
			string text = ((File.Exists(path) && new FileInfo(path).Length > 0 && !File.ReadAllText(path).EndsWith("\n")) ? Environment.NewLine : "");
			File.AppendAllText(path, text + string.Join(Environment.NewLine, array) + Environment.NewLine);
		}
	}

	private static void InstallService(string root, Action<string>? detail)
	{
		string text = Path.Combine(root, "service.bat");
		if (!File.Exists(text))
		{
			StartGeneral(root);
			return;
		}
		try
		{
			Process process = Process.Start(new ProcessStartInfo
			{
				FileName = CmdExe,
				Arguments = "/d /c \"\"" + text + "\"\"",
				WorkingDirectory = root,
				UseShellExecute = false,
				RedirectStandardInput = true,
				CreateNoWindow = true
			});
			if (process == null)
			{
				StartGeneral(root);
				return;
			}
			StreamWriter standardInput = process.StandardInput;
			standardInput.WriteLine("1");
			standardInput.WriteLine("3");
			standardInput.WriteLine("");
			standardInput.WriteLine("");
			standardInput.WriteLine("0");
			try
			{
				standardInput.Close();
			}
			catch
			{
			}
			if (process.WaitForExit(40000))
			{
				return;
			}
			try
			{
				process.Kill(entireProcessTree: true);
			}
			catch
			{
			}
		}
		catch (Exception)
		{
			StartGeneral(root);
		}
	}

	private static void RestartZapret(string root, Action<string>? detail)
	{
		string text = FindZapretServiceName(root);
		if (text != null)
		{
			try
			{
				RunHidden(CmdExe, $"/d /c {NetExe} stop \"{text}\" & {NetExe} start \"{text}\"", 20000);
				return;
			}
			catch (Exception)
			{
			}
		}
		KillWinws();
		StartGeneral(root);
	}

	private static string? FindZapretServiceName(string root)
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services");
			if (registryKey == null)
			{
				return null;
			}
			string value = root.ToLowerInvariant();
			string[] subKeyNames = registryKey.GetSubKeyNames();
			foreach (string text in subKeyNames)
			{
				if (text.StartsWith("WinDivert", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				try
				{
					using RegistryKey registryKey2 = registryKey.OpenSubKey(text);
					if (registryKey2?.GetValue("ImagePath") is string text2)
					{
						string text3 = text2.ToLowerInvariant();
						if (text3.Contains(value) || text3.Contains("winws"))
						{
							return text;
						}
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
		return null;
	}

	private static void StartGeneral(string root)
	{
		string text = Path.Combine(root, "general.bat");
		if (!File.Exists(text))
		{
			return;
		}
		try
		{
			RunHidden(CmdExe, "/d /c \"\"" + text + "\"\"", 12000, root);
		}
		catch (Exception)
		{
		}
	}

	private static void KillWinws()
	{
		try
		{
			Process[] processesByName = Process.GetProcessesByName("winws");
			foreach (Process process in processesByName)
			{
				try
				{
					process.Kill(entireProcessTree: true);
					process.WaitForExit(2000);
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
	}

	private static void RunHidden(string file, string args, int waitMs, string? cwd = null)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo
		{
			FileName = file,
			Arguments = args,
			UseShellExecute = false,
			CreateNoWindow = true,
			WindowStyle = ProcessWindowStyle.Hidden
		};
		if (cwd != null)
		{
			processStartInfo.WorkingDirectory = cwd;
		}
		Process process = Process.Start(processStartInfo);
		if (process != null && waitMs > 0 && !process.WaitForExit(waitMs))
		{
			try
			{
				process.Kill(entireProcessTree: true);
			}
			catch
			{
			}
		}
	}

	private static void TryDelete(string path)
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
