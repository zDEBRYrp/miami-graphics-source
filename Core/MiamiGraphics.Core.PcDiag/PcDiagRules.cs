using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.PcDiag;

public static class PcDiagRules
{
	public static List<DiagFinding> Evaluate(PcSnapshot s)
	{
		List<DiagFinding> list = new List<DiagFinding>();
		EvalCpu(s, list);
		EvalRam(s, list);
		EvalDisks(s, list);
		EvalGpu(s, list);
		EvalPower(s, list);
		EvalGameDvr(s, list);
		EvalSecurity(s, list);
		EvalGame(s, list);
		EvalPagefile(s, list);
		EvalServices(s, list);
		EvalBcd(s, list);
		EvalDisplay(s, list);
		EvalNetwork(s, list);
		EvalWinFeatures(s, list);
		EvalBackground(s, list);
		EvalAntivirus(s, list);
		EvalCompetitiveTraces(s, list);
		EvalGameProcess(s, list);
		EvalPowerDetails(s, list);
		EvalVisualFx(s, list);
		return (from f in list
			orderby f.Severity descending, f.Category
			select f).ToList();
	}

	private static Dictionary<string, string> D(params (string k, string v)[] kv)
	{
		return kv.ToDictionary(((string k, string v) p) => p.k, ((string k, string v) p) => p.v, StringComparer.Ordinal);
	}

	private static void EvalCpu(PcSnapshot s, List<DiagFinding> f)
	{
		if ((object)s.Cpu == null)
		{
			return;
		}
		CpuGtaRating cpuGtaRating = PcDiagCpuRating.Rate(s.Cpu);
		if (cpuGtaRating.Parsed)
		{
			Dictionary<string, string> data = D(("name", s.Cpu.Name), ("tier", cpuGtaRating.Tier.ToString()), ("family", cpuGtaRating.FamilyLabel), ("l3Mb", (s.Cpu.L3CacheKb / 1024).ToString()));
			switch (cpuGtaRating.Tier)
			{
			case CpuTier.S:
				f.Add(new DiagFinding("cpu-tier-s", DiagSeverity.Info, DiagCategory.Hardware, data));
				break;
			case CpuTier.D:
				f.Add(new DiagFinding("cpu-tier-d", DiagSeverity.Major, DiagCategory.Hardware, data));
				break;
			case CpuTier.C:
				f.Add(new DiagFinding("cpu-tier-c", DiagSeverity.Minor, DiagCategory.Hardware, data));
				break;
			}
			if (cpuGtaRating.IsHybrid)
			{
				f.Add(new DiagFinding("cpu-hybrid", DiagSeverity.Info, DiagCategory.Hardware, D(("name", s.Cpu.Name))));
			}
		}
		else
		{
			f.Add(new DiagFinding("cpu-unrecognized", DiagSeverity.Info, DiagCategory.Hardware, D(("name", s.Cpu.Name))));
		}
	}

	private static void EvalRam(PcSnapshot s, List<DiagFinding> f)
	{
		long num = s.TotalRamBytes / 1073741824;
		if (num > 0 && num < 12)
		{
			f.Add(new DiagFinding("ram-critical", DiagSeverity.Critical, DiagCategory.Hardware, D(("totalGb", num.ToString()))));
		}
		else if (num > 0 && num < 16)
		{
			f.Add(new DiagFinding("ram-low", DiagSeverity.Major, DiagCategory.Hardware, D(("totalGb", num.ToString()))));
		}
		if (s.RamSticks.Count == 0)
		{
			return;
		}
		RamStickInfo ramStickInfo = s.RamSticks.FirstOrDefault((RamStickInfo r) => r.RatedMt > 0 && r.ConfiguredMt > 0 && r.ConfiguredMt < r.RatedMt - 132);
		if ((object)ramStickInfo != null)
		{
			f.Add(new DiagFinding("ram-xmp-off", DiagSeverity.Major, DiagCategory.Hardware, D(("rated", ramStickInfo.RatedMt.ToString()), ("actual", ramStickInfo.ConfiguredMt.ToString())), 10, 25));
		}
		else
		{
			bool flag = s.RamSticks.All((RamStickInfo r) => r.SmbiosMemoryType == 26 && r.ConfiguredMt > 0 && r.ConfiguredMt <= 2666);
			bool flag2 = s.RamSticks.All((RamStickInfo r) => r.SmbiosMemoryType == 34 && r.ConfiguredMt > 0 && r.ConfiguredMt < 4800);
			if (flag | flag2)
			{
				f.Add(new DiagFinding("ram-jedec-speed", DiagSeverity.Minor, DiagCategory.Hardware, D(("actual", s.RamSticks[0].ConfiguredMt.ToString()), ("gen", flag ? "DDR4" : "DDR5"))));
			}
		}
		if (s.RamSticks.Count == 1)
		{
			f.Add(new DiagFinding("ram-single-channel", DiagSeverity.Major, DiagCategory.Hardware, D(("sticks", "1")), 10, 30));
			return;
		}
		List<string> list = (from r in s.RamSticks
			select ChannelIdentity(r.BankLabel, r.DeviceLocator) into c
			where c != null
			select c).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		if (list.Count == 1 && s.RamSticks.Count >= 2)
		{
			f.Add(new DiagFinding("ram-single-channel", DiagSeverity.Major, DiagCategory.Hardware, D(("sticks", s.RamSticks.Count.ToString()), ("channel", list[0])), 10, 30));
		}
	}

