using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.System;
using MiamiGraphics.Core.Update;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace MiamiGraphics.Installer.Services;

public sealed class InstallPipeline
{
	private enum MirrorOutcome
	{
		Done,
		Slow,
		RangeIgnored
	}

	private sealed class NodeBusyException : IOException
	{
		public NodeBusyException(int code)
			: base($"HTTP {code} - узел режет лишние соединения")
		{
		}
	}

	private sealed class RangeIgnoredException : Exception
	{
		public RangeIgnoredException()
			: base("сервер не поддерживает Range")
		{
		}
	}

	private sealed class MirrorFatalException : Exception
	{
		public MirrorFatalException(string message)
			: base(message)
		{
		}
	}

	private sealed class PayloadParts
	{
		private readonly long[] _start;

		private readonly long[] _next;

		private readonly long[] _end;

		private readonly int[] _busy;

		public long Done
		{
			get
			{
				long num = 0L;
				for (int i = 0; i < _next.Length; i++)
				{
					num += Volatile.Read(in _next[i]) - _start[i];
				}
				return num;
			}
		}

		public bool Complete
		{
			get
			{
				for (int i = 0; i < _next.Length; i++)
				{
					if (Volatile.Read(in _next[i]) <= _end[i])
					{
						return false;
					}
				}
				return true;
			}
		}

		public bool AnyBusy
		{
			get
			{
				for (int i = 0; i < _busy.Length; i++)
				{
					if (Volatile.Read(in _busy[i]) != 0)
					{
						return true;
					}
				}
				return false;
			}
		}

		public PayloadParts(long total, long partBytes)
		{
			int num = (int)((total + partBytes - 1) / partBytes);
			_start = new long[num];
			_next = new long[num];
			_end = new long[num];
			_busy = new int[num];
			for (int i = 0; i < num; i++)
			{
				_start[i] = (_next[i] = i * partBytes);
				_end[i] = Math.Min(total, (i + 1) * partBytes) - 1;
			}
		}

		public long Next(int i)
		{
			return Volatile.Read(in _next[i]);
		}

		public long End(int i)
		{
			return _end[i];
		}

		public void Advance(int i, long bytes)
		{
			Volatile.Write(ref _next[i], _next[i] + bytes);
		}

		public int Take()
		{
			for (int i = 0; i < _next.Length; i++)
			{
				if (Volatile.Read(in _next[i]) <= _end[i] && Interlocked.CompareExchange(ref _busy[i], 1, 0) == 0)
				{
					return i;
				}
			}
			return -1;
		}

		public void Release(int i)
		{
			Volatile.Write(ref _busy[i], 0);
		}
	}

	[Flags]
	private enum MoveFileFlags : uint
	{
		DelayUntilReboot = 4u
	}

	private const string PayloadUrl = "https://miamigraphicsstorage.uk/releases/MiamiGraphicsPayload_1eca9082de1f7cdc_v2.4.3.zip";

	private const string PayloadSha256 = "107323B353D5CB89A0F302EE8BB6E84D3A7AE62911E99A42A176B51D770821C9";

	private const long PayloadSizeBytes = 294151850L;

	public const long DownloadBytes = 294151850L;

	public const long InstalledBytesEstimate = 632426477L;

	private static readonly string[] PayloadMirrors = BuildPayloadMirrors("https://miamigraphicsstorage.uk/releases/MiamiGraphicsPayload_1eca9082de1f7cdc_v2.4.3.zip");

	private static readonly string[] HubEntries = new string[2] { "https://ru.miamigraphicsstorage.uk", "https://hnt.miamigraphicsstorage.uk" };

	private static readonly string[] TrustedDownloadDomains = new string[5] { "miamigraphicsstorage.uk", "miami-graphics.com", "miami-graphics-ru.s3.firstvds.ru", "miami-graphics-ru.firsts3.ru", "miamigraphicsrusweb.s3.regru.cloud" };

	private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(15.0);

	private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(12.0);

	private const string VelopackSetupUrl = "https://cdn.miamigraphicsstorage.uk/velopack/Miami.Graphics-win-Setup.exe";

	private static readonly string VelopackSetupSha256 = "";

	private const bool BridgingMode = false;

	private const string AppName = "Miami Graphics";

	private readonly string? _legacyInstallRoot;

	private string? _bridgingStubPath;

	private double _completedWeight;

	private static readonly TimeSpan ProbeCap = TimeSpan.FromSeconds(5.0);

	private const long PartBytes = 4194304L;

	private const long SpeedWindowMs = 25000L;

	private const long SlowWindowBytes = 6553600L;

	private PayloadParts? _parts;

	private static readonly EnumerationOptions NoReparseRecursive = new EnumerationOptions
	{
		RecurseSubdirectories = true,
		AttributesToSkip = FileAttributes.ReparsePoint,
		IgnoreInaccessible = true
	};

	public string InstallRoot { get; set; }

	public bool PreferRu { get; set; }

	public static string DefaultInstallRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Miami Graphics");

	public IReadOnlyList<(string Id, string LabelKey)> Plan { get; } = new (string, string)[4]
	{
		("prep", "step.prep"),
		("dl", "step.download"),
		("ext", "step.extract"),
		("final", "step.final")
	};

	public bool KeepPreviousForRollback { get; set; }

	public string? PreviousVersion { get; private set; }

	public event Action<string, string>? StepStarted;

	public event Action<string, bool>? StepCompleted;

	public event Action<double>? OverallProgress;

	public event Action<string>? DetailUpdated;

	private static string[] BuildPayloadMirrors(string primary)
	{
		try
		{
			string pathAndQuery = new Uri(primary).PathAndQuery;
			return new string[3]
			{
				primary,
				"https://ru.miamigraphicsstorage.uk" + pathAndQuery,
				"https://cdn.miamigraphicsstorage.uk" + pathAndQuery
			};
		}
		catch
		{
			return new string[1] { primary };
		}
	}

	private async Task<string[]> ResolveMirrorsAsync()
	{
		if (!PreferRu)
		{
			return await ProbeAndOrderMirrors(PayloadMirrors);
		}
		Uri uri = new Uri("https://miamigraphicsstorage.uk/releases/MiamiGraphicsPayload_1eca9082de1f7cdc_v2.4.3.zip");
		string pathAndQuery = uri.PathAndQuery;
		string ru = "https://ru.miamigraphicsstorage.uk" + pathAndQuery;
		string cdn = "https://cdn.miamigraphicsstorage.uk" + pathAndQuery;
		string text = "https://miami-graphics-ru.firsts3.ru" + pathAndQuery;
		string text2 = "https://miamigraphicsrusweb.s3.regru.cloud" + pathAndQuery;
		string[] s3 = ((Random.Shared.Next(2) != 0) ? new string[2] { text2, text } : new string[2] { text, text2 });
		string text3 = await TryResolveHubAsync(uri.AbsolutePath).ConfigureAwait(continueOnCapturedContext: false);
		return ((text3 == null) ? new string[5]
		{
			s3[0],
			s3[1],
			ru,
			cdn,
			"https://miamigraphicsstorage.uk/releases/MiamiGraphicsPayload_1eca9082de1f7cdc_v2.4.3.zip"
		} : new string[6]
		{
			text3,
			s3[0],
			s3[1],
			ru,
			cdn,
			"https://miamigraphicsstorage.uk/releases/MiamiGraphicsPayload_1eca9082de1f7cdc_v2.4.3.zip"
		}).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
	}

