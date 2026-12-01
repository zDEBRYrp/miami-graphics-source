using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;
using Microsoft.Win32;

namespace MiamiGraphics.Core.PcDiag;

[SupportedOSPlatform("windows")]
public static class PcDiagApplier
{
	public sealed record TweakResult(bool Ok, string Message, bool RequiresRestart);

	public sealed record JournalEntry(string Id, DateTime AppliedAtUtc, Dictionary<string, string?> Previous, bool Reverted, DateTime? RevertedAtUtc);

	private sealed record JournalFile(bool RestorePointCreated, List<JournalEntry> Entries);

	internal sealed class JournalValueException : Exception
	{
		public JournalValueException(string key)
			: base(Loc.T("pcdiag.tweak.journalValueInvalid", ("key", key)))
		{
		}
	}

	private static readonly object Gate = new object();

	private static bool _migrated;

	private static bool _protectWarned;

	private static readonly Dictionary<string, (Func<Dictionary<string, string?>> Capture, Func<Dictionary<string, string?>, TweakResult> Do, Func<Dictionary<string, string?>, TweakResult> Undo)> Tweaks = new Dictionary<string, (Func<Dictionary<string, string>>, Func<Dictionary<string, string>, TweakResult>, Func<Dictionary<string, string>, TweakResult>)>(StringComparer.Ordinal)
	{
		["power-balanced"] = (CapturePower, ApplyPowerHigh, RevertPower),
		["power-saver"] = (CapturePower, ApplyPowerHigh, RevertPower),
		["gamedvr-on"] = (CaptureGameDvr, ApplyGameDvrOff, RevertGameDvr),
		["gamemode-off"] = (CaptureGameMode, ApplyGameModeOn, RevertGameMode),
		["transparency-on"] = (CaptureTransparency, ApplyTransparencyOff, RevertTransparency),
		["display-not-max-hz"] = (CaptureDisplay, ApplyDisplayMaxHz, RevertDisplay),
		["sysmain-off"] = (() => CaptureService("SysMain"), (Dictionary<string, string?> _) => RestoreService("SysMain"), (Dictionary<string, string?> d) => RevertService("SysMain", d)),
		["wsearch-off"] = (() => CaptureService("WSearch"), (Dictionary<string, string?> _) => RestoreService("WSearch"), (Dictionary<string, string?> d) => RevertService("WSearch", d)),
		["eventlog-off"] = (() => CaptureService("EventLog"), (Dictionary<string, string?> _) => RestoreService("EventLog"), (Dictionary<string, string?> d) => RevertService("EventLog", d)),
		["prefetch-off"] = (CapturePrefetch, ApplyPrefetchOn, RevertPrefetch),
		["pagefile-off"] = (CapturePagefile, ApplyPagefileAuto, RevertPagefile),
		["bcd-useplatformclock"] = (CaptureBcdClock, ApplyBcdClockOff, RevertBcdClock),
		["game-priority-normal"] = (CapturePriority, ApplyPriorityHigh, RevertPriority),
		["device-power-savings"] = (CapturePowerDetails, ApplyPowerDetails, RevertPowerDetails),
		["visualfx-full"] = (CaptureVisualFx, ApplyVisualFxPerf, RevertVisualFx),
		["mmcss-games"] = (CaptureMmcss, ApplyMmcss, RevertMmcss),
		["system-responsiveness"] = (CaptureSysResp, ApplySysResp, RevertSysResp),
		["gamebar-nexus-off"] = (CaptureNexus, ApplyNexusOff, RevertNexus),
		["stickykeys-off"] = (CaptureSticky, ApplyStickyOff, RevertSticky),
		["mouse-accel-off"] = (CaptureMouseAccel, ApplyMouseAccelOff, RevertMouseAccel),
		["w32-priority-separation"] = (CaptureW32Ps, ApplyW32Ps, RevertW32Ps),
		["network-throttling-off"] = (CaptureNetThrottle, ApplyNetThrottleOff, RevertNetThrottle),
		["commandline-clean"] = (CaptureCommandline, ApplyCommandlineClean, RevertCommandline),
		["shader-cache-clean"] = (CaptureNothing, ApplyShaderClean, NoRevert),
		["temp-clean"] = (CaptureNothing, ApplyTempClean, NoRevert),
		["nvidia-profile"] = (CaptureNothing, ApplyNvidiaProfile, RevertNvidiaProfile),
		["hags-on"] = (CaptureHags, ApplyHagsOn, RevertHags),
		["fso-off-gta"] = (CaptureFso, ApplyFsoOff, RevertFso),
		["power-throttling-gta"] = (CapturePowerThrottle, ApplyPowerThrottleOff, RevertPowerThrottle),
		["widgets-off"] = (CaptureWidgets, ApplyWidgetsOff, RevertWidgets),
		["background-apps-off"] = (CaptureBgApps, ApplyBgAppsOff, RevertBgApps)
	};

	private const string HighPerfGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

	private const string GcsPath = "System\\GameConfigStore";

	private const string DvrPath = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\GameDVR";

	private const string GameBarPath = "SOFTWARE\\Microsoft\\GameBar";

	private const string PersonalizePath = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize";

	private const string PrefetchPath = "SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management\\PrefetchParameters";

	private const string IfeoGta = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options\\GTA5.exe\\PerfOptions";

	private const string SubProcessor = "54533251-82be-4824-96c1-47b60b740d00";

	private const string ProcThrottleMin = "893dee8e-2bef-41e0-89c6-b55d0929964c";

	private const string SubUsb = "2a737441-1930-4402-8d77-b2bebba308a3";

	private const string UsbSelectiveSuspend = "48e6b7a6-50f5-4782-a5d4-53bb8f07e226";

	private const string SubPcie = "501a4d13-42af-4429-9fd1-a8218c268e20";

	private const string PcieAspm = "ee12f906-d277-404b-b6da-e5fa1a576df5";

	private const string VisualFxPath = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\VisualEffects";

	private const string DesktopPath = "Control Panel\\Desktop";

	private const string SystemProfile = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile";

	private const string GamesTask = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games";

	private const string PriorityControl = "SYSTEM\\CurrentControlSet\\Control\\PriorityControl";

	private const string MousePath = "Control Panel\\Mouse";

	private const string StickyPath = "Control Panel\\Accessibility\\StickyKeys";

	private const string TogglePath = "Control Panel\\Accessibility\\ToggleKeys";