	private static string? ChannelIdentity(string bankLabel, string deviceLocator)
	{
		string[] array = new string[2] { deviceLocator, bankLabel };
		for (int i = 0; i < array.Length; i++)
		{
			Match match = Regex.Match(array[i], "(?:(Controller\\d+)[-_ ]*)?(Channel\\s*[A-Z0-9])", RegexOptions.IgnoreCase);
			if (match.Success)
			{
				return (match.Groups[1].Success ? (match.Groups[1].Value + "-") : "") + match.Groups[2].Value.Replace(" ", "");
			}
		}
		return null;
	}

	private static void EvalDisks(PcSnapshot s, List<DiagFinding> f)
	{
		GameInstallInfo game = s.Game;
		if (((object)game == null || game.Media == DiskMedia.Unknown) && s.Disks.Any((DiskInfo d) => d.Media == DiskMedia.Hdd))
		{
			bool flag = s.Disks.Any((DiskInfo d) => d.Media == DiskMedia.Ssd || d.Media == DiskMedia.Scm);
			f.Add(new DiagFinding("disk-hdd-present", flag ? DiagSeverity.Minor : DiagSeverity.Critical, DiagCategory.Hardware, D(("hddModel", s.Disks.First((DiskInfo d) => d.Media == DiskMedia.Hdd).Model), ("hasSsd", flag ? "1" : "0"))));
		}
	}

	private static void EvalGpu(PcSnapshot s, List<DiagFinding> f)
	{
		List<GpuInfo> list = s.Gpus.Where((GpuInfo g) => !g.IsIntegrated).ToList();
		GpuInfo gpuInfo = list.OrderByDescending((GpuInfo g) => g.VramBytes).FirstOrDefault() ?? s.Gpus.OrderByDescending((GpuInfo g) => g.VramBytes).FirstOrDefault();
		if ((object)gpuInfo == null)
		{
			return;
		}
		long num = gpuInfo.VramBytes / 1073741824;
		if (num > 0 && num < 4)
		{
			f.Add(new DiagFinding("vram-critical", DiagSeverity.Critical, DiagCategory.Hardware, D(("gpu", gpuInfo.Name), ("vramGb", num.ToString()))));
		}
		else if (num > 0 && num < 6)
		{
			f.Add(new DiagFinding("vram-low", DiagSeverity.Minor, DiagCategory.Hardware, D(("gpu", gpuInfo.Name), ("vramGb", num.ToString()))));
		}
		DateTime? driverDate = gpuInfo.DriverDate;
		if (driverDate.HasValue)
		{
			DateTime valueOrDefault = driverDate.GetValueOrDefault();
			TimeSpan timeSpan = DateTime.UtcNow - valueOrDefault;
			if (timeSpan > TimeSpan.FromDays(548.0))
			{
				f.Add(new DiagFinding("gpu-driver-old", DiagSeverity.Major, DiagCategory.Driver, D(("gpu", gpuInfo.Name), ("months", ((int)(timeSpan.TotalDays / 30.0)).ToString()))));
			}
			else if (timeSpan > TimeSpan.FromDays(365.0))
			{
				f.Add(new DiagFinding("gpu-driver-aging", DiagSeverity.Minor, DiagCategory.Driver, D(("gpu", gpuInfo.Name), ("months", ((int)(timeSpan.TotalDays / 30.0)).ToString()))));
			}
		}
		if (list.Count > 0 && s.Gpus.Any((GpuInfo g) => g.IsIntegrated) && s.HasBattery)
		{
			f.Add(new DiagFinding("dual-gpu-check-render", DiagSeverity.Info, DiagCategory.Hardware, D(("dgpu", list[0].Name))));
		}
	}