	private static bool IsTrustedDownloadUrl(string? url)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
		{
			return false;
		}
		if (!string.Equals(result.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		if (!string.IsNullOrEmpty(result.UserInfo))
		{
			return false;
		}
		string text = result.Host.TrimEnd('.');
		string[] trustedDownloadDomains = TrustedDownloadDomains;
		foreach (string text2 in trustedDownloadDomains)
		{
			if (text.Equals(text2, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
			if (text.Length > text2.Length + 1 && text[text.Length - text2.Length - 1] == '.' && text.EndsWith(text2, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	private static async Task<string?> TryResolveHubAsync(string keyPath)
	{
		string key = keyPath.TrimStart('/');
		string[] hubEntries = HubEntries;
		foreach (string hub in hubEntries)
		{
			try
			{
				using HttpClient h = new HttpClient(new FragmentingHttpHandler())
				{
					Timeout = TimeSpan.FromSeconds(8.0)
				};
				using JsonDocument jsonDocument = JsonDocument.Parse(await h.GetStringAsync(hub + "/route?key=" + Uri.EscapeDataString(key) + "&format=json&s3=2").ConfigureAwait(continueOnCapturedContext: false));
				if (!jsonDocument.RootElement.TryGetProperty("url", out var value))
				{
					continue;
				}
				string text = value.GetString();
				if (!string.IsNullOrWhiteSpace(text))
				{
					if (IsTrustedDownloadUrl(text))
					{
						StubLog.Line("[hub] " + hub + " -> " + text);
						return text;
					}
					StubLog.Line("[hub] " + hub + " вернул чужой адрес - игнорирую: " + text);
				}
				continue;
			}
			catch (Exception ex)
			{
				StubLog.Line($"[hub] {hub} не ответил: {ex.GetType().Name}: {ex.Message}");
			}
		}
		StubLog.Line("[hub] ни один хаб не ответил - иду по РФ-хостам");
		return null;
	}

	public InstallPipeline()
	{
		InstallRoot = DetectExistingInstallRoot(out _legacyInstallRoot) ?? DefaultInstallRoot;
	}

	private static string? DetectExistingInstallRoot(out string? untrustedLegacyRoot)
	{
		untrustedLegacyRoot = null;
		string text = null;
		string text2 = InstallRootGuard.ReadMachineInstallRoot();
		if (text2 != null)
		{
			if (InstallRootGuard.IsPlausibleInstallRoot(text2, out string reason))
			{
				text = InstallRootGuard.Normalize(text2);
				StubLog.Line("[install-root] reusing install location from HKLM: " + text);
			}
			else
			{
				StubLog.Line("[install-root] HKLM install location rejected (" + reason + "): " + text2);
			}
		}
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\MiamiGraphics");
			if (!(registryKey?.GetValue("InstallLocation") is string text3) || string.IsNullOrWhiteSpace(text3) || !Directory.Exists(text3))
			{
				return text;
			}
			string text4 = InstallRootGuard.Normalize(text3);
			if (text != null && string.Equals(text4, text, StringComparison.OrdinalIgnoreCase))
			{
				return text;
			}
			if (!InstallRootGuard.IsPlausibleInstallRoot(text4, out string reason2))
			{
				StubLog.Line("[install-root] registry install location rejected (" + reason2 + "): " + text3);
				return text;
			}
			if (text != null)
			{
				StubLog.Line("[install-root] " + text4 + ": прежняя копия этого пользователя - уберу после установки");
				untrustedLegacyRoot = text4;
				return text;
			}
			if (!InstallRootGuard.IsTrustedWithoutMachineRecord(text4))
			{
				StubLog.Line($"[install-root] {text4}: вне Program Files и нет записи в HKLM - ставлю в {DefaultInstallRoot}, старую копию уберу после установки");
				untrustedLegacyRoot = text4;
				return null;
			}
			StubLog.Line("[install-root] reusing existing install location: " + text4);
			return text4;
		}
		catch (Exception ex)
		{
			StubLog.Line("[install-root] registry probe failed: " + ex.Message);
			return text;
		}
	}

	private void RetireLegacyInstall()
	{
		string legacyInstallRoot = _legacyInstallRoot;
		if (legacyInstallRoot == null)
		{
			return;
		}
		try
		{
			if (string.Equals(legacyInstallRoot, InstallRootGuard.Normalize(InstallRoot), StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			if (!InstallRootGuard.IsPlausibleInstallRoot(legacyInstallRoot, out string reason))
			{
				StubLog.Line($"[legacy] {legacyInstallRoot}: не трогаю ({reason})");
				return;
			}
			using (InstallRootGuard.RootPin rootPin = InstallRootGuard.TryPin(legacyInstallRoot, out reason))
			{
				if (rootPin == null)
				{
					StubLog.Line($"[legacy] {legacyInstallRoot}: не трогаю ({reason})");
					return;
				}
				KillProcessesRunningFrom(legacyInstallRoot);
				string text = InstallRootGuard.Normalize(InstallRoot);
				foreach (string item in Directory.EnumerateFileSystemEntries(rootPin.Path, "*", SearchOption.TopDirectoryOnly).ToList())
				{
					string fileName = Path.GetFileName(item);
					if ((fileName.Equals("app", StringComparison.OrdinalIgnoreCase) || fileName.Equals("app.new", StringComparison.OrdinalIgnoreCase) || fileName.StartsWith("app.old", StringComparison.OrdinalIgnoreCase) || fileName.Equals("Miami Setup.exe", StringComparison.OrdinalIgnoreCase) || fileName.Equals("payload.tmp.zip", StringComparison.OrdinalIgnoreCase)) && !text.StartsWith(item + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
					{
						InstallRootGuard.DeleteTreeNoFollow(item, (string m) =>
						{
							StubLog.Line("[legacy] " + m);
						});
					}
				}
			}
			try
			{
				if (!Directory.EnumerateFileSystemEntries(legacyInstallRoot).Any())
				{
					Directory.Delete(legacyInstallRoot, recursive: false);
				}
			}
			catch (Exception ex)
			{
				StubLog.Line("[legacy] rmdir " + legacyInstallRoot + ": " + ex.Message);
			}
			StubLog.Line("[legacy] прежняя установка убрана: " + legacyInstallRoot);
		}
		catch (Exception ex2)
		{
			StubLog.Line("[legacy] " + legacyInstallRoot + ": " + ex2.Message);
		}
	}

	public async Task RunAsync()
	{
		await Step("prep", "step.prep", 5, RunWipe);
		await Step("dl", "step.download", 70, RunDownload);
		await Step("ext", "step.extract", 18, RunExtract);
		await Step("final", "step.final", 7, RunFinal);
	}

	private Task RunBridgingPrep(Action<double> progress)
	{
		return Task.Run(() =>
		{
			try
			{
				string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Miami Graphics");
				if (Directory.Exists(path))
				{
					Status("status.removingOld");
					KillProcessByName("Miami Graphics");
					KillProcessByName("Miami Installer");
					Thread.Sleep(500);
					try
					{
						Directory.Delete(path, recursive: true);
					}
					catch (Exception ex)
					{
						StubLog.Line("[bridge-prep] legacy cleanup: " + ex.Message);
					}
				}
				progress(50.0);
				try
				{
					using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall", writable: true);
					registryKey?.DeleteSubKeyTree("MiamiGraphics", throwOnMissingSubKey: false);
				}
				catch (Exception ex2)
				{
					StubLog.Line("[bridge-prep] HKCU uninstall: " + ex2.Message);
				}
				progress(100.0);
			}
			catch (Exception ex3)
			{
				StubLog.Line("[bridge-prep] " + ex3.Message);
			}
		});
	}

	private async Task RunBridgingDownload(Action<double> progress)
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "tmp");
		Directory.CreateDirectory(text);
		string stubPath = Path.Combine(text, "Miami.Graphics-win-Setup.exe");
		if (string.IsNullOrWhiteSpace(VelopackSetupSha256))
		{
			throw new InvalidOperationException(Strings.T("err.bridgeNoHash"));
		}
		if (!IsTrustedDownloadUrl("https://cdn.miamigraphicsstorage.uk/velopack/Miami.Graphics-win-Setup.exe"))
		{
			throw new InvalidOperationException(Strings.T("err.bridgeUntrustedUrl"));
		}
		using HttpClient http = new HttpClient(new FragmentingHttpHandler(), disposeHandler: true)
		{
			Timeout = TimeSpan.FromMinutes(20.0)
		};
		using HttpResponseMessage resp = await http.GetAsync("https://cdn.miamigraphicsstorage.uk/velopack/Miami.Graphics-win-Setup.exe", HttpCompletionOption.ResponseHeadersRead);
		resp.EnsureSuccessStatusCode();
		long total = resp.Content.Headers.ContentLength ?? (-1);
		await using Stream net = await resp.Content.ReadAsStreamAsync();
		await using FileStream file = new FileStream(stubPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
		byte[] buf = new byte[65536];
		long done = 0L;
		Stopwatch sw = Stopwatch.StartNew();
		long lastReportMs = 0L;
		while (true)
		{
			int num;
			int read = (num = await net.ReadAsync(buf));
			if (num <= 0)
			{
				break;
			}
			await file.WriteAsync(buf.AsMemory(0, read));
			done += read;
			if (sw.ElapsedMilliseconds - lastReportMs > 200)
			{
				double obj = ((total > 0) ? ((double)done * 100.0 / (double)total) : 0.0);
				progress(obj);
				double value = (double)done / 1024.0 / 1024.0 / Math.Max(0.001, (double)sw.ElapsedMilliseconds / 1000.0);
				DetailUpdated?.Invoke((total > 0) ? $"{done * 100 / total}%  ·  {value:F1} MB/s" : $"{value:F1} MB/s");
				lastReportMs = sw.ElapsedMilliseconds;
			}
		}
		Status("status.verifyingSetup");
		string text2 = await Task.Run(() => ComputeSha256(stubPath));
		if (!string.Equals(text2, VelopackSetupSha256, StringComparison.OrdinalIgnoreCase))
		{
			StubLog.Line("[bridge-dl] sha256 " + text2 + ", ожидался " + VelopackSetupSha256);
			TryDeleteFileWithRetry(stubPath);
			throw new IOException(Strings.T("err.bridgeSetupTampered"));
		}
		progress(100.0);
		_bridgingStubPath = stubPath;
	}

	private Task RunBridgingHandoff(Action<double> progress)
	{
		return Task.Run(() =>
		{
			if (string.IsNullOrEmpty(_bridgingStubPath) || !File.Exists(_bridgingStubPath))
			{
				throw new InvalidOperationException(Strings.T("err.bridgeStubMissing"));
			}
			Status("status.startingSetup");
			Process.Start(new ProcessStartInfo
			{
				FileName = _bridgingStubPath,
				UseShellExecute = true,
				WorkingDirectory = (Path.GetDirectoryName(_bridgingStubPath) ?? "")
			});
			progress(100.0);
		});
	}

	private static void KillProcessByName(string name)
	{
		try
		{
			Process[] processesByName = Process.GetProcessesByName(name);
			foreach (Process process in processesByName)
			{
				try
				{
					process.Kill(entireProcessTree: true);
					process.WaitForExit(2000);
				}
				catch (Exception ex)
				{
					StubLog.Line($"[kill] {name} pid={process.Id}: {ex.Message}");
				}
				finally
				{
					process.Dispose();
				}
			}
		}
		catch (Exception ex2)
		{
			StubLog.Line("[kill] " + name + ": " + ex2.Message);
		}
	}

	private static void KillOtherSetupProcesses()
	{
		int processId = Environment.ProcessId;
		Process[] processes = Process.GetProcesses();
		foreach (Process process in processes)
		{
			try
			{
				if (process.Id == processId)
				{
					continue;
				}
				string processName = process.ProcessName;
				if (processName.Equals("Miami Setup", StringComparison.OrdinalIgnoreCase) || processName.StartsWith("Miami Installer", StringComparison.OrdinalIgnoreCase))
				{
					if (IsOtherBranchSetup(process))
					{
						StubLog.Line($"[kill] {processName} pid={process.Id} - установщик другой ветки, не трогаю");
					}
					else
					{
						StubLog.Line($"[kill] stale setup {processName} pid={process.Id}");
						process.Kill(entireProcessTree: true);
						process.WaitForExit(2000);
					}
				}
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

	private static bool IsOtherBranchSetup(Process proc)
	{
		try
		{
			string text = proc.MainModule?.FileName;
			if (string.IsNullOrEmpty(text))
			{
				return false;
			}
			string value = AppIdentity.OtherDataRoot.TrimEnd('\\') + "\\";
			string value2 = "\\Miami Graphics TESTER\\";
			return text.StartsWith(value, StringComparison.OrdinalIgnoreCase) || text.Contains(value2, StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	private async Task Step(string id, string labelKey, int weight, Func<Action<double>, Task> body)
	{
		StubLog.Line("[step] " + id + ": " + Strings.Ru(labelKey));
		StepStarted?.Invoke(id, Strings.T(labelKey));
		double prevTotal = _completedWeight;
		try
		{
			await body((double p) =>
			{
				double obj2 = prevTotal + (double)weight * p / 100.0;
				OverallProgress?.Invoke(obj2);
			});
		}
		catch
		{
			StepCompleted?.Invoke(id, arg2: false);
			throw;
		}
		_completedWeight += weight;
		OverallProgress?.Invoke(_completedWeight);
		StepCompleted?.Invoke(id, arg2: true);
	}

	private void Status(string key, params (string Name, object? Value)[] args)
	{
		StubLog.Line("[status] " + Strings.Ru(key, args));
		DetailUpdated?.Invoke(Strings.T(key, args));
	}

	private Task RunWipe(Action<double> progress)
	{
		return Task.Run(() =>
		{
			Status("status.closingLauncher");
			KillProcessByName("Miami Graphics");
			KillOtherSetupProcesses();
			Thread.Sleep(500);
			DetailUpdated?.Invoke("");
			try
			{
				foreach (string item in Directory.EnumerateDirectories(InstallRoot).Where((string d) =>
				{
					string fileName = Path.GetFileName(d);
					return fileName.StartsWith("app.old", StringComparison.OrdinalIgnoreCase) || fileName.Equals("app.new", StringComparison.OrdinalIgnoreCase);
				}))
				{
					try
					{
						DeleteDirectoryWithRetry(item);
					}
					catch (Exception ex)
					{
						StubLog.Line("[wipe] leftover " + item + ": " + ex.Message);
					}
				}
			}
			catch (Exception ex2)
			{
				StubLog.Line("[wipe] leftovers: " + ex2.Message);
			}
			List<string> list = new List<string>();
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
			string folderPath2 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
			string folderPath3 = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
			string folderPath4 = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
			string tempPath = Path.GetTempPath();
			string[] array = new string[2] { folderPath, folderPath2 };
			foreach (string path in array)
			{
				string[] array2 = new string[2] { "Miami Graphics", "MiamiGraphics" };
				foreach (string path2 in array2)
				{
					list.Add(Path.Combine(path, path2));
				}
			}
			array = new string[2] { "MiamiGraphics", "Miami Graphics" };
			foreach (string path3 in array)
			{
				list.Add(Path.Combine(folderPath3, path3));
				list.Add(Path.Combine(folderPath4, path3));
				list.Add(Path.Combine(tempPath, path3));
			}
			string text = null;
			try
			{
				string path4 = Path.Combine(folderPath3, "MiamiGraphics", "config", "installed_version.txt");
				if (File.Exists(path4))
				{
					text = File.ReadAllText(path4).Trim();
				}
			}
			catch (Exception ex3)
			{
				StubLog.Line("[wipe] preserve marker: " + ex3.Message);
			}
			string b = Path.Combine(folderPath3, "MiamiGraphics");
			for (int num3 = 0; num3 < list.Count; num3++)
			{
				string text2 = list[num3];
				if (!string.Equals(text2, InstallRoot, StringComparison.OrdinalIgnoreCase) && !string.Equals(text2, b, StringComparison.OrdinalIgnoreCase) && (_legacyInstallRoot == null || !string.Equals(text2, _legacyInstallRoot, StringComparison.OrdinalIgnoreCase)))
				{
					if (Directory.Exists(text2))
					{
						try
						{
							DeleteDirectoryWithRetry(text2);
						}
						catch (Exception ex4)
						{
							StubLog.Line("[wipe] " + text2 + ": " + ex4.Message);
						}
					}
					progress((double)(num3 + 1) * 100.0 / (double)list.Count);
				}
			}
			if (text != null)
			{
				try
				{
					string text3 = Path.Combine(folderPath3, "MiamiGraphics", "config");
					Directory.CreateDirectory(text3);
					File.WriteAllText(Path.Combine(text3, "installed_version.txt"), text);
					StubLog.Line("[wipe] preserved installed_version = " + text);
				}
				catch (Exception ex5)
				{
					StubLog.Line("[wipe] restore marker: " + ex5.Message);
				}
			}
			DetailUpdated?.Invoke("");
			try
			{
				using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
				registryKey.DeleteSubKeyTree("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\{B5C65F97-79B5-41F2-8F3C-9891146D0632}_is1", throwOnMissingSubKey: false);
			}
			catch (Exception ex6)
			{
				StubLog.Line("[wipe] reg-key: " + ex6.Message);
			}
			try
			{
				using RegistryKey registryKey2 = Registry.CurrentUser;
				registryKey2.DeleteSubKeyTree("Software\\HunterGraphics", throwOnMissingSubKey: false);
			}
			catch (Exception ex7)
			{
				StubLog.Line("[wipe] HKCU legacy: " + ex7.Message);
			}
		});
	}

	private async Task RunDownload(Action<double> progress)
	{
		Directory.CreateDirectory(InstallRoot);
		ProtectInstallRoot("перед загрузкой");
		string tmpZip = Path.Combine(InstallRoot, "payload.tmp.zip");
		TryDeleteFileWithRetry(tmpZip);
		_parts = null;
		Status("status.pickingServer");
		string[] mirrors = (await ResolveMirrorsAsync()).Where(IsTrustedDownloadUrl).ToArray();
		StubLog.Line("[download] источник " + (PreferRu ? "RU (хаб)" : "EU (напрямую)") + ", кандидаты: " + ((mirrors.Length == 0) ? "нет" : string.Join(" > ", mirrors.Select((string m) =>
		{
			try
			{
				return new Uri(m).Host;
			}
			catch
			{
				return m;
			}
		}))));
		if (mirrors.Length == 0)
		{
			throw new IOException(Strings.T("err.noTrustedMirrors"));
		}
		Exception lastError = null;
		bool integrityFailed = false;
		Dictionary<string, double> measured = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
		bool prevSlow = false;
		for (int pass = 0; pass < 3; pass++)
		{
			if (pass > 0)
			{
				if (lastError != null)
				{
					Status("status.retryPass", ("pass", pass + 1), ("passes", 3));
					await Task.Delay(TimeSpan.FromSeconds(4 * pass));
				}
				lastError = null;
				mirrors = (from x in mirrors.Select((string m, int idx) => (m: m, idx: idx))
					orderby (!measured.TryGetValue(x.m, out var value)) ? (-1.0) : value descending, x.idx
					select x.m).ToArray();
			}
			for (int i = 0; i < mirrors.Length; i++)
			{
				string url = mirrors[i];
				bool flag = i > 0 || pass > 0;
				try
				{
					if (prevSlow)
					{
						Status("status.slowServer");
					}
					else if (flag)
					{
						Status("status.fallbackServer");
					}
					else
					{
						Status("status.connecting");
					}
					prevSlow = false;
					StubLog.Line($"[download] попытка: {url} (проход {pass + 1}/{3})");
					var (mirrorOutcome, num) = await TryDownloadParallel(url, tmpZip, progress, (pass == 0) ? 6553600 : 0);
					if (num > 0.0)
					{
						measured[url] = Math.Max(num, measured.GetValueOrDefault(url));
					}
					bool flag2 = mirrorOutcome == MirrorOutcome.Done;
					if (mirrorOutcome == MirrorOutcome.Slow)
					{
						prevSlow = true;
					}
					if (mirrorOutcome == MirrorOutcome.RangeIgnored && (_parts?.Done ?? 0) == 0L)
					{
						_parts = null;
						flag2 = await TryDownloadFromMirror(url, tmpZip, progress, pass == 0);
						if (!flag2)
						{
							TryDeleteFileWithRetry(tmpZip);
						}
					}
					if (flag2)
					{
						Status("status.verifyingArchive");
						string text = await Task.Run(() => VerifyPayload(tmpZip));
						if (text == null)
						{
							return;
						}
						StubLog.Line("[download] " + url + ": архив не совпал с эталоном - " + text);
						integrityFailed = true;
						TryDeleteFileWithRetry(tmpZip);
						_parts = null;
					}
				}
				catch (Exception ex)
				{
					lastError = ex;
					StubLog.Line($"[download] mirror {url} failed (pass {pass + 1}): {ex.Message}");
				}
			}
		}
		if (integrityFailed)
		{
			throw new IOException(Strings.T("err.payloadTampered"), lastError);
		}
		throw new IOException(Strings.T("err.downloadFailed"), lastError);
	}

	private static string? VerifyPayload(string path)
	{
		try
		{
			long length = new FileInfo(path).Length;
			if (length != 294151850)
			{
				return $"размер {length} B, ожидался {294151850L} B";
			}
			string text = ComputeSha256(path);
			if (!string.Equals(text, "107323B353D5CB89A0F302EE8BB6E84D3A7AE62911E99A42A176B51D770821C9", StringComparison.OrdinalIgnoreCase))
			{
				return "sha256 " + text + ", ожидался 107323B353D5CB89A0F302EE8BB6E84D3A7AE62911E99A42A176B51D770821C9";
			}
			StubLog.Line($"[verify] payload ok: {length} B, sha256 {text}");
			return null;
		}
		catch (Exception ex)
		{
			return "проверка не выполнена: " + ex.Message;
		}
	}

	private static string ComputeSha256(string path)
	{
		using FileStream inputStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576);
		using SHA256 sHA = SHA256.Create();
		return Convert.ToHexString(sHA.ComputeHash(inputStream));
	}

	private static async Task<string[]> ProbeAndOrderMirrors(string[] mirrors)
	{
		if (mirrors.Length <= 1)
		{
			return mirrors;
		}
		double[] speeds = new double[mirrors.Length];
		Task[] array = new Task[mirrors.Length];
		for (int i = 0; i < mirrors.Length; i++)
		{
			int idx = i;
			array[i] = Task.Run(async () =>
			{
				double[] array4 = speeds;
				int num4 = idx;
				array4[num4] = await ProbeMirrorMbps(mirrors[idx]);
			});
		}
		try
		{
			await Task.WhenAll(array).WaitAsync(ProbeCap * 2.0);
		}
		catch
		{
		}
		List<int> list = new List<int>();
		for (int num = 0; num < mirrors.Length; num++)
		{
			list.Add(num);
		}
		list.Sort((int a, int b) =>
		{
			bool flag = speeds[a] > 0.0;
			bool flag2 = speeds[b] > 0.0;
			if (flag != flag2)
			{
				if (!flag)
				{
					return 1;
				}
				return -1;
			}
			return (flag & flag2) ? speeds[b].CompareTo(speeds[a]) : a.CompareTo(b);
		});
		string[] array2 = new string[mirrors.Length];
		for (int num2 = 0; num2 < list.Count; num2++)
		{
			array2[num2] = mirrors[list[num2]];
		}
		try
		{
			string[] array3 = new string[array2.Length];
			for (int num3 = 0; num3 < array2.Length; num3++)
			{
				array3[num3] = new Uri(array2[num3]).Host;
			}
			StubLog.Line("[download.probe] order: " + string.Join(" > ", array3));
		}
		catch
		{
		}
		return array2;
	}

	private static async Task<double> ProbeMirrorMbps(string url)
	{
		_ = 3;
		try
		{
			using HttpClient http = new HttpClient(new FragmentingHttpHandler(), disposeHandler: true)
			{
				Timeout = Timeout.InfiniteTimeSpan
			};
			using CancellationTokenSource cts = new CancellationTokenSource(ProbeCap);
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
			req.Headers.Range = new RangeHeaderValue(0L, 524287L);
			Stopwatch sw = Stopwatch.StartNew();
			using HttpResponseMessage resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
			if (!resp.IsSuccessStatusCode)
			{
				return -1.0;
			}
			long got = 0L;
			try
			{
				await using Stream body = await resp.Content.ReadAsStreamAsync(cts.Token);
				byte[] buf = new byte[65536];
				int num;
				while ((num = await body.ReadAsync(buf, cts.Token)) > 0)
				{
					got += num;
				}
			}
			catch (Exception) when (cts.IsCancellationRequested)
			{
			}
			sw.Stop();
			if (got <= 0)
			{
				return -1.0;
			}
			return (double)got / 1024.0 / 1024.0 / Math.Max(sw.Elapsed.TotalSeconds, 0.001);
		}
		catch
		{
			return -1.0;
		}
	}

	private static int StreamsFor(string url)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
		{
			return 1;
		}
		string text = result.Host.ToLowerInvariant();
		if ((text == "miamigraphicsstorage.uk" || text == "cdn.miamigraphicsstorage.uk") ? true : false)
		{
			return 8;
		}
		if (text == "ru2.miamigraphicsstorage.uk")
		{
			return 2;
		}
		if (text.EndsWith(".miamigraphicsstorage.uk", StringComparison.Ordinal))
		{
			return 4;
		}
		return 8;
	}

	private async Task<(MirrorOutcome Outcome, double Bps)> TryDownloadParallel(string url, string tmpZip, Action<double> progress, long minWindowBytes)
	{
		PayloadParts parts = _parts ?? (_parts = new PayloadParts(294151850L, 4194304L));
		int streams = StreamsFor(url);
		string host = new Uri(url).Host;
		HttpClient http = new HttpClient(new FragmentingHttpHandler(), disposeHandler: true)
		{
			Timeout = Timeout.InfiniteTimeSpan
		};
		CancellationTokenSource group;
		int verdict;
		Exception fatal;
		try
		{
			group = new CancellationTokenSource();
			try
			{
				long received = 0L;
				verdict = 0;
				fatal = null;
				Exception lastErr = null;
				int alive = streams;
				Stopwatch sw = Stopwatch.StartNew();
				SafeFileHandle handle = File.OpenHandle(tmpZip, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, FileOptions.Asynchronous, 0L);
				try
				{
					if (RandomAccess.GetLength(handle) != 294151850)
					{
						RandomAccess.SetLength(handle, 294151850L);
					}
					Task ticker = Task.Run(async () =>
					{
						Queue<(long Ms, long Bytes)> samples = new Queue<(long, long)>();
						samples.Enqueue((0L, 0L));
						long windowStartMs = 0L;
						long windowStartBytes = 0L;
						bool grace = true;
						while (!group.IsCancellationRequested)
						{
							try
							{
								await Task.Delay(250, group.Token);
							}
							catch (OperationCanceledException)
							{
								break;
							}
							long elapsedMilliseconds = sw.ElapsedMilliseconds;
							long num4 = Interlocked.Read(in received);
							samples.Enqueue((elapsedMilliseconds, num4));
							while (samples.Count > 2 && elapsedMilliseconds - samples.Peek().Ms > 2000)
							{
								samples.Dequeue();
							}
							(long Ms, long Bytes) tuple = samples.Peek();
							long item = tuple.Ms;
							long item2 = tuple.Bytes;
							double value = (double)(num4 - item2) / 1024.0 / 1024.0 / Math.Max(0.25, (double)(elapsedMilliseconds - item) / 1000.0);
							long done = parts.Done;
							progress((double)done * 100.0 / 294151850.0);
							DetailUpdated?.Invoke($"{done * 100 / 294151850}%  ·  {value:F1} MB/s");
							if (minWindowBytes > 0 && elapsedMilliseconds - windowStartMs >= 25000)
							{
								long num5 = num4 - windowStartBytes;
								if (!grace && num5 < minWindowBytes && !parts.Complete)
								{
									StubLog.Line($"[download] {host}: медленно ({num5 / 1024} KB за {25L} с на {streams} потоках) - пробую следующее зеркало, скачанное остаётся");
									Verdict(1, null);
									break;
								}
								grace = false;
								windowStartMs = elapsedMilliseconds;
								windowStartBytes = num4;
							}
						}
					});
					Task[] array = new Task[streams];
					for (int num = 0; num < streams; num++)
					{
						array[num] = Worker();
					}
					await Task.WhenAll(array);
					group.Cancel();
					try
					{
						await ticker;
					}
					catch
					{
					}
				}
				finally
				{
					if (handle != null)
					{
						((IDisposable)handle).Dispose();
					}
				}
				sw.Stop();
				long num2 = Interlocked.Read(in received);
				double num3 = (double)num2 / Math.Max(sw.Elapsed.TotalSeconds, 0.001);
				StubLog.Line($"[download] {host}: +{num2} B за {sw.Elapsed.TotalSeconds:F0} с ({num3 / 1048576.0:F1} MB/s, потоков {streams}), на диске {parts.Done}/{294151850L}");
				if (parts.Complete)
				{
					progress(100.0);
					return (Outcome: MirrorOutcome.Done, Bps: num3);
				}
				switch (verdict)
				{
				case 1:
					return (Outcome: MirrorOutcome.Slow, Bps: num3);
				case 3:
					StubLog.Line("[download] " + host + ": Range не поддержан");
					return (Outcome: MirrorOutcome.RangeIgnored, Bps: num3);
				case 2:
					throw fatal;
				default:
					throw lastErr ?? new IOException(host + ": не докачал");
				}
				async Task FetchPart(int i)
				{
					long from = parts.Next(i);
					long to = parts.End(i);
					using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
					req.Headers.Range = new RangeHeaderValue(from, to);
					HttpResponseMessage httpResponseMessage;
					using (CancellationTokenSource connectCts = CancellationTokenSource.CreateLinkedTokenSource(group.Token))
					{
						connectCts.CancelAfter(ConnectTimeout);
						try
						{
							httpResponseMessage = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, connectCts.Token);
						}
						catch (OperationCanceledException) when (!group.IsCancellationRequested)
						{
							throw new IOException($"нет ответа {ConnectTimeout.TotalSeconds:F0} с");
						}
					}
					using (httpResponseMessage)
					{
						int statusCode = (int)httpResponseMessage.StatusCode;
						if ((statusCode == 429 || statusCode == 503) ? true : false)
						{
							throw new NodeBusyException(statusCode);
						}
						switch (statusCode)
						{
						case 200:
							throw new RangeIgnoredException();
						default:
							throw new MirrorFatalException($"HTTP {statusCode}");
						case 206:
						{
							ContentRangeHeaderValue? contentRange = httpResponseMessage.Content.Headers.ContentRange;
							long? num4 = contentRange?.Length;
							if (num4.HasValue)
							{
								long valueOrDefault = num4.GetValueOrDefault();
								if (valueOrDefault != 294151850)
								{
									throw new MirrorFatalException($"размер {valueOrDefault} != эталон {294151850L} - зеркало отдаёт не наш файл");
								}
							}
							num4 = contentRange?.From;
							if (num4.HasValue)
							{
								long valueOrDefault2 = num4.GetValueOrDefault();
								if (valueOrDefault2 != from)
								{
									throw new MirrorFatalException($"кусок с {valueOrDefault2} вместо {from}");
								}
							}
							await using (Stream net = await httpResponseMessage.Content.ReadAsStreamAsync(group.Token))
							{
								byte[] buf = new byte[65536];
								long offset = from;
								using CancellationTokenSource connectCts = CancellationTokenSource.CreateLinkedTokenSource(group.Token);
								while (offset <= to)
								{
									connectCts.CancelAfter(StallTimeout);
									int num5;
									try
									{
										num5 = await net.ReadAsync(buf, connectCts.Token);
									}
									catch (OperationCanceledException) when (!group.IsCancellationRequested)
									{
										throw new IOException($"поток замер на {StallTimeout.TotalSeconds:F0} с");
									}
									if (num5 <= 0)
									{
										break;
									}
									int take = (int)Math.Min(num5, to - offset + 1);
									await RandomAccess.WriteAsync(handle, buf.AsMemory(0, take), offset, group.Token);
									offset += take;
									parts.Advance(i, take);
									Interlocked.Add(ref received, take);
								}
								if (offset <= to)
								{
									throw new IOException($"обрыв на {offset} из {to + 1}");
								}
							}
							break;
						}
						}
					}
				}
				async Task Worker()
				{
					int fails = 0;
					try
					{
						while (!group.IsCancellationRequested)
						{
							int i = parts.Take();
							if (i < 0)
							{
								if (parts.Complete || !parts.AnyBusy)
								{
									break;
								}
								try
								{
									await Task.Delay(500, group.Token);
								}
								catch (OperationCanceledException)
								{
									break;
								}
							}
							else
							{
								try
								{
									await FetchPart(i);
									fails = 0;
								}
								catch (OperationCanceledException) when (group.IsCancellationRequested)
								{
									break;
								}
								catch (RangeIgnoredException ex3)
								{
									Verdict(3, ex3);
									break;
								}
								catch (MirrorFatalException ex4)
								{
									Verdict(2, ex4);
									break;
								}
								catch (NodeBusyException ex5) when (Volatile.Read(in alive) > 1)
								{
									lastErr = ex5;
									break;
								}
								catch (Exception ex6)
								{
									lastErr = ex6;
									int num4 = fails + 1;
									fails = num4;
									if (num4 >= ((Interlocked.Read(in received) < 4194304) ? 1 : 3))
									{
										break;
									}
									try
									{
										await Task.Delay(1000 * fails, group.Token);
									}
									catch (OperationCanceledException)
									{
										break;
									}
								}
								finally
								{
									parts.Release(i);
								}
							}
						}
					}
					finally
					{
						Interlocked.Decrement(ref alive);
					}
				}
			}
			finally
			{
				if (group != null)
				{
					((IDisposable)group).Dispose();
				}
			}
		}
		finally
		{
			if (http != null)
			{
				((IDisposable)http).Dispose();
			}
		}
		void Verdict(int v, Exception? ex)
		{
			if (Interlocked.CompareExchange(ref verdict, v, 0) == 0)
			{
				fatal = ex;
			}
			group.Cancel();
		}
	}

	private async Task<bool> TryDownloadFromMirror(string url, string tmpZip, Action<double> progress, bool minSpeedFailover = false)
	{
		using HttpClient http = new HttpClient(new FragmentingHttpHandler(), disposeHandler: true)
		{
			Timeout = Timeout.InfiniteTimeSpan
		};
		HttpResponseMessage httpResponseMessage;
		using (CancellationTokenSource connectCts = new CancellationTokenSource(ConnectTimeout))
		{
			try
			{
				httpResponseMessage = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, connectCts.Token);
			}
			catch (OperationCanceledException)
			{
				StubLog.Line("[download] " + url + ": connect timeout");
				return false;
			}
		}
		using (httpResponseMessage)
		{
			if (!httpResponseMessage.IsSuccessStatusCode)
			{
				StubLog.Line($"[download] {url}: HTTP {(int)httpResponseMessage.StatusCode}");
				return false;
			}
			long total = httpResponseMessage.Content.Headers.ContentLength ?? (-1);
			if (total > 0 && total != 294151850)
			{
				StubLog.Line($"[download] {url}: размер {total} != эталон {294151850L} - зеркало отдаёт не наш файл");
				return false;
			}
			bool result;
			await using (Stream net = await httpResponseMessage.Content.ReadAsStreamAsync())
			{
				bool flag;
				await using (FileStream file = new FileStream(tmpZip, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
				{
					byte[] buf = new byte[65536];
					long done = 0L;
					Stopwatch sw = Stopwatch.StartNew();
					long lastReportBytes = 0L;
					long lastReportMs = 0L;
					long windowStartMs = 0L;
					long windowStartBytes = 0L;
					bool firstWindow = true;
					using CancellationTokenSource connectCts = new CancellationTokenSource();
					connectCts.CancelAfter(StallTimeout);
					while (true)
					{
						int read;
						try
						{
							read = await net.ReadAsync(buf, connectCts.Token);
						}
						catch (OperationCanceledException)
						{
							StubLog.Line($"[download] {url}: stalled (no bytes {StallTimeout.TotalSeconds}s) at {done}/{total}");
							flag = false;
							break;
						}
						if (read <= 0)
						{
							if (total > 0 && done < total)
							{
								StubLog.Line($"[download] {url}: incomplete {done}/{total}");
								flag = false;
							}
							else
							{
								progress(100.0);
								StubLog.Line($"[download] {url}: скачано {done} B за {sw.Elapsed.TotalSeconds:F0} с");
								flag = true;
							}
							break;
						}
						await file.WriteAsync(buf.AsMemory(0, read));
						done += read;
						connectCts.CancelAfter(StallTimeout);
						if (minSpeedFailover && total > 0 && done < total && sw.ElapsedMilliseconds - windowStartMs >= 25000)
						{
							long num = done - windowStartBytes;
							if (!firstWindow && num < 1280000)
							{
								StubLog.Line($"[download] {url}: throttled ({num / 1024} KB per {25L}s window) at {done}/{total} - failing over");
								flag = false;
								break;
							}
							firstWindow = false;
							windowStartMs = sw.ElapsedMilliseconds;
							windowStartBytes = done;
						}
						if (sw.ElapsedMilliseconds - lastReportMs > 200)
						{
							double obj = ((total > 0) ? ((double)done * 100.0 / (double)total) : 0.0);
							progress(obj);
							double value = (double)(done - lastReportBytes) / 1024.0 / 1024.0 / Math.Max(0.001, (double)(sw.ElapsedMilliseconds - lastReportMs) / 1000.0);
							DetailUpdated?.Invoke((total > 0) ? $"{done * 100 / total}%  ·  {value:F1} MB/s" : $"{value:F1} MB/s");
							lastReportMs = sw.ElapsedMilliseconds;
							lastReportBytes = done;
						}
					}
				}
				result = flag;
			}
			return result;
		}
	}

	private Task RunExtract(Action<double> progress)
	{
		return Task.Run(() =>
		{
			string text = Path.Combine(InstallRoot, "app");
			string path = Path.Combine(InstallRoot, "payload.tmp.zip");
			string text2 = VerifyPayload(path);
			if (text2 != null)
			{
				StubLog.Line("[extract] payload не совпал с эталоном перед распаковкой - " + text2);
				TryDeleteFileWithRetry(path);
				throw new IOException(Strings.T("err.payloadTamperedBeforeExtract"));
			}
			string text3 = text + ".new";
			if (Directory.Exists(text3))
			{
				DeleteDirectoryWithRetry(text3);
			}
			Directory.CreateDirectory(text3);
			string text4 = Path.Combine(InstallRoot, "payload.tmp.zip");
			using (ZipArchive zipArchive = ZipFile.OpenRead(text4))
			{
				ReadOnlyCollection<ZipArchiveEntry> entries = zipArchive.Entries;
				string fullPath = Path.GetFullPath(text3);
				for (int i = 0; i < entries.Count; i++)
				{
					ZipArchiveEntry zipArchiveEntry = entries[i];
					string fullPath2 = Path.GetFullPath(Path.Combine(text3, zipArchiveEntry.FullName));
					if (fullPath2 != fullPath && !fullPath2.StartsWith(fullPath + Path.DirectorySeparatorChar, StringComparison.Ordinal))
					{
						throw new IOException(Strings.T("err.archiveEntryOutside", ("entry", zipArchiveEntry.FullName)));
					}
					if (string.IsNullOrEmpty(zipArchiveEntry.Name))
					{
						Directory.CreateDirectory(fullPath2);
					}
					else
					{
						string directoryName = Path.GetDirectoryName(fullPath2);
						if (directoryName != null)
						{
							Directory.CreateDirectory(directoryName);
						}
						zipArchiveEntry.ExtractToFile(fullPath2, overwrite: true);
						if (i % 50 == 0)
						{
							progress((double)i * 95.0 / (double)entries.Count);
							DetailUpdated?.Invoke($"{i * 100 / entries.Count}%");
						}
					}
				}
			}
			Status("status.swappingFiles");
			SwapAppDir(text, text3, KeepPreviousForRollback ? new Func<string, string, bool>(KeepAsPrevious) : null);
			VerifyInstalledApp(text);
			DetailUpdated?.Invoke("");
			TryDeleteFileWithRetry(text4);
			progress(100.0);
		});
	}

	private bool KeepAsPrevious(string aside, string appDir)
	{
		try
		{
			string text = AppBackup.ReadAppVersion(aside);
			string text2 = AppBackup.PrevDirFor(appDir);
			if (Directory.Exists(text2))
			{
				DeleteDirectoryWithRetry(text2);
			}
			Directory.Move(aside, text2);
			AppBackup.WriteMarker(text2, text);
			PreviousVersion = text;
			StubLog.Line($"[swap] прежняя версия {text} сохранена в {Path.GetFileName(text2)} для отката");
			return true;
		}
		catch (Exception ex)
		{
			StubLog.Line("[swap] app.prev не сохранить (" + ex.Message + ") - обновление без отката");
			PreviousVersion = null;
			return false;
		}
	}

	private static void SwapAppDir(string appDir, string staging, Func<string, string, bool>? keepAside = null)
	{
		if (Directory.Exists(appDir))
		{
			string text = $"{appDir}.old{Environment.TickCount64:x}";
			for (int i = 0; i < 5; i++)
			{
				try
				{
					Directory.Move(appDir, text);
				}
				catch (Exception ex)
				{
					StubLog.Line($"[swap] move-aside attempt {i}: {ex.Message}");
					KillProcessByName("Miami Graphics");
					KillProcessesRunningFrom(appDir);
					ClearReadOnlyAttributes(appDir);
					Thread.Sleep(300);
					continue;
				}
				break;
			}
			if (Directory.Exists(appDir))
			{
				DeleteDirectoryWithRetry(appDir);
			}
			else if (keepAside == null || !keepAside(text, appDir))
			{
				try
				{
					DeleteDirectoryWithRetry(text);
				}
				catch (Exception ex2)
				{
					StubLog.Line("[swap] cleanup " + text + ": " + ex2.Message);
				}
			}
		}
		if (!Directory.Exists(appDir))
		{
			try
			{
				Directory.Move(staging, appDir);
				return;
			}
			catch (Exception ex3)
			{
				StubLog.Line("[swap] rename staging failed: " + ex3.Message + " - falling back to per-file move");
			}
		}
		Directory.CreateDirectory(appDir);
		List<string> list = new List<string>();
		foreach (string item in Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories))
		{
			string relativePath = Path.GetRelativePath(staging, item);
			string text2 = Path.Combine(appDir, relativePath);
			try
			{
				string directoryName = Path.GetDirectoryName(text2);
				if (directoryName != null)
				{
					Directory.CreateDirectory(directoryName);
				}
				if (File.Exists(text2))
				{
					EvictLockedFile(text2);
				}
				File.Move(item, text2, overwrite: true);
			}
			catch (Exception ex4)
			{
				StubLog.Line("[swap] " + relativePath + ": " + ex4.Message);
				list.Add(relativePath);
			}
		}
		try
		{
			Directory.Delete(staging, recursive: true);
		}
		catch (Exception ex5)
		{
			StubLog.Line("[swap] cleanup staging: " + ex5.Message);
		}
		if (list.Count > 0)
		{
			throw new IOException(Strings.T("err.filesLocked", ("files", ShortList(list))));
		}
	}

	private static string ShortList(List<string> items)
	{
		return string.Join(", ", items.Take(5)) + ((items.Count > 5) ? (" " + Strings.T("err.andMore", ("count", items.Count - 5))) : "");
	}

	private static void VerifyInstalledApp(string appDir)
	{
		string text = Path.Combine(appDir, "Miami Graphics.exe");
		List<string> list = (from f in new string[7]
			{
				text,
				Path.Combine(appDir, "Miami Graphics.dll"),
				Path.Combine(appDir, "Miami Graphics.runtimeconfig.json"),
				Path.Combine(appDir, "hostfxr.dll"),
				Path.Combine(appDir, "hostpolicy.dll"),
				Path.Combine(appDir, "coreclr.dll"),
				Path.Combine(appDir, "ui", "index.html")
			}
			where !File.Exists(f)
			select Path.GetFileName(f)).ToList();
		try
		{
			foreach (Match item in Regex.Matches(File.ReadAllText(Path.Combine(appDir, "ui", "index.html")), "(?:src|href)=\"\\./(assets/[^\"]+)\""))
			{
				string value = item.Groups[1].Value;
				if (!File.Exists(Path.Combine(appDir, "ui", value.Replace('/', Path.DirectorySeparatorChar))))
				{
					list.Add(value);
				}
			}
		}
		catch
		{
		}
		if (list.Count > 0)
		{
			throw new IOException(Strings.T("err.incomplete", ("files", ShortList(list))));
		}
		string installerVersion = GetInstallerVersion();
		string text2;
		try
		{
			text2 = FileVersionInfo.GetVersionInfo(text).FileVersion ?? "";
		}
		catch (Exception ex)
		{
			throw new IOException(Strings.T("err.versionUnreadable", ("error", ex.Message)));
		}
		if (!text2.StartsWith(installerVersion + ".", StringComparison.Ordinal) && !string.Equals(text2, installerVersion, StringComparison.Ordinal))
		{
			throw new IOException(Strings.T("err.wrongVersion", ("got", text2), ("want", installerVersion)));
		}
	}

	private static void DeleteDirectoryWithRetry(string dir)
	{
		Action<string> log = (string m) =>
		{
			StubLog.Line("[extract] " + m);
		};
		for (int num = 0; num < 5; num++)
		{
			if (InstallRootGuard.DeleteTreeNoFollow(dir, log))
			{
				return;
			}
			StubLog.Line($"[extract] delete {dir} attempt {num}: не всё удалилось");
			if (InstallRootGuard.IsReparsePoint(dir))
			{
				return;
			}
			KillProcessByName("Miami Graphics");
			KillProcessesRunningFrom(dir);
			Thread.Sleep(300);
		}
		if (!InstallRootGuard.DeleteTreeNoFollow(dir, log, EvictLockedFile))
		{
			StubLog.Line("[extract] " + dir + " не снесён полностью - продолжаем (extract перезапишет)");
		}
	}

	private static void KillProcessesRunningFrom(string dir)
	{
		string value;
		try
		{
			value = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		}
		catch (Exception ex)
		{
			StubLog.Line("[unlock] bad dir " + dir + ": " + ex.Message);
			return;
		}
		int processId = Environment.ProcessId;
		Process[] processes = Process.GetProcesses();
		foreach (Process process in processes)
		{
			try
			{
				if (process.Id != processId)
				{
					string text = process.MainModule?.FileName;
					if (!string.IsNullOrEmpty(text) && text.StartsWith(value, StringComparison.OrdinalIgnoreCase))
					{
						StubLog.Line($"[unlock] kill {process.ProcessName} pid={process.Id} ({text})");
						process.Kill(entireProcessTree: true);
						process.WaitForExit(2000);
					}
				}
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

	private static void ClearReadOnlyAttributes(string dir)
	{
		if (InstallRootGuard.IsReparsePoint(dir))
		{
			return;
		}
		try
		{
			foreach (string item in Directory.EnumerateFiles(dir, "*", NoReparseRecursive))
			{
				try
				{
					if ((File.GetAttributes(item) & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System)) != 0)
					{
						File.SetAttributes(item, FileAttributes.Normal);
					}
				}
				catch
				{
				}
			}
		}
		catch (Exception ex)
		{
			StubLog.Line("[unlock] attrs " + dir + ": " + ex.Message);
		}
	}

	private static void EvictLockedFile(string path)
	{
		if (!File.Exists(path))
		{
			return;
		}
		try
		{
			File.SetAttributes(path, FileAttributes.Normal);
		}
		catch
		{
		}
		try
		{
			File.Delete(path);
			return;
		}
		catch
		{
		}
		try
		{
			string text = $"{path}.old{Environment.TickCount64:x}";
			File.Move(path, text);
			try
			{
				File.Delete(text);
			}
			catch
			{
				MoveFileEx(text, null, MoveFileFlags.DelayUntilReboot);
			}
		}
		catch (Exception ex)
		{
			StubLog.Line("[unlock] evict " + path + ": " + ex.Message);
			try
			{
				MoveFileEx(path, null, MoveFileFlags.DelayUntilReboot);
			}
			catch
			{
			}
		}
	}

	private static void TryDeleteFileWithRetry(string path)
	{
		for (int i = 0; i < 5; i++)
		{
			try
			{
				if (File.Exists(path))
				{
					File.SetAttributes(path, FileAttributes.Normal);
					File.Delete(path);
				}
				return;
			}
			catch (Exception ex)
			{
				StubLog.Line($"[delete] {path} attempt {i}: {ex.Message}");
				Thread.Sleep(200);
			}
		}
		try
		{
			MoveFileEx(path, null, MoveFileFlags.DelayUntilReboot);
		}
		catch (Exception ex2)
		{
			StubLog.Line("[delete] MoveFileEx: " + ex2.Message);
		}
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool MoveFileEx(string lpExistingFileName, string? lpNewFileName, MoveFileFlags dwFlags);

	private async Task RunFinal(Action<double> progress)
	{
		TryDeleteFileWithRetry(Path.Combine(InstallRoot, "payload.tmp.zip"));
		progress(5.0);
		await WriteInstalledVersionMarkerFromServerAsync();
		progress(20.0);
		await Task.Run(() =>
		{
			TesterMigration.RunIfNeeded(InstallRoot);
			string text = Path.Combine(InstallRoot, "app", "Miami Graphics.exe");
			try
			{
				if (File.Exists(text))
				{
					string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
					string folderPath2 = Environment.GetFolderPath(Environment.SpecialFolder.StartMenu);
					try
					{
						CreateShortcut(Path.Combine(folderPath, "Miami Graphics.lnk"), text);
					}
					catch
					{
					}
					try
					{
						CreateShortcut(Path.Combine(folderPath2, "Programs", "Miami Graphics.lnk"), text);
					}
					catch
					{
					}
				}
			}
			catch (Exception ex)
			{
				StubLog.Line("[final] shortcuts: " + ex.Message);
			}
			progress(50.0);
			try
			{
				string text2 = Path.Combine(InstallRoot, "Miami Setup.exe");
				string text3 = Process.GetCurrentProcess().MainModule?.FileName ?? "";
				if (!string.IsNullOrEmpty(text3) && File.Exists(text3))
				{
					try
					{
						File.Copy(text3, text2, overwrite: true);
					}
					catch (Exception ex2)
					{
						StubLog.Line("[final] copy setup: " + ex2.Message);
					}
				}
				using RegistryKey registryKey = Registry.CurrentUser;
				using RegistryKey registryKey2 = registryKey.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\MiamiGraphics");
				registryKey2?.SetValue("DisplayName", "Miami Graphics");
				registryKey2?.SetValue("DisplayVersion", GetInstallerVersion());
				registryKey2?.SetValue("Publisher", "Miami Graphics");
				registryKey2?.SetValue("InstallLocation", InstallRoot);
				if (File.Exists(text))
				{
					registryKey2?.SetValue("DisplayIcon", text);
				}
				if (File.Exists(text2))
				{
					registryKey2?.SetValue("UninstallString", "\"" + text2 + "\" --uninstall");
				}
				registryKey2?.SetValue("NoModify", 1, RegistryValueKind.DWord);
				registryKey2?.SetValue("NoRepair", 1, RegistryValueKind.DWord);
			}
			catch (Exception ex3)
			{
				StubLog.Line("[final] register: " + ex3.Message);
			}
			InstallRootGuard.WriteMachineInstallRoot(InstallRoot);
			progress(90.0);
			ProtectInstallRoot("после установки");
			RetireLegacyInstall();
			progress(100.0);
		});
	}

	private void ProtectInstallRoot(string when)
	{
		try
		{
			string error;
			if (!string.Equals(Path.GetFileName(InstallRoot.TrimEnd(Path.DirectorySeparatorChar)), "Miami Graphics", StringComparison.OrdinalIgnoreCase))
			{
				StubLog.Line($"[protect] {when}: корень не «{"Miami Graphics"}» - защиту не ставлю ({InstallRoot})");
			}
			else if (ProtectedFolder.IsProtected(InstallRoot))
			{
				StubLog.Line($"[protect] {when}: корень уже защищён ({InstallRoot})");
			}
			else if (ProtectedFolder.TryProtect(InstallRoot, out error))
			{
				StubLog.Line($"[protect] {when}: корень закрыт от записи без прав администратора ({InstallRoot})");
			}
			else
			{
				StubLog.Line($"[protect] {when}: защитить корень не вышло ({error}) - ставлю без защиты");
			}
		}
		catch (Exception ex)
		{
			StubLog.Line("[protect] " + when + ": " + ex.Message);
		}
	}

	private static string GetInstallerVersion()
	{
		try
		{
			Version version = Assembly.GetExecutingAssembly().GetName().Version;
			return ((object)version == null) ? "1.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
		}
		catch
		{
			return "1.0.0";
		}
	}

	private static void CreateShortcut(string lnkPath, string targetExe)
	{
		string directoryName = Path.GetDirectoryName(lnkPath);
		if (directoryName != null)
		{
			Directory.CreateDirectory(directoryName);
		}
		dynamic val = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell COM unavailable"));
		dynamic val2 = val.CreateShortcut(lnkPath);
		val2.TargetPath = targetExe;
		val2.WorkingDirectory = Path.GetDirectoryName(targetExe);
		val2.IconLocation = targetExe + ",0";
		val2.Save();
	}

	private static async Task WriteInstalledVersionMarkerFromServerAsync()
	{
		string version = "1.0.0";
		try
		{
			using HttpClient http = new HttpClient(new FragmentingHttpHandler(), disposeHandler: true)
			{
				Timeout = TimeSpan.FromSeconds(10.0)
			};
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, "https://api.miamigraphicsstorage.uk/rest/v1/app_versions?select=version&is_active=eq.true&order=published_at.desc&limit=1");
			using HttpResponseMessage resp = await http.SendAsync(req);
			if (resp.IsSuccessStatusCode)
			{
				Match match = Regex.Match(await resp.Content.ReadAsStringAsync(), "\"version\"\\s*:\\s*\"([^\"]+)\"");
				if (match.Success)
				{
					version = match.Groups[1].Value;
				}
			}
		}
		catch (Exception ex)
		{
			StubLog.Line("[final] supabase version probe failed: " + ex.Message);
		}
		try
		{
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config");
			Directory.CreateDirectory(text);
			string text2 = Path.Combine(text, "installed_version.txt.tmp");
			string destFileName = Path.Combine(text, "installed_version.txt");
			File.WriteAllText(text2, version);
			File.Move(text2, destFileName, overwrite: true);
			StubLog.Line("[final] installed_version marker = " + version);
		}
		catch (Exception ex2)
		{
			StubLog.Line("[final] write marker: " + ex2.Message);
		}
		await RecordSignedReleaseAsync();
	}

	private static async Task RecordSignedReleaseAsync()
	{
		try
		{
			using HttpClient http = new HttpClient(new FragmentingHttpHandler(), disposeHandler: true)
			{
				Timeout = TimeSpan.FromSeconds(10.0)
			};
			using JsonDocument jsonDocument = JsonDocument.Parse(await http.GetStringAsync("https://api.miamigraphicsstorage.uk/rest/v1/app_versions?select=version,release_sig&is_active=eq.true&order=published_at.desc&limit=1"));
			if (jsonDocument.RootElement.ValueKind != JsonValueKind.Array || jsonDocument.RootElement.GetArrayLength() == 0)
			{
				return;
			}
			ReleaseSigResult releaseSigResult = ReleaseSignature.Verify((jsonDocument.RootElement[0].TryGetProperty("release_sig", out var value) && value.ValueKind == JsonValueKind.String) ? value.GetString() : null, "public", GetInstallerVersion(), 0L);
			if (!releaseSigResult.Ok)
			{
				StubLog.Line($"[final] release_sig не принят: {releaseSigResult.Error} {releaseSigResult.Detail}");
				return;
			}
			ReleaseState.Save(releaseSigResult.Release);
			StubLog.Line("[final] release_state = " + releaseSigResult.Detail);
		}
		catch (Exception ex)
		{
			StubLog.Line("[final] release_sig: " + ex.Message);
		}
	}
}