	private const string FilterPath = "Control Panel\\Accessibility\\Keyboard Response";

	private const string GraphicsDrivers = "SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers";

	private const string CompatLayers = "Software\\Microsoft\\Windows NT\\CurrentVersion\\AppCompatFlags\\Layers";

	private const string DshPolicy = "SOFTWARE\\Policies\\Microsoft\\Dsh";

	private const string BgAccess = "Software\\Microsoft\\Windows\\CurrentVersion\\BackgroundAccessApplications";

	private const string FsoFlag = "DISABLEDXMAXIMIZEDWINDOWEDMODE";

	private static string JournalDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MiamiGraphics", "pcdiag");

	private static string JournalPath => Path.Combine(JournalDir, "journal.json");

	private static string LegacyJournalPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "pcdiag", "journal.json");

	public static IReadOnlyList<JournalEntry> ReadJournal()
	{
		lock (Gate)
		{
			return Load().Entries;
		}
	}

	private static void EnsureJournalDir()
	{
		if (!ProtectedFolder.IsProtected(JournalDir) && !ProtectedFolder.TryProtect(JournalDir, out string error) && !_protectWarned)
		{
			_protectWarned = true;
			Console.WriteLine("[pcdiag] папку журнала не удалось защитить (" + error + ") - журнал проверяется по значениям");
		}
		if (_migrated)
		{
			return;
		}
		_migrated = true;
		try
		{
			if (!File.Exists(JournalPath) && File.Exists(LegacyJournalPath))
			{
				JournalFile journalFile = JsonSerializer.Deserialize<JournalFile>(File.ReadAllText(LegacyJournalPath));
				if (journalFile != null)
				{
					Save(journalFile);
				}
				File.Delete(LegacyJournalPath);
				Console.WriteLine("[pcdiag] журнал перенесён из LocalAppData в ProgramData");
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[pcdiag] перенос журнала не удался: " + ex.Message);
		}
	}

	private static JournalFile Load()
	{
		EnsureJournalDir();
		try
		{
			if (File.Exists(JournalPath))
			{
				return JsonSerializer.Deserialize<JournalFile>(File.ReadAllText(JournalPath)) ?? new JournalFile(RestorePointCreated: false, new List<JournalEntry>());
			}
		}
		catch
		{
		}
		return new JournalFile(RestorePointCreated: false, new List<JournalEntry>());
	}

	private static void Save(JournalFile f)
	{
		Directory.CreateDirectory(JournalDir);
		string text = JournalPath + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(f, new JsonSerializerOptions
		{
			WriteIndented = true
		}));
		File.Move(text, JournalPath, overwrite: true);
	}

	public static bool CanApply(string findingId)
	{
		return Tweaks.ContainsKey(findingId);
	}

	public static TweakResult Apply(string findingId)
	{
		if (!Tweaks.TryGetValue(findingId, out (Func<Dictionary<string, string>>, Func<Dictionary<string, string>, TweakResult>, Func<Dictionary<string, string>, TweakResult>) value))
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.tweak.noAutoFix", ("id", findingId)), RequiresRestart: false);
		}
		lock (Gate)
		{
			JournalFile journalFile = Load();
			string text = "";
			if (!journalFile.RestorePointCreated)
			{
				TweakResult tweakResult = TryCreateRestorePoint();
				text = " " + (tweakResult.Ok ? Loc.T("pcdiag.tweak.restorePointCreated") : Loc.T("pcdiag.tweak.restorePointStatus", ("message", tweakResult.Message)));
				journalFile = journalFile with
				{
					RestorePointCreated = true
				};
			}
			Dictionary<string, string> dictionary;
			try
			{
				dictionary = value.Item1();
			}
			catch (Exception ex)
			{
				return new TweakResult(Ok: false, Loc.T("pcdiag.tweak.captureFailed", ("message", ex.Message)), RequiresRestart: false);
			}
			TweakResult tweakResult2;
			try
			{
				tweakResult2 = value.Item2(dictionary);
			}
			catch (Exception ex2)
			{
				tweakResult2 = new TweakResult(Ok: false, ex2.Message, RequiresRestart: false);
			}
			if (tweakResult2.Ok)
			{
				journalFile.Entries.Add(new JournalEntry(findingId, DateTime.UtcNow, dictionary, Reverted: false, null));
				Save(journalFile);
				tweakResult2 = tweakResult2 with
				{
					Message = tweakResult2.Message + text
				};
			}
			return tweakResult2;
		}
	}

	public static TweakResult Revert(string findingId)
	{
		if (!Tweaks.TryGetValue(findingId, out (Func<Dictionary<string, string>>, Func<Dictionary<string, string>, TweakResult>, Func<Dictionary<string, string>, TweakResult>) value))
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.tweak.noRevert", ("id", findingId)), RequiresRestart: false);
		}
		lock (Gate)
		{
			JournalFile journalFile = Load();
			JournalEntry journalEntry = journalFile.Entries.LastOrDefault((JournalEntry e) => e.Id == findingId && !e.Reverted);
			if ((object)journalEntry == null)
			{
				return new TweakResult(Ok: false, Loc.T("pcdiag.tweak.nothingToRevert"), RequiresRestart: false);
			}
			TweakResult tweakResult;
			try
			{
				tweakResult = value.Item3(journalEntry.Previous);
			}
			catch (Exception ex)
			{
				tweakResult = new TweakResult(Ok: false, ex.Message, RequiresRestart: false);
			}
			if (tweakResult.Ok)
			{
				int index = journalFile.Entries.IndexOf(journalEntry);
				journalFile.Entries[index] = journalEntry with
				{
					Reverted = true,
					RevertedAtUtc = DateTime.UtcNow
				};
				Save(journalFile);
			}
			return tweakResult;
		}
	}

	private static TweakResult TryCreateRestorePoint()
	{
		try
		{
			ManagementClass managementClass = new ManagementClass(new ManagementScope("\\\\.\\root\\default"), new ManagementPath("SystemRestore"), null);
			ManagementBaseObject methodParameters = managementClass.GetMethodParameters("CreateRestorePoint");
			methodParameters["Description"] = Loc.T("pcdiag.restorePointName");
			methodParameters["RestorePointType"] = 12;
			methodParameters["EventType"] = 100;
			int num = Convert.ToInt32(managementClass.InvokeMethod("CreateRestorePoint", methodParameters, null)["ReturnValue"], CultureInfo.InvariantCulture);
			return (num == 0) ? new TweakResult(Ok: true, "", RequiresRestart: false) : new TweakResult(Ok: false, Loc.T("pcdiag.restorePointCode", ("code", num)), RequiresRestart: false);
		}
		catch (Exception ex)
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.restorePointUnavailable", ("message", ex.Message)), RequiresRestart: false);
		}
	}

	internal static string SystemToolPath(string file)
	{
		if (string.IsNullOrWhiteSpace(file) || file.IndexOfAny(new char[3] { '\\', '/', ':' }) >= 0)
		{
			throw new InvalidOperationException(Loc.T("pcdiag.toolNotStarted", ("file", file)));
		}
		string path = (Path.HasExtension(file) ? file : (file + ".exe"));
		return Path.Combine(Environment.SystemDirectory, path);
	}

	internal static (int Code, string Output) RunTool(string file, string args)
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Encoding encoding;
		try
		{
			encoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
		}
		catch
		{
			encoding = Encoding.Default;
		}
		using Process process = Process.Start(new ProcessStartInfo(SystemToolPath(file), args)
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = encoding,
			StandardErrorEncoding = encoding,
			UseShellExecute = false,
			CreateNoWindow = true
		}) ?? throw new InvalidOperationException(Loc.T("pcdiag.toolNotStarted", ("file", file)));
		string text = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
		process.WaitForExit(15000);
		return (Code: process.ExitCode, Output: text.Trim());
	}

	private static string? ReadReg(RegistryKey root, string path, string name)
	{
		using RegistryKey registryKey = root.OpenSubKey(path);
		return (registryKey?.GetValue(name))?.ToString();
	}

	private static void WriteRegDword(RegistryKey root, string path, string name, int? value)
	{
		using RegistryKey registryKey = root.CreateSubKey(path);
		if (!value.HasValue)
		{
			try
			{
				registryKey.DeleteValue(name);
				return;
			}
			catch
			{
				return;
			}
		}
		registryKey.SetValue(name, value.Value, RegistryValueKind.DWord);
	}

	private static int? ParseInt(string? s)
	{
		if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return result;
	}

	private static int? JournalInt(Dictionary<string, string?> prev, string key, int min, int max)
	{
		string valueOrDefault = prev.GetValueOrDefault(key);
		if (valueOrDefault == null)
		{
			return null;
		}
		int? num = ParseInt(valueOrDefault);
		if (!num.HasValue || num < min || num > max)
		{
			throw new JournalValueException(key);
		}
		return num;
	}

	private static string? JournalOneOf(Dictionary<string, string?> prev, string key, params string[] allowed)
	{
		string s = prev.GetValueOrDefault(key);
		if (s == null)
		{
			return null;
		}
		return allowed.FirstOrDefault((string a) => a.Equals(s, StringComparison.OrdinalIgnoreCase)) ?? throw new JournalValueException(key);
	}

	private static string? JournalDigits(Dictionary<string, string?> prev, string key, int maxLen = 10)
	{
		string valueOrDefault = prev.GetValueOrDefault(key);
		if (valueOrDefault == null)
		{
			return null;
		}
		if (valueOrDefault.Length == 0 || valueOrDefault.Length > maxLen || !valueOrDefault.All(char.IsAsciiDigit))
		{
			throw new JournalValueException(key);
		}
		return valueOrDefault;
	}

	private static bool SamePath(string? journal, string? current)
	{
		if (string.IsNullOrWhiteSpace(journal) || string.IsNullOrWhiteSpace(current))
		{
			return false;
		}
		try
		{
			return string.Equals(Path.GetFullPath(journal), Path.GetFullPath(current), StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	private static Dictionary<string, string?> CapturePower()
	{
		var (num, input) = RunTool("powercfg", "/getactivescheme");
		if (num != 0)
		{
			throw new InvalidOperationException(Loc.T("pcdiag.powercfgNoResponse"));
		}
		Match match = Regex.Match(input, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
		if (!match.Success)
		{
			throw new InvalidOperationException(Loc.T("pcdiag.schemeUnreadable"));
		}
		return new Dictionary<string, string> { ["scheme"] = match.Value };
	}

	private static TweakResult ApplyPowerHigh(Dictionary<string, string?> prev)
	{
		var (num, text) = RunTool("powercfg", "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
		if (num != 0)
		{
			return new TweakResult(Ok: false, "powercfg: " + text, RequiresRestart: false);
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.powerHighOn"), RequiresRestart: false);
	}

	private static TweakResult RevertPower(Dictionary<string, string?> prev)
	{
		string valueOrDefault = prev.GetValueOrDefault("scheme");
		if (string.IsNullOrEmpty(valueOrDefault))
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.tweak.noPrevScheme"), RequiresRestart: false);
		}
		if (!Guid.TryParseExact(valueOrDefault, "D", out var result))
		{
			throw new JournalValueException("scheme");
		}
		var (num, text) = RunTool("powercfg", $"/setactive {result:D}");
		if (num != 0)
		{
			return new TweakResult(Ok: false, "powercfg: " + text, RequiresRestart: false);
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.powerReverted"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CaptureGameDvr()
	{
		return new Dictionary<string, string>
		{
			["gcs"] = ReadReg(Registry.CurrentUser, "System\\GameConfigStore", "GameDVR_Enabled"),
			["cap"] = ReadReg(Registry.CurrentUser, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\GameDVR", "AppCaptureEnabled")
		};
	}

	private static TweakResult ApplyGameDvrOff(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.CurrentUser, "System\\GameConfigStore", "GameDVR_Enabled", 0);
		WriteRegDword(Registry.CurrentUser, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\GameDVR", "AppCaptureEnabled", 0);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.gameDvrOff"), RequiresRestart: false);
	}

	private static TweakResult RevertGameDvr(Dictionary<string, string?> prev)
	{
		int? value = JournalInt(prev, "gcs", 0, 1);
		int? value2 = JournalInt(prev, "cap", 0, 1);
		WriteRegDword(Registry.CurrentUser, "System\\GameConfigStore", "GameDVR_Enabled", value);
		WriteRegDword(Registry.CurrentUser, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\GameDVR", "AppCaptureEnabled", value2);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.gameDvrReverted"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CaptureGameMode()
	{
		return new Dictionary<string, string> { ["v"] = ReadReg(Registry.CurrentUser, "SOFTWARE\\Microsoft\\GameBar", "AutoGameModeEnabled") };
	}

	private static TweakResult ApplyGameModeOn(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.CurrentUser, "SOFTWARE\\Microsoft\\GameBar", "AutoGameModeEnabled", 1);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.gameModeOn"), RequiresRestart: false);
	}

	private static TweakResult RevertGameMode(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.CurrentUser, "SOFTWARE\\Microsoft\\GameBar", "AutoGameModeEnabled", JournalInt(prev, "v", 0, 1));
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.gameModeReverted"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CaptureTransparency()
	{
		return new Dictionary<string, string> { ["v"] = ReadReg(Registry.CurrentUser, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "EnableTransparency") };
	}

	private static TweakResult ApplyTransparencyOff(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.CurrentUser, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "EnableTransparency", 0);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.transparencyOff"), RequiresRestart: false);
	}

	private static TweakResult RevertTransparency(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.CurrentUser, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "EnableTransparency", JournalInt(prev, "v", 0, 1));
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.transparencyReverted"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CaptureDisplay()
	{
		(int, int) tuple = PcDiagDisplay.Current();
		return new Dictionary<string, string> { ["hz"] = tuple.Item1.ToString(CultureInfo.InvariantCulture) };
	}

	private static TweakResult ApplyDisplayMaxHz(Dictionary<string, string?> prev)
	{
		(int, int) tuple = PcDiagDisplay.Current();
		if (tuple.Item2 <= tuple.Item1)
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.tweak.displayAlreadyMax"), RequiresRestart: false);
		}
		if (!PcDiagDisplay.SetHz(tuple.Item2))
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.tweak.displayRefusedFullscreen"), RequiresRestart: false);
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.displaySetHz", ("hz", tuple.Item2)), RequiresRestart: false);
	}

	private static TweakResult RevertDisplay(Dictionary<string, string?> prev)
	{
		int? num = JournalInt(prev, "hz", 24, 1000);
		if (!num.HasValue)
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.tweak.noPrevHz"), RequiresRestart: false);
		}
		if (!PcDiagDisplay.SetHz(num.Value))
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.tweak.displayRefused"), RequiresRestart: false);
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.displayRevertedHz", ("hz", num.Value)), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CaptureService(string name)
	{
		string value = null;
		string value2 = null;
		using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("SELECT State, StartMode FROM Win32_Service WHERE Name = '" + name + "'");
		foreach (ManagementObject item in managementObjectSearcher.Get())
		{
			value = item["StartMode"]?.ToString();
			value2 = item["State"]?.ToString();
		}
		return new Dictionary<string, string>
		{
			["startMode"] = value,
			["state"] = value2
		};
	}

	private static TweakResult RestoreService(string name)
	{
		var (num, text) = RunTool("sc.exe", "config " + name + " start= auto");
		if (num != 0)
		{
			return new TweakResult(Ok: false, "sc config: " + text, RequiresRestart: false);
		}
		var (num2, text2) = RunTool("sc.exe", "start " + name);
		if (num2 != 0 && !text2.Contains("1056"))
		{
			return new TweakResult(Ok: false, "sc start: " + text2, RequiresRestart: false);
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.serviceOn", ("name", name)), RequiresRestart: false);
	}

	private static TweakResult RevertService(string name, Dictionary<string, string?> prev)
	{
		string valueOrDefault = prev.GetValueOrDefault("startMode");
		string text;
		if (valueOrDefault == "Disabled")
		{
			text = "disabled";
		}
		else
		{
			text = ((!(valueOrDefault == "Manual")) ? "auto" : "demand");
		}
		string text2 = text;
		var (num, text3) = RunTool("sc.exe", "config " + name + " start= " + text2);
		if (num != 0)
		{
			return new TweakResult(Ok: false, "sc config: " + text3, RequiresRestart: false);
		}
		if (prev.GetValueOrDefault("state") != "Running")
		{
			RunTool("sc.exe", "stop " + name);
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.serviceReverted", ("name", name)), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CapturePrefetch()
	{
		return new Dictionary<string, string> { ["v"] = ReadReg(Registry.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management\\PrefetchParameters", "EnablePrefetcher") };
	}

	private static TweakResult ApplyPrefetchOn(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management\\PrefetchParameters", "EnablePrefetcher", 3);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.prefetchOn"), RequiresRestart: false);
	}

	private static TweakResult RevertPrefetch(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management\\PrefetchParameters", "EnablePrefetcher", JournalInt(prev, "v", 0, 3));
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.prefetchReverted"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CapturePagefile()
	{
		bool flag = false;
		using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("SELECT AutomaticManagedPagefile FROM Win32_ComputerSystem");
		bool flag2 = default;
		foreach (ManagementObject item in managementObjectSearcher.Get())
		{
			object obj = item["AutomaticManagedPagefile"];
			int num;
			if (obj is bool)
			{
				flag2 = (bool)obj;
				num = 1;
			}
			else
			{
				num = 0;
			}
			flag = (byte)((uint)num & (flag2 ? 1u : 0u)) != 0;
		}
		return new Dictionary<string, string> { ["auto"] = (flag ? "1" : "0") };
	}

	private static TweakResult ApplyPagefileAuto(Dictionary<string, string?> prev)
	{
		using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("SELECT * FROM Win32_ComputerSystem");
		foreach (ManagementObject item in managementObjectSearcher.Get())
		{
			item["AutomaticManagedPagefile"] = true;
			item.Put();
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.pagefileAuto"), RequiresRestart: true);
	}

	private static TweakResult RevertPagefile(Dictionary<string, string?> prev)
	{
		if (prev.GetValueOrDefault("auto") == "1")
		{
			return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.pagefileWasAuto"), RequiresRestart: false);
		}
		using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("SELECT * FROM Win32_ComputerSystem");
		foreach (ManagementObject item in managementObjectSearcher.Get())
		{
			item["AutomaticManagedPagefile"] = false;
			item.Put();
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.pagefileReverted"), RequiresRestart: true);
	}

	private static Dictionary<string, string?> CaptureBcdClock()
	{
		return new Dictionary<string, string> { ["was"] = "true" };
	}

	private static TweakResult ApplyBcdClockOff(Dictionary<string, string?> prev)
	{
		var (num, text) = RunTool("bcdedit", "/deletevalue useplatformclock");
		if (num != 0)
		{
			return new TweakResult(Ok: false, "bcdedit: " + text, RequiresRestart: false);
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.bcdClockRemoved"), RequiresRestart: true);
	}

	private static TweakResult RevertBcdClock(Dictionary<string, string?> prev)
	{
		var (num, text) = RunTool("bcdedit", "/set useplatformclock true");
		if (num != 0)
		{
			return new TweakResult(Ok: false, "bcdedit: " + text, RequiresRestart: false);
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.bcdClockReverted"), RequiresRestart: true);
	}

	private static Dictionary<string, string?> CapturePriority()
	{
		return new Dictionary<string, string> { ["cpuPrio"] = ReadReg(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options\\GTA5.exe\\PerfOptions", "CpuPriorityClass") };
	}

	private static TweakResult ApplyPriorityHigh(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options\\GTA5.exe\\PerfOptions", "CpuPriorityClass", 3);
		string text = "";
		Process[] processesByName = Process.GetProcessesByName("GTA5");
		foreach (Process process in processesByName)
		{
			try
			{
				process.PriorityClass = ProcessPriorityClass.High;
				text = " " + Loc.T("pcdiag.tweak.priorityLiveRaised");
			}
			catch
			{
				text = " " + Loc.T("pcdiag.tweak.priorityLiveFailed");
			}
			finally
			{
				process.Dispose();
			}
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.priorityHigh") + text, RequiresRestart: false);
	}

	private static TweakResult RevertPriority(Dictionary<string, string?> prev)
	{
		int? num = JournalInt(prev, "cpuPrio", 1, 6);
		if (num == 4)
		{
			throw new JournalValueException("cpuPrio");
		}
		WriteRegDword(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options\\GTA5.exe\\PerfOptions", "CpuPriorityClass", num);
		Process[] processesByName = Process.GetProcessesByName("GTA5");
		foreach (Process process in processesByName)
		{
			try
			{
				process.PriorityClass = ProcessPriorityClass.Normal;
			}
			catch
			{
			}
			finally
			{
				process.Dispose();
			}
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.priorityReverted"), RequiresRestart: false);
	}

	private static int? GetAc(string sub, string setting)
	{
		var (num, input) = RunTool("powercfg", "/getacvalueindex scheme_current " + sub + " " + setting);
		if (num != 0)
		{
			return null;
		}
		Match match = Regex.Match(input, "0x([0-9a-fA-F]+)");
		if (!match.Success)
		{
			return null;
		}
		return Convert.ToInt32(match.Groups[1].Value, 16);
	}

	private static TweakResult SetAc(string sub, string setting, int value)
	{
		var (num, message) = RunTool("powercfg", $"/setacvalueindex scheme_current {sub} {setting} {value}");
		if (num != 0)
		{
			return new TweakResult(Ok: false, message, RequiresRestart: false);
		}
		return new TweakResult(Ok: true, "", RequiresRestart: false);
	}

	private static Dictionary<string, string?> CapturePowerDetails()
	{
		return new Dictionary<string, string>
		{
			["minProc"] = GetAc("54533251-82be-4824-96c1-47b60b740d00", "893dee8e-2bef-41e0-89c6-b55d0929964c")?.ToString(CultureInfo.InvariantCulture),
			["usb"] = GetAc("2a737441-1930-4402-8d77-b2bebba308a3", "48e6b7a6-50f5-4782-a5d4-53bb8f07e226")?.ToString(CultureInfo.InvariantCulture),
			["aspm"] = GetAc("501a4d13-42af-4429-9fd1-a8218c268e20", "ee12f906-d277-404b-b6da-e5fa1a576df5")?.ToString(CultureInfo.InvariantCulture)
		};
	}

	private static TweakResult ApplyPowerDetails(Dictionary<string, string?> prev)
	{
		TweakResult tweakResult = SetAc("54533251-82be-4824-96c1-47b60b740d00", "893dee8e-2bef-41e0-89c6-b55d0929964c", 100);
		TweakResult tweakResult2 = SetAc("2a737441-1930-4402-8d77-b2bebba308a3", "48e6b7a6-50f5-4782-a5d4-53bb8f07e226", 0);
		TweakResult tweakResult3 = SetAc("501a4d13-42af-4429-9fd1-a8218c268e20", "ee12f906-d277-404b-b6da-e5fa1a576df5", 0);
		if (!tweakResult.Ok || !tweakResult2.Ok || !tweakResult3.Ok)
		{
			return new TweakResult(Ok: false, string.Join("; ", from r in new TweakResult[3] { tweakResult, tweakResult2, tweakResult3 }
				where !r.Ok
				select r.Message), RequiresRestart: false);
		}
		RunTool("powercfg", "/setactive scheme_current");
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.devicePowerOff"), RequiresRestart: false);
	}

	private static TweakResult RevertPowerDetails(Dictionary<string, string?> prev)
	{
		int? num = JournalInt(prev, "minProc", 0, 100);
		int? num2 = JournalInt(prev, "usb", 0, 1);
		int? num3 = JournalInt(prev, "aspm", 0, 2);
		if (num.HasValue)
		{
			SetAc("54533251-82be-4824-96c1-47b60b740d00", "893dee8e-2bef-41e0-89c6-b55d0929964c", num.Value);
		}
		if (num2.HasValue)
		{
			SetAc("2a737441-1930-4402-8d77-b2bebba308a3", "48e6b7a6-50f5-4782-a5d4-53bb8f07e226", num2.Value);
		}
		if (num3.HasValue)
		{
			SetAc("501a4d13-42af-4429-9fd1-a8218c268e20", "ee12f906-d277-404b-b6da-e5fa1a576df5", num3.Value);
		}
		RunTool("powercfg", "/setactive scheme_current");
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.devicePowerReverted"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CaptureVisualFx()
	{
		return new Dictionary<string, string>
		{
			["setting"] = ReadReg(Registry.CurrentUser, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\VisualEffects", "VisualFXSetting"),
			["fontSmoothing"] = ReadReg(Registry.CurrentUser, "Control Panel\\Desktop", "FontSmoothing")
		};
	}

	private static TweakResult ApplyVisualFxPerf(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.CurrentUser, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\VisualEffects", "VisualFXSetting", 2);
		using (RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Control Panel\\Desktop"))
		{
			registryKey.SetValue("FontSmoothing", "2", RegistryValueKind.String);
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.visualFxPerf"), RequiresRestart: false);
	}

	private static TweakResult RevertVisualFx(Dictionary<string, string?> prev)
	{
		int? value = JournalInt(prev, "setting", 0, 3);
		string text = JournalDigits(prev, "fontSmoothing", 2);
		WriteRegDword(Registry.CurrentUser, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\VisualEffects", "VisualFXSetting", value);
		using (RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Control Panel\\Desktop"))
		{
			if (text == null)
			{
				try
				{
					registryKey.DeleteValue("FontSmoothing");
				}
				catch
				{
				}
			}
			else
			{
				registryKey.SetValue("FontSmoothing", text, RegistryValueKind.String);
			}
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.visualFxReverted"), RequiresRestart: false);
	}

	private static string? ReadRegAny(RegistryKey root, string path, string name)
	{
		using RegistryKey registryKey = root.OpenSubKey(path);
		return registryKey?.GetValue(name)?.ToString();
	}

	private static void WriteRegString(RegistryKey root, string path, string name, string? value)
	{
		using RegistryKey registryKey = root.CreateSubKey(path);
		if (value == null)
		{
			try
			{
				registryKey.DeleteValue(name);
				return;
			}
			catch
			{
				return;
			}
		}
		registryKey.SetValue(name, value, RegistryValueKind.String);
	}

	private static Dictionary<string, string?> CaptureMmcss()
	{
		return new Dictionary<string, string>
		{
			["gpuPrio"] = ReadRegAny(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "GPU Priority"),
			["prio"] = ReadRegAny(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "Priority"),
			["schedCat"] = ReadRegAny(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "Scheduling Category"),
			["sfio"] = ReadRegAny(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "SFIO Priority")
		};
	}

	private static TweakResult ApplyMmcss(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "GPU Priority", 8);
		WriteRegDword(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "Priority", 6);
		WriteRegString(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "Scheduling Category", "High");
		WriteRegString(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "SFIO Priority", "High");
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.mmcssOn"), RequiresRestart: false);
	}

	private static TweakResult RevertMmcss(Dictionary<string, string?> prev)
	{
		int? value = JournalInt(prev, "gpuPrio", 0, 31);
		int? value2 = JournalInt(prev, "prio", 1, 8);
		string value3 = JournalOneOf(prev, "schedCat", "High", "Medium", "Low");
		string value4 = JournalOneOf(prev, "sfio", "High", "Normal", "Low", "Idle");
		WriteRegDword(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "GPU Priority", value);
		WriteRegDword(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "Priority", value2);
		WriteRegString(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "Scheduling Category", value3);
		WriteRegString(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "SFIO Priority", value4);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.mmcssReverted"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CaptureSysResp()
	{
		return new Dictionary<string, string> { ["v"] = ReadRegAny(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile", "SystemResponsiveness") };
	}

	private static TweakResult ApplySysResp(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile", "SystemResponsiveness", 10);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.sysRespOn"), RequiresRestart: false);
	}

	private static TweakResult RevertSysResp(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile", "SystemResponsiveness", JournalInt(prev, "v", 0, 100));
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.sysRespReverted"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CaptureNetThrottle()
	{
		return new Dictionary<string, string> { ["v"] = ReadRegAny(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile", "NetworkThrottlingIndex") };
	}

	private static TweakResult ApplyNetThrottleOff(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile", "NetworkThrottlingIndex", -1);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.netThrottleOff"), RequiresRestart: false);
	}

	private static TweakResult RevertNetThrottle(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile", "NetworkThrottlingIndex", JournalInt(prev, "v", -1, 70));
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.netThrottleReverted"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CaptureNexus()
	{
		return new Dictionary<string, string> { ["v"] = ReadRegAny(Registry.CurrentUser, "SOFTWARE\\Microsoft\\GameBar", "UseNexusForGameBarEnabled") };
	}

	private static TweakResult ApplyNexusOff(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.CurrentUser, "SOFTWARE\\Microsoft\\GameBar", "UseNexusForGameBarEnabled", 0);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.nexusOff"), RequiresRestart: false);
	}

	private static TweakResult RevertNexus(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.CurrentUser, "SOFTWARE\\Microsoft\\GameBar", "UseNexusForGameBarEnabled", JournalInt(prev, "v", 0, 1));
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.nexusReverted"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CaptureSticky()
	{
		return new Dictionary<string, string>
		{
			["sticky"] = ReadRegAny(Registry.CurrentUser, "Control Panel\\Accessibility\\StickyKeys", "Flags"),
			["toggle"] = ReadRegAny(Registry.CurrentUser, "Control Panel\\Accessibility\\ToggleKeys", "Flags"),
			["filter"] = ReadRegAny(Registry.CurrentUser, "Control Panel\\Accessibility\\Keyboard Response", "Flags")
		};
	}

	private static TweakResult ApplyStickyOff(Dictionary<string, string?> prev)
	{
		WriteRegString(Registry.CurrentUser, "Control Panel\\Accessibility\\StickyKeys", "Flags", "506");
		WriteRegString(Registry.CurrentUser, "Control Panel\\Accessibility\\ToggleKeys", "Flags", "58");
		WriteRegString(Registry.CurrentUser, "Control Panel\\Accessibility\\Keyboard Response", "Flags", "122");
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.stickyOff"), RequiresRestart: false);
	}

	private static TweakResult RevertSticky(Dictionary<string, string?> prev)
	{
		string value = JournalDigits(prev, "sticky");
		string value2 = JournalDigits(prev, "toggle");
		string value3 = JournalDigits(prev, "filter");
		WriteRegString(Registry.CurrentUser, "Control Panel\\Accessibility\\StickyKeys", "Flags", value);
		WriteRegString(Registry.CurrentUser, "Control Panel\\Accessibility\\ToggleKeys", "Flags", value2);
		WriteRegString(Registry.CurrentUser, "Control Panel\\Accessibility\\Keyboard Response", "Flags", value3);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.stickyReverted"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CaptureMouseAccel()
	{
		return new Dictionary<string, string>
		{
			["speed"] = ReadRegAny(Registry.CurrentUser, "Control Panel\\Mouse", "MouseSpeed"),
			["t1"] = ReadRegAny(Registry.CurrentUser, "Control Panel\\Mouse", "MouseThreshold1"),
			["t2"] = ReadRegAny(Registry.CurrentUser, "Control Panel\\Mouse", "MouseThreshold2")
		};
	}

	private static TweakResult ApplyMouseAccelOff(Dictionary<string, string?> prev)
	{
		WriteRegString(Registry.CurrentUser, "Control Panel\\Mouse", "MouseSpeed", "0");
		WriteRegString(Registry.CurrentUser, "Control Panel\\Mouse", "MouseThreshold1", "0");
		WriteRegString(Registry.CurrentUser, "Control Panel\\Mouse", "MouseThreshold2", "0");
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.mouseAccelOff"), RequiresRestart: false);
	}

	private static TweakResult RevertMouseAccel(Dictionary<string, string?> prev)
	{
		string value = JournalDigits(prev, "speed");
		string value2 = JournalDigits(prev, "t1");
		string value3 = JournalDigits(prev, "t2");
		WriteRegString(Registry.CurrentUser, "Control Panel\\Mouse", "MouseSpeed", value);
		WriteRegString(Registry.CurrentUser, "Control Panel\\Mouse", "MouseThreshold1", value2);
		WriteRegString(Registry.CurrentUser, "Control Panel\\Mouse", "MouseThreshold2", value3);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.mouseAccelReverted"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CaptureW32Ps()
	{
		return new Dictionary<string, string> { ["v"] = ReadRegAny(Registry.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\PriorityControl", "Win32PrioritySeparation") };
	}

	private static TweakResult ApplyW32Ps(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\PriorityControl", "Win32PrioritySeparation", 38);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.w32PsOn"), RequiresRestart: false);
	}

	private static TweakResult RevertW32Ps(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\PriorityControl", "Win32PrioritySeparation", JournalInt(prev, "v", 0, 63) ?? 2);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.w32PsReverted"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CaptureHags()
	{
		return new Dictionary<string, string> { ["v"] = ReadRegAny(Registry.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers", "HwSchMode") };
	}

	private static TweakResult ApplyHagsOn(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers", "HwSchMode", 2);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.hagsOn"), RequiresRestart: true);
	}

	private static TweakResult RevertHags(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers", "HwSchMode", JournalInt(prev, "v", 1, 2));
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.hagsReverted"), RequiresRestart: true);
	}

	internal static string? FindGta5Exe()
	{
		try
		{
			string text = new HardwareLocator().FindGtaPath();
			if (string.IsNullOrWhiteSpace(text))
			{
				return null;
			}
			string text2 = Path.Combine(text, "GTA5.exe");
			return File.Exists(text2) ? text2 : null;
		}
		catch
		{
			return null;
		}
	}

	private static Dictionary<string, string?> CaptureFso()
	{
		string text = FindGta5Exe() ?? throw new InvalidOperationException(Loc.T("pcdiag.gta5ExeNotFound"));
		return new Dictionary<string, string>
		{
			["exe"] = text,
			["v"] = ReadRegAny(Registry.CurrentUser, "Software\\Microsoft\\Windows NT\\CurrentVersion\\AppCompatFlags\\Layers", text)
		};
	}

	private static TweakResult ApplyFsoOff(Dictionary<string, string?> prev)
	{
		string valueOrDefault = prev.GetValueOrDefault("exe");
		if (valueOrDefault == null)
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.gta5ExeNotFound"), RequiresRestart: false);
		}
		string valueOrDefault2 = prev.GetValueOrDefault("v");
		string value;
		if (string.IsNullOrWhiteSpace(valueOrDefault2))
		{
			value = "~ DISABLEDXMAXIMIZEDWINDOWEDMODE";
		}
		else
		{
			value = (valueOrDefault2.Contains("DISABLEDXMAXIMIZEDWINDOWEDMODE", StringComparison.OrdinalIgnoreCase) ? valueOrDefault2 : (valueOrDefault2 + " DISABLEDXMAXIMIZEDWINDOWEDMODE"));
		}
		WriteRegString(Registry.CurrentUser, "Software\\Microsoft\\Windows NT\\CurrentVersion\\AppCompatFlags\\Layers", valueOrDefault, value);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.fsoOff"), RequiresRestart: false);
	}

	private static TweakResult RevertFso(Dictionary<string, string?> prev)
	{
		string valueOrDefault = prev.GetValueOrDefault("exe");
		if (valueOrDefault == null)
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.gta5ExeNotFound"), RequiresRestart: false);
		}
		string text = FindGta5Exe();
		if (text == null)
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.gta5ExeNotFound"), RequiresRestart: false);
		}
		if (!SamePath(valueOrDefault, text))
		{
			throw new JournalValueException("exe");
		}
		string valueOrDefault2 = prev.GetValueOrDefault("v");
		if (valueOrDefault2 != null && (valueOrDefault2.Length > 512 || !valueOrDefault2.All((char c) => c >= ' ' && c < '\u007f')))
		{
			throw new JournalValueException("v");
		}
		WriteRegString(Registry.CurrentUser, "Software\\Microsoft\\Windows NT\\CurrentVersion\\AppCompatFlags\\Layers", text, valueOrDefault2);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.fsoReverted"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CapturePowerThrottle()
	{
		string value = FindGta5Exe() ?? throw new InvalidOperationException(Loc.T("pcdiag.gta5ExeNotFound"));
		return new Dictionary<string, string> { ["exe"] = value };
	}

	private static TweakResult ApplyPowerThrottleOff(Dictionary<string, string?> prev)
	{
		string valueOrDefault = prev.GetValueOrDefault("exe");
		if (valueOrDefault == null)
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.gta5ExeNotFound"), RequiresRestart: false);
		}
		var (num, text) = RunTool("powercfg", "/powerthrottling disable /path \"" + valueOrDefault + "\"");
		if (num != 0)
		{
			return new TweakResult(Ok: false, "powercfg: " + text, RequiresRestart: false);
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.powerThrottleOff"), RequiresRestart: false);
	}

	private static TweakResult RevertPowerThrottle(Dictionary<string, string?> prev)
	{
		string valueOrDefault = prev.GetValueOrDefault("exe");
		if (valueOrDefault == null)
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.gta5ExeNotFound"), RequiresRestart: false);
		}
		if (valueOrDefault.Length > 1024 || !Path.IsPathFullyQualified(valueOrDefault) || !valueOrDefault.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || valueOrDefault.Any((char c) => c == '"' || char.IsControl(c)))
		{
			throw new JournalValueException("exe");
		}
		var (num, text) = RunTool("powercfg", "/powerthrottling default /path \"" + valueOrDefault + "\"");
		if (num != 0)
		{
			return new TweakResult(Ok: false, "powercfg: " + text, RequiresRestart: false);
		}
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.powerThrottleReverted"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CaptureWidgets()
	{
		return new Dictionary<string, string> { ["v"] = ReadRegAny(Registry.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Dsh", "AllowNewsAndInterests") };
	}

	private static TweakResult ApplyWidgetsOff(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Dsh", "AllowNewsAndInterests", 0);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.widgetsOff"), RequiresRestart: true);
	}

	private static TweakResult RevertWidgets(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Dsh", "AllowNewsAndInterests", JournalInt(prev, "v", 0, 1));
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.widgetsReverted"), RequiresRestart: true);
	}

	private static Dictionary<string, string?> CaptureBgApps()
	{
		return new Dictionary<string, string> { ["v"] = ReadRegAny(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\BackgroundAccessApplications", "GlobalUserDisabled") };
	}

	private static TweakResult ApplyBgAppsOff(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\BackgroundAccessApplications", "GlobalUserDisabled", 1);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.bgAppsOff"), RequiresRestart: false);
	}

	private static TweakResult RevertBgApps(Dictionary<string, string?> prev)
	{
		WriteRegDword(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\BackgroundAccessApplications", "GlobalUserDisabled", JournalInt(prev, "v", 0, 1));
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.bgAppsReverted"), RequiresRestart: false);
	}

	private static string? FindCommandlinePath()
	{
		try
		{
			string text = new HardwareLocator().FindGtaPath();
			if (string.IsNullOrWhiteSpace(text))
			{
				return null;
			}
			string text2 = Path.Combine(text, "commandline.txt");
			return File.Exists(text2) ? text2 : null;
		}
		catch
		{
			return null;
		}
	}

	private static Dictionary<string, string?> CaptureCommandline()
	{
		string text = FindCommandlinePath() ?? throw new InvalidOperationException(Loc.T("pcdiag.commandlineNotFound"));
		return new Dictionary<string, string>
		{
			["path"] = text,
			["content"] = File.ReadAllText(text)
		};
	}

	private static TweakResult ApplyCommandlineClean(Dictionary<string, string?> prev)
	{
		string valueOrDefault = prev.GetValueOrDefault("path");
		string valueOrDefault2 = prev.GetValueOrDefault("content");
		if (valueOrDefault == null || valueOrDefault2 == null)
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.commandlineUnread"), RequiresRestart: false);
		}
		string[] value = (from line in valueOrDefault2.Split('\n')
			where !PcDiagTweakCatalog.PlaceboFlags.Any((string f) => line.Contains(f, StringComparison.OrdinalIgnoreCase))
			select line).ToArray();
		File.WriteAllText(valueOrDefault, string.Join("\n", value));
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.commandlineCleaned"), RequiresRestart: false);
	}

	private static TweakResult RevertCommandline(Dictionary<string, string?> prev)
	{
		string valueOrDefault = prev.GetValueOrDefault("path");
		string valueOrDefault2 = prev.GetValueOrDefault("content");
		if (valueOrDefault == null || valueOrDefault2 == null)
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.tweak.noPrevContent"), RequiresRestart: false);
		}
		string text = FindCommandlinePath();
		if (text == null)
		{
			return new TweakResult(Ok: false, Loc.T("pcdiag.commandlineNotFound"), RequiresRestart: false);
		}
		if (!SamePath(valueOrDefault, text))
		{
			throw new JournalValueException("path");
		}
		if (Encoding.UTF8.GetByteCount(valueOrDefault2) > 65536 || valueOrDefault2.Any((char ch) =>
		{
			bool flag = char.IsControl(ch);
			if (flag)
			{
				bool flag2;
				switch (ch)
				{
				case '\t':
				case '\n':
				case '\r':
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = !flag2;
			}
			return flag;
		}))
		{
			throw new JournalValueException("content");
		}
		File.WriteAllText(text, valueOrDefault2);
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.commandlineRestored"), RequiresRestart: false);
	}

	private static Dictionary<string, string?> CaptureNothing()
	{
		return new Dictionary<string, string>();
	}

	private static TweakResult NoRevert(Dictionary<string, string?> prev)
	{
		return new TweakResult(Ok: false, Loc.T("pcdiag.tweak.cleanIrreversible"), RequiresRestart: false);
	}

	private static TweakResult ApplyShaderClean(Dictionary<string, string?> prev)
	{
		long num = 0L;
		foreach (string item in PcDiagTweakCatalog.ShaderCacheDirs())
		{
			try
			{
				if (!Directory.Exists(item))
				{
					continue;
				}
				foreach (FileInfo item2 in new DirectoryInfo(item).EnumerateFiles("*", SearchOption.AllDirectories))
				{
					try
					{
						long length = item2.Length;
						item2.Delete();
						num += length;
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
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.shaderCacheCleaned", ("mb", num / 1048576)), RequiresRestart: false);
	}

	private static TweakResult ApplyNvidiaProfile(Dictionary<string, string?> prev)
	{
		(string Message, Dictionary<string, string?> Previous) tuple = PcDiagNvidia.Apply();
		var (message, _) = tuple;
		foreach (var (key, value) in tuple.Previous)
		{
			prev[key] = value;
		}
		return new TweakResult(Ok: true, message, RequiresRestart: false);
	}

	private static TweakResult RevertNvidiaProfile(Dictionary<string, string?> prev)
	{
		return new TweakResult(Ok: true, PcDiagNvidia.Revert(prev), RequiresRestart: false);
	}

	private static TweakResult ApplyTempClean(Dictionary<string, string?> prev)
	{
		long num = 0L;
		try
		{
			string tempPath = Path.GetTempPath();
			DateTime dateTime = DateTime.UtcNow.AddDays(-7.0);
			foreach (FileInfo item in new DirectoryInfo(tempPath).EnumerateFiles("*", SearchOption.AllDirectories))
			{
				try
				{
					if (!(item.LastWriteTimeUtc >= dateTime))
					{
						long length = item.Length;
						item.Delete();
						num += length;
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
		return new TweakResult(Ok: true, Loc.T("pcdiag.tweak.tempCleaned", ("mb", num / 1048576)), RequiresRestart: false);
	}
}