	private static void EvalPower(PcSnapshot s, List<DiagFinding> f)
	{
		if ((object)s.Power != null)
		{
			switch (s.Power.Kind)
			{
			case PowerSchemeKind.PowerSaver:
				f.Add(new DiagFinding("power-saver", DiagSeverity.Major, DiagCategory.Windows, D(("scheme", s.Power.SchemeName)), 5, 30, AutoFixable: true));
				break;
			case PowerSchemeKind.Balanced:
				f.Add(new DiagFinding("power-balanced", (!s.HasBattery) ? DiagSeverity.Minor : DiagSeverity.Major, DiagCategory.Windows, D(("scheme", s.Power.SchemeName), ("laptop", s.HasBattery ? "1" : "0")), 2, s.HasBattery ? 15 : 5, AutoFixable: true));
				break;
			case PowerSchemeKind.Custom:
				f.Add(new DiagFinding("power-custom", DiagSeverity.Info, DiagCategory.Windows, D(("scheme", s.Power.SchemeName))));
				break;
			case PowerSchemeKind.HighPerformance:
			case PowerSchemeKind.Ultimate:
				break;
			}
		}
	}

	private static void EvalGameDvr(PcSnapshot s, List<DiagFinding> f)
	{
		if ((object)s.GameDvr != null)
		{
			bool flag = s.GameDvr.GameDvrEnabled ?? true;
			bool flag2 = s.GameDvr.AppCaptureEnabled ?? true;
			if (flag | flag2)
			{
				f.Add(new DiagFinding("gamedvr-on", DiagSeverity.Minor, DiagCategory.Windows, D(("gameDvr", flag ? "1" : "0"), ("appCapture", flag2 ? "1" : "0")), 1, 5, AutoFixable: true));
			}
		}
	}

	private static void EvalSecurity(PcSnapshot s, List<DiagFinding> f)
	{
		if ((object)s.Security != null && s.Security.VbsRunning)
		{
			f.Add(new DiagFinding("vbs-running", DiagSeverity.Minor, DiagCategory.Windows, D(("hvci", s.Security.HvciRunning ? "1" : "0")), 3, 8));
		}
	}

	private static void EvalGame(PcSnapshot s, List<DiagFinding> f)
	{
		if ((object)s.Game != null)
		{
			if (s.Game.Media == DiskMedia.Hdd)
			{
				f.Add(new DiagFinding("game-on-hdd", DiagSeverity.Critical, DiagCategory.Game, D(("path", s.Game.GtaPath))));
			}
			if (s.Game.InDefenderExclusions == false)
			{
				f.Add(new DiagFinding("game-not-in-av-exclusions", DiagSeverity.Minor, DiagCategory.Game, D(("path", s.Game.GtaPath))));
			}
		}
	}

	private static void EvalPagefile(PcSnapshot s, List<DiagFinding> f)
	{
		if ((object)s.Pagefile != null && !s.Pagefile.Present)
		{
			f.Add(new DiagFinding("pagefile-off", DiagSeverity.Major, DiagCategory.Windows, D(), null, null, AutoFixable: true));
		}
	}

	private static void EvalServices(PcSnapshot s, List<DiagFinding> f)
	{
		foreach (ServiceStateInfo service in s.Services)
		{
			if (!service.Exists)
			{
				continue;
			}
			bool flag = service.StartMode.Equals("Disabled", StringComparison.OrdinalIgnoreCase);
			if (!flag && service.Running)
			{
				continue;
			}
			string name = service.Name;
			if (!(name == "SysMain"))
			{
				if (name == "WSearch")
				{
					f.Add(new DiagFinding("wsearch-off", DiagSeverity.Info, DiagCategory.Windows, D(("state", flag ? "disabled" : "stopped")), null, null, AutoFixable: true));
				}
			}
			else
			{
				f.Add(new DiagFinding("sysmain-off", DiagSeverity.Minor, DiagCategory.Windows, D(("state", flag ? "disabled" : "stopped")), null, null, AutoFixable: true));
			}
		}
	}

	private static void EvalBcd(PcSnapshot s, List<DiagFinding> f)
	{
		if ((object)s.Bcd != null)
		{
			if (s.Bcd.UsePlatformClock == true)
			{
				f.Add(new DiagFinding("bcd-useplatformclock", DiagSeverity.Major, DiagCategory.Windows, D(), null, null, AutoFixable: true));
			}
			if (s.Bcd.DisableDynamicTick == true)
			{
				f.Add(new DiagFinding("bcd-disabledynamictick", DiagSeverity.Info, DiagCategory.Windows, D()));
			}
		}
	}

	private static void EvalDisplay(PcSnapshot s, List<DiagFinding> f)
	{
		if ((object)s.Display != null && s.Display.MaxHz >= s.Display.CurrentHz + 20)
		{
			f.Add(new DiagFinding("display-not-max-hz", DiagSeverity.Major, DiagCategory.Windows, D(("current", s.Display.CurrentHz.ToString()), ("max", s.Display.MaxHz.ToString()), ("res", $"{s.Display.Width}x{s.Display.Height}")), null, null, AutoFixable: true));
		}
	}

	private static void EvalNetwork(PcSnapshot s, List<DiagFinding> f)
	{
		if ((object)s.Network != null)
		{
			if (s.Network.HasWirelessActive && !s.Network.HasWiredActive)
			{
				f.Add(new DiagFinding("wifi-only", DiagSeverity.Info, DiagCategory.Windows, D(("adapter", s.Network.ActiveAdapterName))));
			}
			if (s.Network.HasVpnActive)
			{
				f.Add(new DiagFinding("vpn-active", DiagSeverity.Info, DiagCategory.Windows, D(("adapter", s.Network.VpnAdapterName))));
			}
		}
	}

	private static void EvalWinFeatures(PcSnapshot s, List<DiagFinding> f)
	{
		if ((object)s.WinFeatures != null)
		{
			if (s.WinFeatures.GameModeOn == false)
			{
				f.Add(new DiagFinding("gamemode-off", DiagSeverity.Minor, DiagCategory.Windows, D(), null, null, AutoFixable: true));
			}
			bool? hagsOn = s.WinFeatures.HagsOn;
			if (hagsOn.HasValue)
			{
				bool valueOrDefault = hagsOn == true;
				f.Add(new DiagFinding("hags-state", DiagSeverity.Info, DiagCategory.Windows, D(("on", valueOrDefault ? "1" : "0"))));
			}
			if (s.WinFeatures.TransparencyOn == true)
			{
				f.Add(new DiagFinding("transparency-on", DiagSeverity.Info, DiagCategory.Windows, D(), null, null, AutoFixable: true));
			}
		}
	}

	private static void EvalBackground(PcSnapshot s, List<DiagFinding> f)
	{
		long num = s.TotalRamBytes / 1073741824;
		foreach (HeavyProcessInfo heavyProcess in s.HeavyProcesses)
		{
			long num2 = heavyProcess.WorkingSetBytes * 10 / 1073741824;
			switch (heavyProcess.Key)
			{
			case "browser":
				if (num2 >= 15)
				{
					f.Add(new DiagFinding("bg-browser", (num <= 16) ? DiagSeverity.Major : DiagSeverity.Info, DiagCategory.Apps, D(("gb", ((double)num2 / 10.0).ToString("0.0")), ("count", heavyProcess.Count.ToString()))));
				}
				break;
			case "wallpaper":
				f.Add(new DiagFinding("bg-wallpaper", DiagSeverity.Minor, DiagCategory.Apps, D(("gb", ((double)num2 / 10.0).ToString("0.0")))));
				break;
			case "torrent":
				f.Add(new DiagFinding("bg-torrent", DiagSeverity.Major, DiagCategory.Apps, D(("name", heavyProcess.DisplayName))));
				break;
			case "widgets":
				if (num2 >= 3)
				{
					f.Add(new DiagFinding("bg-widgets", DiagSeverity.Info, DiagCategory.Apps, D(("gb", ((double)num2 / 10.0).ToString("0.0")))));
				}
				break;
			case "discord":
				f.Add(new DiagFinding("bg-discord-overlay", DiagSeverity.Info, DiagCategory.Apps, D()));
				break;
			case "overwolf":
				f.Add(new DiagFinding("bg-overwolf", DiagSeverity.Minor, DiagCategory.Apps, D()));
				break;
			}
		}
		if (s.Autostart.Count >= 8)
		{
			string item = string.Join(", ", from a in s.Autostart.Take(6)
				select a.Name);
			f.Add(new DiagFinding("autostart-crowded", DiagSeverity.Info, DiagCategory.Apps, D(("count", s.Autostart.Count.ToString()), ("sample", item))));
		}
	}

	private static void EvalAntivirus(PcSnapshot s, List<DiagFinding> f)
	{
		List<AvProductInfo> list = s.AvProducts.Where((AvProductInfo a) => !a.Name.Contains("Defender", StringComparison.OrdinalIgnoreCase) && !a.Name.Contains("Защитник", StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count > 0)
		{
			f.Add(new DiagFinding("av-third-party", DiagSeverity.Minor, DiagCategory.Windows, D(("names", string.Join(", ", list.Select((AvProductInfo a) => a.Name))))));
		}
	}

	private static void EvalCompetitiveTraces(PcSnapshot s, List<DiagFinding> f)
	{
		PrefetchInfo prefetch = s.Prefetch;
		if ((object)prefetch != null)
		{
			int? enablePrefetcher = prefetch.EnablePrefetcher;
			if (enablePrefetcher.HasValue && enablePrefetcher.GetValueOrDefault() == 0)
			{
				f.Add(new DiagFinding("prefetch-off", DiagSeverity.Major, DiagCategory.Windows, D(), null, null, AutoFixable: true));
			}
		}
		ServiceStateInfo serviceStateInfo = s.Services.FirstOrDefault((ServiceStateInfo x) => x.Name.Equals("EventLog", StringComparison.OrdinalIgnoreCase));
		if ((object)serviceStateInfo != null && serviceStateInfo.Exists && (!serviceStateInfo.Running || serviceStateInfo.StartMode.Equals("Disabled", StringComparison.OrdinalIgnoreCase)))
		{
			f.Add(new DiagFinding("eventlog-off", DiagSeverity.Major, DiagCategory.Windows, D(), null, null, AutoFixable: true));
		}
	}

	private static void EvalGameProcess(PcSnapshot s, List<DiagFinding> f)
	{
		if ((object)s.GameProcess != null)
		{
			GameProcessInfo gameProcess = s.GameProcess;
			if (gameProcess.PriorityClass.Equals("Normal", StringComparison.OrdinalIgnoreCase))
			{
				f.Add(new DiagFinding("game-priority-normal", DiagSeverity.Minor, DiagCategory.Game, D(("process", gameProcess.ProcessName)), null, null, AutoFixable: true));
			}
			else if (gameProcess.PriorityClass.Equals("RealTime", StringComparison.OrdinalIgnoreCase))
			{
				f.Add(new DiagFinding("game-priority-realtime", DiagSeverity.Major, DiagCategory.Game, D(("process", gameProcess.ProcessName))));
			}
			if (gameProcess.AffinityCores > 0 && gameProcess.AffinityCores < gameProcess.TotalCores)
			{
				f.Add(new DiagFinding("game-affinity-limited", DiagSeverity.Info, DiagCategory.Game, D(("cores", gameProcess.AffinityCores.ToString()), ("total", gameProcess.TotalCores.ToString()))));
			}
		}
	}

	private static void EvalPowerDetails(PcSnapshot s, List<DiagFinding> f)
	{
		if ((object)s.PowerDetails == null)
		{
			return;
		}
		PowerDetailsInfo powerDetails = s.PowerDetails;
		int? minProcessorPercent = powerDetails.MinProcessorPercent;
		int num;
		if (minProcessorPercent.HasValue)
		{
			int valueOrDefault = minProcessorPercent.GetValueOrDefault();
			num = ((valueOrDefault < 100) ? 1 : 0);
		}
		else
		{
			num = 0;
		}
		bool flag = (byte)num != 0;
		bool valueOrDefault2 = powerDetails.UsbSelectiveSuspend == true;
		minProcessorPercent = powerDetails.PcieAspm;
		int num2;
		if (minProcessorPercent.HasValue)
		{
			int valueOrDefault3 = minProcessorPercent.GetValueOrDefault();
			num2 = ((valueOrDefault3 != 0) ? 1 : 0);
		}
		else
		{
			num2 = 0;
		}
		bool flag2 = (byte)num2 != 0;
		if (flag | valueOrDefault2 | flag2)
		{
			List<string> list = new List<string>();
			if (flag)
			{
				list.Add(Loc.T("pcdiag.power.minCpu", ("pct", powerDetails.MinProcessorPercent)));
			}
			if (valueOrDefault2)
			{
				list.Add(Loc.T("pcdiag.power.usbSleeps"));
			}
			if (flag2)
			{
				list.Add(Loc.T("pcdiag.power.pcieSaves"));
			}
			f.Add(new DiagFinding("device-power-savings", DiagSeverity.Minor, DiagCategory.Windows, D(("what", string.Join(", ", list))), null, null, AutoFixable: true));
		}
	}

	private static void EvalVisualFx(PcSnapshot s, List<DiagFinding> f)
	{
		VisualFxInfo visualFx = s.VisualFx;
		if ((object)visualFx != null)
		{
			int? setting = visualFx.Setting;
			if (setting.HasValue && setting != 2)
			{
				f.Add(new DiagFinding("visualfx-full", DiagSeverity.Info, DiagCategory.Windows, D(), null, null, AutoFixable: true));
			}
		}
	}
}
