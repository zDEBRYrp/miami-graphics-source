using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using Microsoft.Win32;

namespace MiamiGraphics.Core.PcDiag;

[SupportedOSPlatform("windows")]
public static class PcDiagSnapshotService
{
	private sealed record MemorySlot(string Bank, string Locator, string Name, bool Populated);

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct DEVMODE
	{
		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string dmDeviceName;

		public ushort dmSpecVersion;

		public ushort dmDriverVersion;

		public ushort dmSize;

		public ushort dmDriverExtra;

		public uint dmFields;

		public int dmPositionX;

		public int dmPositionY;

		public uint dmDisplayOrientation;

		public uint dmDisplayFixedOutput;

		public short dmColor;

		public short dmDuplex;

		public short dmYResolution;

		public short dmTTOption;

		public short dmCollate;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string dmFormName;

		public ushort dmLogPixels;

		public uint dmBitsPerPel;

		public uint dmPelsWidth;

		public uint dmPelsHeight;

		public uint dmDisplayFlags;

		public uint dmDisplayFrequency;

		public uint dmICMMethod;

		public uint dmICMIntent;

		public uint dmMediaType;

		public uint dmDitherType;

		public uint dmReserved1;

		public uint dmReserved2;

		public uint dmPanningWidth;

		public uint dmPanningHeight;
	}

	private struct LUID
	{
		public uint LowPart;

		public int HighPart;
	}

	private struct DISPLAYCONFIG_PATH_SOURCE_INFO
	{
		public LUID adapterId;

		public uint id;

		public uint modeInfoIdx;

		public uint statusFlags;
	}

	private struct DISPLAYCONFIG_PATH_TARGET_INFO
	{
		public LUID adapterId;

		public uint id;

		public uint modeInfoIdx;

		public uint outputTechnology;

		public uint rotation;

		public uint scaling;

		public uint refreshNumerator;

		public uint refreshDenominator;

		public uint scanLineOrdering;

		public int targetAvailable;

		public uint statusFlags;
	}

	private struct DISPLAYCONFIG_PATH_INFO
	{
		public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo;

		public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo;

		public uint flags;
	}

	private struct POINTL
	{
		public int x;

		public int y;
	}

	private struct DISPLAYCONFIG_SOURCE_MODE
	{
		public uint width;

		public uint height;

		public uint pixelFormat;

		public POINTL position;
	}

	[StructLayout(LayoutKind.Explicit, Size = 48)]
	private struct DISPLAYCONFIG_MODE_INFO_UNION
	{
		[FieldOffset(0)]
		public DISPLAYCONFIG_SOURCE_MODE sourceMode;
	}

	private struct DISPLAYCONFIG_MODE_INFO
	{
		public uint infoType;

		public uint id;

		public LUID adapterId;

		public DISPLAYCONFIG_MODE_INFO_UNION info;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct DISPLAY_DEVICE
	{
		public int cb;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string DeviceName;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string DeviceString;

		public uint StateFlags;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string DeviceID;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string DeviceKey;
	}

	private static readonly Guid GuidBalanced = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");

	private static readonly Guid GuidHighPerf = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");

	private static readonly Guid GuidUltimate = new Guid("e9a42b02-d5df-448d-aa00-03f14749eb61");

	private static readonly Guid GuidSaver = new Guid("a1841308-3541-4fab-bc81-f71556f20b4a");

	private static readonly string[] UltimateSchemeNames = new string[4] { "Ultimate Performance", "Максимальная производительность", "Ultimative Leistung", "Najwyższa wydajność" };

	private static readonly string[] HighPerfSchemeNames = new string[4] { "High performance", "Высокая производительность", "Höchstleistung", "Wysoka wydajność" };

	private static readonly string[] TrackedServices = new string[3] { "SysMain", "WSearch", "EventLog" };

	private static readonly (string[] Names, string Key, string Display)[] ProcessGroups = new (string[], string, string)[11]
	{
		(new string[8] { "chrome", "msedge", "firefox", "opera", "opera_gx", "brave", "browser", "yandex" }, "browser", "pcdiag.bg.browser"),
		(new string[1] { "discord" }, "discord", "Discord"),
		(new string[1] { "telegram" }, "telegram", "Telegram"),
		(new string[2] { "steam", "steamwebhelper" }, "steam", "Steam"),
		(new string[1] { "epicgameslauncher" }, "epic", "Epic Games Launcher"),
		(new string[2] { "wallpaper32", "wallpaper64" }, "wallpaper", "Wallpaper Engine"),
		(new string[1] { "overwolf" }, "overwolf", "Overwolf"),
		(new string[2] { "obs64", "obs32" }, "obs", "OBS"),
		(new string[2] { "widgets", "widgetservice" }, "widgets", "pcdiag.bg.widgets"),
		(new string[3] { "qbittorrent", "utorrent", "bittorrent" }, "torrent", "pcdiag.bg.torrent"),
		(new string[1] { "onedrive" }, "onedrive", "OneDrive")
	};

	private const int EnumCurrentSettings = -1;

	private const uint QdcOnlyActivePaths = 2u;

	private const uint DisplayConfigSourceMode = 1u;

	private const uint DisplayDeviceAttachedToDesktop = 1u;

	private const uint DisplayDevicePrimary = 4u;

	private const uint EddGetDeviceInterfaceName = 1u;

	private static readonly string[] TunnelMarkers = new string[10] { "Tunnel", "VPN", "TAP-", "WireGuard", "NordLynx", "ZeroTier", "Hyper-V", "VirtualBox", "VMware", "Loopback" };

	private static readonly string[] VirtualLanMarkers = new string[2] { "Hamachi", "Radmin" };

	private const string SubProcessor = "54533251-82be-4824-96c1-47b60b740d00";

	private const string ProcThrottleMin = "893dee8e-2bef-41e0-89c6-b55d0929964c";

	private const string SubUsb = "2a737441-1930-4402-8d77-b2bebba308a3";

	private const string UsbSelectiveSuspend = "48e6b7a6-50f5-4782-a5d4-53bb8f07e226";

	private const string SubPcie = "501a4d13-42af-4429-9fd1-a8218c268e20";

	private const string PcieAspm = "ee12f906-d277-404b-b6da-e5fa1a576df5";

	private static readonly string[] GameProcessNames = new string[2] { "GTA5", "GTA5_Enhanced" };

	public static PcSnapshot Take(string? gtaPath = null)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		CpuInfo cpu = Collect(dictionary, "cpu", (Func<CpuInfo>)CollectCpu);
		List<RamStickInfo> ramSticks = Collect(dictionary, "ram", (Func<List<RamStickInfo>>)CollectRam) ?? new List<RamStickInfo>();
		long num = Collect(dictionary, "ramSlots", (Func<long>)(() => MemorySlots().Count));
		long totalRamBytes = Collect(dictionary, "ramTotal", (Func<long>)CollectTotalRam);
		List<DiskInfo> disks = Collect(dictionary, "disks", (Func<List<DiskInfo>>)CollectDisks) ?? new List<DiskInfo>();
		List<GpuInfo> gpus = Collect(dictionary, "gpus", (Func<List<GpuInfo>>)CollectGpus) ?? new List<GpuInfo>();
		PowerInfo power = Collect(dictionary, "power", (Func<PowerInfo>)CollectPower);
		SecurityInfo security = Collect(dictionary, "security", (Func<SecurityInfo>)CollectSecurity);
		GameDvrInfo gameDvr = Collect(dictionary, "gameDvr", (Func<GameDvrInfo>)CollectGameDvr);
		OsInfo os = Collect(dictionary, "os", (Func<OsInfo>)CollectOs);
		bool hasBattery = Collect(dictionary, "battery", CollectHasBattery);
		List<ServiceStateInfo> services = Collect(dictionary, "services", (Func<List<ServiceStateInfo>>)CollectServices) ?? new List<ServiceStateInfo>();
		List<AutostartEntry> autostart = Collect(dictionary, "autostart", (Func<List<AutostartEntry>>)CollectAutostart) ?? new List<AutostartEntry>();
		List<HeavyProcessInfo> heavyProcesses = Collect(dictionary, "processes", (Func<List<HeavyProcessInfo>>)CollectHeavyProcesses) ?? new List<HeavyProcessInfo>();
		DisplayModeInfo display = Collect(dictionary, "display", (Func<DisplayModeInfo>)CollectDisplay);
		IReadOnlyList<MonitorInfo> monitors = Collect(dictionary, "monitors", (Func<IReadOnlyList<MonitorInfo>>)CollectMonitors) ?? new List<MonitorInfo>();
		NetworkInfo network = Collect(dictionary, "network", (Func<NetworkInfo>)CollectNetwork);
		PagefileInfo pagefile = Collect(dictionary, "pagefile", (Func<PagefileInfo>)CollectPagefile);
		WinFeaturesInfo winFeatures = Collect(dictionary, "winFeatures", (Func<WinFeaturesInfo>)CollectWinFeatures);
		BcdInfo bcd = Collect(dictionary, "bcd", (Func<BcdInfo>)CollectBcd);
		GameInstallInfo game = ((gtaPath == null) ? null : Collect(dictionary, "game", () => CollectGame(gtaPath)));
		List<AvProductInfo> avProducts = Collect(dictionary, "antivirus", (Func<List<AvProductInfo>>)CollectAv) ?? new List<AvProductInfo>();
		PrefetchInfo prefetch = Collect(dictionary, "prefetch", (Func<PrefetchInfo>)CollectPrefetch);
		GameProcessInfo gameProcess = Collect(dictionary, "gameProcess", (Func<GameProcessInfo>)CollectGameProcess);
		PowerDetailsInfo powerDetails = Collect(dictionary, "powerDetails", (Func<PowerDetailsInfo>)CollectPowerDetails);
		VisualFxInfo visualFx = Collect(dictionary, "visualFx", (Func<VisualFxInfo>)CollectVisualFx);
		return new PcSnapshot(DateTime.UtcNow, cpu, ramSticks, (int)num, totalRamBytes, disks, gpus, power, security, gameDvr, os, hasBattery, services, autostart, heavyProcesses, display, monitors, network, pagefile, winFeatures, bcd, game, avProducts, prefetch, gameProcess, powerDetails, visualFx, dictionary);
	}

	private static T? Collect<T>(Dictionary<string, string> errors, string name, Func<T> collector) where T : class
	{
		try
		{
			return collector();
		}
		catch (Exception ex)
		{
			errors[name] = ex.Message;
			return null;
		}
	}

	private static long Collect(Dictionary<string, string> errors, string name, Func<long> collector)
	{
		try
		{
			return collector();
		}
		catch (Exception ex)
		{
			errors[name] = ex.Message;
			return 0L;
		}
	}

	private static bool Collect(Dictionary<string, string> errors, string name, Func<bool> collector)
	{
		try
		{
			return collector();
		}
		catch (Exception ex)
		{
			errors[name] = ex.Message;
			return false;
		}
	}

	private static IEnumerable<ManagementObject> Query(string wql, string? scope = null)
	{
		using ManagementObjectSearcher searcher = ((scope == null) ? new ManagementObjectSearcher(wql) : new ManagementObjectSearcher(new ManagementScope(scope), new ObjectQuery(wql)));
		foreach (ManagementObject item in searcher.Get())
		{
			yield return item;
		}
	}

	private static int ToInt(object? v)
	{
		if (v != null)
		{
			return Convert.ToInt32(v, CultureInfo.InvariantCulture);
		}
		return 0;
	}

	private static long ToLong(object? v)
	{
		if (v != null)
		{
			return Convert.ToInt64(v, CultureInfo.InvariantCulture);
		}
		return 0L;
	}

	private static string ToStr(object? v)
	{
		return (v as string)?.Trim() ?? "";
	}

	private static CpuInfo CollectCpu()
	{
		using (IEnumerator<ManagementObject> enumerator = Query("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, L3CacheSize FROM Win32_Processor").GetEnumerator())
		{
			if (enumerator.MoveNext())
			{
				ManagementObject current = enumerator.Current;
				return new CpuInfo(ToStr(current["Name"]), ToInt(current["NumberOfCores"]), ToInt(current["NumberOfLogicalProcessors"]), ToInt(current["MaxClockSpeed"]), ToInt(current["L3CacheSize"]));
			}
		}
		throw new InvalidOperationException("Win32_Processor вернул пусто");
	}

	private static List<RamStickInfo> CollectRam()
	{
		List<MemorySlot> source = MemorySlots();
		List<RamStickInfo> list = new List<RamStickInfo>();
		foreach (ManagementObject item in Query("SELECT BankLabel, DeviceLocator, Capacity, Speed, ConfiguredClockSpeed, SMBIOSMemoryType, Manufacturer, PartNumber FROM Win32_PhysicalMemory"))
		{
			string bank = ToStr(item["BankLabel"]);
			string locator = ToStr(item["DeviceLocator"]);
			list.Add(new RamStickInfo(bank, locator, source.FirstOrDefault((MemorySlot x) => string.Equals(x.Bank, bank, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Locator, locator, StringComparison.OrdinalIgnoreCase))?.Name ?? "", ToLong(item["Capacity"]), ToInt(item["Speed"]), ToInt(item["ConfiguredClockSpeed"]), ToInt(item["SMBIOSMemoryType"]), ToStr(item["Manufacturer"]), ToStr(item["PartNumber"]).Trim()));
		}
		return list;
	}

	private static List<MemorySlot> MemorySlots()
	{
		List<(string, string, bool)> list = new List<(string, string, bool)>();
		try
		{
			foreach (ManagementObject item4 in Query("SELECT SMBiosData FROM MSSmBios_RawSMBiosTables", "\\\\.\\root\\wmi"))
			{
				if (item4["SMBiosData"] is byte[] data)
				{
					list.AddRange(ParseMemoryDevices(data));
					break;
				}
			}
		}
		catch
		{
		}
		if (list.Count == 0)
		{
			return new List<MemorySlot>();
		}
		List<MemorySlot> list2 = new List<MemorySlot>();
		foreach (IGrouping<string, (string, string, bool)> item5 in list.GroupBy(((string Bank, string Locator, bool Populated) x) => Letter(x.Bank, x.Locator)))
		{
			List<(string, string, bool)> list3 = item5.OrderBy(((string Bank, string Locator, bool Populated) x) => Number(x.Locator)).ToList();
			for (int num = 0; num < list3.Count; num++)
			{
				(string, string, bool) tuple = list3[num];
				string item = tuple.Item1;
				string item2 = tuple.Item2;
				bool item3 = tuple.Item3;
				string key = item5.Key;
				string name = ((key.Length > 0) ? (key + (num + 1)) : item2);
				list2.Add(new MemorySlot(item, item2, name, item3));
			}
		}
		return list2;
		static string Letter(string bank, string locator)
		{
			Match match = Regex.Match(bank, "CHANNEL\\s*([A-Z])", RegexOptions.IgnoreCase);
			if (match.Success)
			{
				return match.Groups[1].Value.ToUpperInvariant();
			}
			match = Regex.Match(locator, "([A-Z])\\s*\\d", RegexOptions.IgnoreCase);
			if (!match.Success)
			{
				return "";
			}
			return match.Groups[1].Value.ToUpperInvariant();
		}
		static int Number(string locator)
		{
			Match match = Regex.Match(locator, "(\\d+)\\s*$");
			if (!match.Success || !int.TryParse(match.Groups[1].Value, out var result))
			{
				return int.MaxValue;
			}
			return result;
		}
	}

	private static List<(string Bank, string Locator, bool Populated)> ParseMemoryDevices(byte[] data)
	{
		List<(string, string, bool)> list = new List<(string, string, bool)>();
		int num = 0;
		while (num + 4 <= data.Length)
		{
			byte b = data[num];
			byte b2 = data[num + 1];
			if (b2 < 4 || num + b2 > data.Length)
			{
				break;
			}
			int i = num + b2;
			List<string> strings = new List<string>();
			if (i + 1 < data.Length && data[i] == 0 && data[i + 1] == 0)
			{
				i += 2;
			}
			else
			{
				StringBuilder stringBuilder = new StringBuilder();
				for (; i < data.Length; i++)
				{
					if (data[i] == 0)
					{
						strings.Add(stringBuilder.ToString());
						stringBuilder.Clear();
						if (i + 1 < data.Length && data[i + 1] == 0)
						{
							i += 2;
							break;
						}
					}
					else
					{
						stringBuilder.Append((char)data[i]);
					}
				}
			}
			if (b == 17 && b2 >= 21)
			{
				ushort num2 = BitConverter.ToUInt16(data, num + 12);
				list.Add((At(data[num + 17]), At(data[num + 16]), num2 != 0));
			}
			if (b == 127)
			{
				break;
			}
			num = i;
			string At(int idx)
			{
				if (idx <= 0 || idx > strings.Count)
				{
					return "";
				}
				return strings[idx - 1].Trim();
			}
		}
		return list;
	}

	private static long CollectTotalRam()
	{
		using (IEnumerator<ManagementObject> enumerator = Query("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem").GetEnumerator())
		{
			if (enumerator.MoveNext())
			{
				return ToLong(enumerator.Current["TotalPhysicalMemory"]);
			}
		}
		return 0L;
	}

	private static List<DiskInfo> CollectDisks()
	{
		List<DiskInfo> list = new List<DiskInfo>();
		foreach (ManagementObject item in Query("SELECT FriendlyName, MediaType, BusType, Size FROM MSFT_PhysicalDisk", "\\\\.\\root\\microsoft\\windows\\storage"))
		{
			DiskMedia media = ToInt(item["MediaType"]) switch
			{
				3 => DiskMedia.Hdd, 
				4 => DiskMedia.Ssd, 
				5 => DiskMedia.Scm, 
				_ => DiskMedia.Unknown, 
			};
			int num = ToInt(item["BusType"]);
			list.Add(new DiskInfo(ToStr(item["FriendlyName"]), media, num switch
			{
				11 => DiskBus.Sata, 
				17 => DiskBus.Nvme, 
				7 => DiskBus.Usb, 
				8 => DiskBus.RaidOrOther, 
				_ => DiskBus.Unknown, 
			}, ToLong(item["Size"])));
		}
		return list;
	}

	private static List<GpuInfo> CollectGpus()
	{
		Dictionary<string, long> dictionary = CollectVramFromRegistry();
		List<GpuInfo> list = new List<GpuInfo>();
		foreach (ManagementObject item in Query("SELECT Name, DriverVersion, DriverDate FROM Win32_VideoController"))
		{
			string text = ToStr(item["Name"]);
			DateTime? driverDate = null;
			string text2 = ToStr(item["DriverDate"]);
			if (text2.Length >= 8)
			{
				try
				{
					driverDate = ManagementDateTimeConverter.ToDateTime(text2);
				}
				catch
				{
				}
			}
			dictionary.TryGetValue(text, out var value);
			list.Add(new GpuInfo(text, value, ToStr(item["DriverVersion"]), driverDate, LooksIntegrated(text)));
		}
		return list;
	}

	private static Dictionary<string, long> CollectVramFromRegistry()
	{
		Dictionary<string, long> dictionary = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
		using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}");
		if (registryKey == null)
		{
			return dictionary;
		}
		string[] subKeyNames = registryKey.GetSubKeyNames();
		foreach (string text in subKeyNames)
		{
			if (!Regex.IsMatch(text, "^\\d{4}$"))
			{
				continue;
			}
			using RegistryKey registryKey2 = registryKey.OpenSubKey(text);
			if (registryKey2 == null)
			{
				continue;
			}
			string text2 = registryKey2.GetValue("DriverDesc") as string;
			object value = registryKey2.GetValue("HardwareInformation.qwMemorySize");
			if (text2 != null && value != null)
			{
				try
				{
					dictionary[text2] = Convert.ToInt64(value, CultureInfo.InvariantCulture);
				}
				catch
				{
				}
			}
		}
		return dictionary;
	}

	private static bool LooksIntegrated(string name)
	{
		if (!name.Contains("Iris", StringComparison.OrdinalIgnoreCase) && !name.Contains("UHD Graphics", StringComparison.OrdinalIgnoreCase) && !name.Contains("HD Graphics", StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(name, "AMD Radeon\\(?TM\\)? Graphics$", RegexOptions.IgnoreCase))
		{
			if (name.Contains("Vega ", StringComparison.OrdinalIgnoreCase))
			{
				return name.Contains("Graphics", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
		return true;
	}

	private static PowerInfo CollectPower()
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Encoding standardOutputEncoding;
		try
		{
			standardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
		}
		catch
		{
			standardOutputEncoding = Encoding.Default;
		}
		using Process process = Process.Start(new ProcessStartInfo(PcDiagApplier.SystemToolPath("powercfg"), "/getactivescheme")
		{
			RedirectStandardOutput = true,
			StandardOutputEncoding = standardOutputEncoding,
			UseShellExecute = false,
			CreateNoWindow = true
		}) ?? throw new InvalidOperationException("powercfg не запустился");
		string input = process.StandardOutput.ReadToEnd();
		process.WaitForExit(5000);
		Match match = Regex.Match(input, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
		if (!match.Success)
		{
			throw new InvalidOperationException("powercfg: GUID не найден в выводе");
		}
		Guid guid = Guid.Parse(match.Value);
		Match match2 = Regex.Match(input, "\\(([^)]+)\\)\\s*$", RegexOptions.Multiline);
		string name = (match2.Success ? match2.Groups[1].Value.Trim() : "");
		PowerSchemeKind kind;
		if (guid == GuidBalanced)
		{
			kind = PowerSchemeKind.Balanced;
		}
		else if (guid == GuidHighPerf)
		{
			kind = PowerSchemeKind.HighPerformance;
		}
		else
		{
			kind = ((guid == GuidUltimate) ? PowerSchemeKind.Ultimate : ((guid == GuidSaver) ? PowerSchemeKind.PowerSaver : (UltimateSchemeNames.Any((string n) => name.Equals(n, StringComparison.OrdinalIgnoreCase)) ? PowerSchemeKind.Ultimate : (HighPerfSchemeNames.Any((string n) => name.Equals(n, StringComparison.OrdinalIgnoreCase)) ? PowerSchemeKind.HighPerformance : PowerSchemeKind.Custom))));
		}
		return new PowerInfo(guid, name, kind);
	}

	private static SecurityInfo CollectSecurity()
	{
		using (IEnumerator<ManagementObject> enumerator = Query("SELECT VirtualizationBasedSecurityStatus, SecurityServicesRunning FROM Win32_DeviceGuard", "\\\\.\\root\\Microsoft\\Windows\\DeviceGuard").GetEnumerator())
		{
			if (enumerator.MoveNext())
			{
				ManagementObject current = enumerator.Current;
				bool vbsRunning = ToInt(current["VirtualizationBasedSecurityStatus"]) == 2;
				object obj = current["SecurityServicesRunning"] as IEnumerable<object>;
				if (obj == null)
				{
					Array obj2 = current["SecurityServicesRunning"] as Array;
					obj = ((obj2 != null) ? obj2.Cast<object>() : null) ?? Enumerable.Empty<object>();
				}
				bool hvciRunning = ((IEnumerable<object>)obj).Any((object v) => ToInt(v) == 2);
				return new SecurityInfo(vbsRunning, hvciRunning);
			}
		}
		return new SecurityInfo(VbsRunning: false, HvciRunning: false);
	}

	private static GameDvrInfo CollectGameDvr()
	{
		bool? gameDvrEnabled = null;
		bool? appCaptureEnabled = null;
		using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("System\\GameConfigStore"))
		{
			if (registryKey?.GetValue("GameDVR_Enabled") is int num)
			{
				gameDvrEnabled = num != 0;
			}
		}
		using (RegistryKey registryKey2 = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\GameDVR"))
		{
			if (registryKey2?.GetValue("AppCaptureEnabled") is int num2)
			{
				appCaptureEnabled = num2 != 0;
			}
		}
		return new GameDvrInfo(gameDvrEnabled, appCaptureEnabled);
	}

	private static OsInfo CollectOs()
	{
		using (IEnumerator<ManagementObject> enumerator = Query("SELECT Caption, Version FROM Win32_OperatingSystem").GetEnumerator())
		{
			if (enumerator.MoveNext())
			{
				ManagementObject current = enumerator.Current;
				return new OsInfo(NeutralOsName() ?? ToStr(current["Caption"]), ToStr(current["Version"]));
			}
		}
		throw new InvalidOperationException("Win32_OperatingSystem вернул пусто");
	}

	private static string? NeutralOsName()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion");
			string text = registryKey?.GetValue("ProductName") as string;
			if (text == null || string.IsNullOrWhiteSpace(text))
			{
				return null;
			}
			if (int.TryParse(registryKey.GetValue("CurrentBuildNumber") as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) && result >= 22000)
			{
				text = text.Replace("Windows 10", "Windows 11", StringComparison.Ordinal);
			}
			return text.Trim();
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static bool CollectHasBattery()
	{
		using (IEnumerator<ManagementObject> enumerator = Query("SELECT DeviceID FROM Win32_Battery").GetEnumerator())
		{
			if (enumerator.MoveNext())
			{
				_ = enumerator.Current;
				return true;
			}
		}
		return false;
	}

	private static List<ServiceStateInfo> CollectServices()
	{
		Dictionary<string, ServiceStateInfo> found = new Dictionary<string, ServiceStateInfo>(StringComparer.OrdinalIgnoreCase);
		string text = string.Join(" OR ", TrackedServices.Select((string n) => "Name = '" + n + "'"));
		foreach (ManagementObject item in Query("SELECT Name, State, StartMode FROM Win32_Service WHERE " + text))
		{
			string text2 = ToStr(item["Name"]);
			found[text2] = new ServiceStateInfo(text2, Exists: true, string.Equals(ToStr(item["State"]), "Running", StringComparison.OrdinalIgnoreCase), ToStr(item["StartMode"]));
		}
		return TrackedServices.Select((string n) => (!found.TryGetValue(n, out ServiceStateInfo value)) ? new ServiceStateInfo(n, Exists: false, Running: false, "") : value).ToList();
	}

	private static List<AutostartEntry> CollectAutostart()
	{
		List<AutostartEntry> list = new List<AutostartEntry>();
		Read(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Run", "HKCU");
		Read(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", "HKLM");
		Read(Registry.LocalMachine, "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run", "HKLM32");
		return list;
		void Read(RegistryKey root, string path, string label)
		{
			using RegistryKey registryKey = root.OpenSubKey(path);
			if (registryKey != null)
			{
				string[] valueNames = registryKey.GetValueNames();
				foreach (string text in valueNames)
				{
					if (!string.IsNullOrWhiteSpace(text))
					{
						list.Add(new AutostartEntry(text, registryKey.GetValue(text)?.ToString() ?? "", label));
					}
				}
			}
		}
	}

	private static string GroupDisplay(string display)
	{
		if (!display.StartsWith("pcdiag.", StringComparison.Ordinal))
		{
			return display;
		}
		return Loc.T(display);
	}

	private static List<HeavyProcessInfo> CollectHeavyProcesses()
	{
		Dictionary<string, (string, int, long)> dictionary = new Dictionary<string, (string, int, long)>(StringComparer.Ordinal);
		Process[] processes = Process.GetProcesses();
		foreach (Process process in processes)
		{
			try
			{
				string name = process.ProcessName;
				(string[], string, string)[] processGroups = ProcessGroups;
				for (int j = 0; j < processGroups.Length; j++)
				{
					(string[], string, string) tuple = processGroups[j];
					if (tuple.Item1.Any((string n) => name.Equals(n, StringComparison.OrdinalIgnoreCase)))
					{
						dictionary.TryGetValue(tuple.Item2, out var value);
						dictionary[tuple.Item2] = (GroupDisplay(tuple.Item3), value.Item2 + 1, value.Item3 + process.WorkingSet64);
						break;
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
		return (from h in dictionary.Select((KeyValuePair<string, (string Display, int Count, long Bytes)> kv) => new HeavyProcessInfo(kv.Key, kv.Value.Display, kv.Value.Count, kv.Value.Bytes))
			orderby h.WorkingSetBytes descending
			select h).ToList();
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool EnumDisplaySettingsW(string? lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

	private static DisplayModeInfo CollectDisplay()
	{
		DEVMODE lpDevMode = new DEVMODE
		{
			dmSize = (ushort)Marshal.SizeOf<DEVMODE>()
		};
		if (!EnumDisplaySettingsW(null, -1, ref lpDevMode))
		{
			throw new InvalidOperationException("EnumDisplaySettings не отдал текущий режим");
		}
		uint dmPelsWidth = lpDevMode.dmPelsWidth;
		uint dmPelsHeight = lpDevMode.dmPelsHeight;
		uint dmDisplayFrequency = lpDevMode.dmDisplayFrequency;
		uint num = dmDisplayFrequency;
		DEVMODE lpDevMode2 = new DEVMODE
		{
			dmSize = lpDevMode.dmSize
		};
		for (int i = 0; EnumDisplaySettingsW(null, i, ref lpDevMode2); i++)
		{
			if (lpDevMode2.dmPelsWidth == dmPelsWidth && lpDevMode2.dmPelsHeight == dmPelsHeight && lpDevMode2.dmDisplayFrequency > num)
			{
				num = lpDevMode2.dmDisplayFrequency;
			}
		}
		return new DisplayModeInfo((int)dmPelsWidth, (int)dmPelsHeight, (int)dmDisplayFrequency, (int)num);
	}

	[DllImport("user32.dll")]
	private static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPathArrayElements, out uint numModeInfoArrayElements);

	[DllImport("user32.dll")]
	private static extern int QueryDisplayConfig(uint flags, ref uint numPathArrayElements, [Out] DISPLAYCONFIG_PATH_INFO[] pathArray, ref uint numModeInfoArrayElements, [Out] DISPLAYCONFIG_MODE_INFO[] modeArray, nint currentTopologyId);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool EnumDisplayDevicesW(string? lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

	private static IReadOnlyList<MonitorInfo> CollectMonitors()
	{
		List<(string, string)> list = EdidNames();
		Dictionary<(int, int), uint> dictionary = TargetIdsByPosition();
		Dictionary<uint, string> dictionary2 = EdidNamesByTargetId();
		List<MonitorInfo> list2 = new List<MonitorInfo>();
		DISPLAY_DEVICE lpDisplayDevice = new DISPLAY_DEVICE
		{
			cb = Marshal.SizeOf<DISPLAY_DEVICE>()
		};
		for (uint num = 0u; EnumDisplayDevicesW(null, num, ref lpDisplayDevice, 0u); num++)
		{
			if ((lpDisplayDevice.StateFlags & 1) == 0)
			{
				lpDisplayDevice = new DISPLAY_DEVICE
				{
					cb = lpDisplayDevice.cb
				};
				continue;
			}
			string deviceName = lpDisplayDevice.DeviceName;
			bool isPrimary = (lpDisplayDevice.StateFlags & 4) != 0;
			DEVMODE lpDevMode = new DEVMODE
			{
				dmSize = (ushort)Marshal.SizeOf<DEVMODE>()
			};
			if (EnumDisplaySettingsW(deviceName, -1, ref lpDevMode))
			{
				uint dmPelsWidth = lpDevMode.dmPelsWidth;
				uint dmPelsHeight = lpDevMode.dmPelsHeight;
				uint dmDisplayFrequency = lpDevMode.dmDisplayFrequency;
				uint dmDisplayFrequency2 = lpDevMode.dmDisplayFrequency;
				DEVMODE lpDevMode2 = new DEVMODE
				{
					dmSize = lpDevMode.dmSize
				};
				for (int i = 0; EnumDisplaySettingsW(deviceName, i, ref lpDevMode2); i++)
				{
					if (lpDevMode2.dmPelsWidth == dmPelsWidth && lpDevMode2.dmPelsHeight == dmPelsHeight && lpDevMode2.dmDisplayFrequency > dmDisplayFrequency2)
					{
						dmDisplayFrequency2 = lpDevMode2.dmDisplayFrequency;
					}
				}
				string text = "";
				DISPLAY_DEVICE lpDisplayDevice2 = new DISPLAY_DEVICE
				{
					cb = lpDisplayDevice.cb
				};
				if (EnumDisplayDevicesW(deviceName, 0u, ref lpDisplayDevice2, 1u))
				{
					string text2 = Squash(lpDisplayDevice2.DeviceID);
					foreach (var (text3, text4) in list)
					{
						if (text2.Length > 0 && text3.Length > 0 && text2.Contains(text3, StringComparison.Ordinal))
						{
							text = text4;
							break;
						}
					}
					if (text.Length == 0)
					{
						text = EdidNameFromRegistry(lpDisplayDevice2.DeviceID);
					}
				}
				if (text.Length == 0 && dictionary.TryGetValue((lpDevMode.dmPositionX, lpDevMode.dmPositionY), out var value) && dictionary2.TryGetValue(value, out var value2))
				{
					text = value2;
				}
				list2.Add(new MonitorInfo(text, deviceName.Replace("\\\\.\\", ""), lpDisplayDevice.DeviceString.Trim(), (int)dmPelsWidth, (int)dmPelsHeight, (int)dmDisplayFrequency, (int)dmDisplayFrequency2, isPrimary));
			}
			lpDisplayDevice = new DISPLAY_DEVICE
			{
				cb = lpDisplayDevice.cb
			};
		}
		return list2.OrderByDescending((MonitorInfo m) => m.IsPrimary).ToList();
	}

	private static List<(string Instance, string Name)> EdidNames()
	{
		List<(string, string)> list = new List<(string, string)>();
		try
		{
			foreach (ManagementObject item in Query("SELECT InstanceName, UserFriendlyName, ManufacturerName FROM WmiMonitorID", "\\\\.\\root\\wmi"))
			{
				string text = Squash(ToStr(item["InstanceName"]));
				string text2 = FromCharArray(item["UserFriendlyName"]);
				string text3 = FromCharArray(item["ManufacturerName"]);
				string text4;
				if (string.IsNullOrWhiteSpace(text2))
				{
					text4 = text3;
				}
				else
				{
					text4 = ((string.IsNullOrWhiteSpace(text3) || text2.StartsWith(text3, StringComparison.OrdinalIgnoreCase)) ? text2 : (text3 + " " + text2));
				}
				if (text.Length > 0 && !string.IsNullOrWhiteSpace(text4))
				{
					list.Add((text, text4.Trim()));
				}
			}
		}
		catch
		{
		}
		return list;
	}

	private static string EdidNameFromRegistry(string? interfacePath)
	{
		if (string.IsNullOrEmpty(interfacePath))
		{
			return "";
		}
		string[] array = interfacePath.Split('#');
		if (array.Length < 3)
		{
			return "";
		}
		string text = array[1];
		string value = array[2];
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey($"SYSTEM\\CurrentControlSet\\Enum\\DISPLAY\\{text}\\{value}\\Device Parameters");
			if (registryKey?.GetValue("EDID") is byte[] array2 && array2.Length >= 126)
			{
				for (int i = 54; i + 18 <= 126; i += 18)
				{
					if (array2[i] != 0 || array2[i + 1] != 0 || array2[i + 2] != 0 || array2[i + 3] != 252)
					{
						continue;
					}
					StringBuilder stringBuilder = new StringBuilder(13);
					for (int j = i + 5; j < i + 18; j++)
					{
						char c = (char)array2[j];
						if (c == '\n' || c == '\0')
						{
							break;
						}
						stringBuilder.Append(c);
					}
					string text2 = stringBuilder.ToString().Trim();
					if (text2.Length > 0)
					{
						return text2;
					}
				}
			}
		}
		catch
		{
		}
		return text.Trim();
	}

	private static Dictionary<(int X, int Y), uint> TargetIdsByPosition()
	{
		Dictionary<(int, int), uint> dictionary = new Dictionary<(int, int), uint>();
		try
		{
			if (GetDisplayConfigBufferSizes(2u, out var numPathArrayElements, out var numModeInfoArrayElements) != 0)
			{
				return dictionary;
			}
			DISPLAYCONFIG_PATH_INFO[] array = new DISPLAYCONFIG_PATH_INFO[numPathArrayElements];
			DISPLAYCONFIG_MODE_INFO[] array2 = new DISPLAYCONFIG_MODE_INFO[numModeInfoArrayElements];
			if (QueryDisplayConfig(2u, ref numPathArrayElements, array, ref numModeInfoArrayElements, array2, IntPtr.Zero) != 0)
			{
				return dictionary;
			}
			for (int i = 0; i < numPathArrayElements; i++)
			{
				uint modeInfoIdx = array[i].sourceInfo.modeInfoIdx;
				if (modeInfoIdx < numModeInfoArrayElements)
				{
					DISPLAYCONFIG_MODE_INFO dISPLAYCONFIG_MODE_INFO = array2[modeInfoIdx];
					if (dISPLAYCONFIG_MODE_INFO.infoType == 1)
					{
						dictionary[(dISPLAYCONFIG_MODE_INFO.info.sourceMode.position.x, dISPLAYCONFIG_MODE_INFO.info.sourceMode.position.y)] = array[i].targetInfo.id;
					}
				}
			}
		}
		catch
		{
		}
		return dictionary;
	}

	private static Dictionary<uint, string> EdidNamesByTargetId()
	{
		Dictionary<uint, string> dictionary = new Dictionary<uint, string>();
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum\\DISPLAY");
			if (registryKey == null)
			{
				return dictionary;
			}
			string[] subKeyNames = registryKey.GetSubKeyNames();
			foreach (string name in subKeyNames)
			{
				using RegistryKey registryKey2 = registryKey.OpenSubKey(name);
				if (registryKey2 == null)
				{
					continue;
				}
				string[] subKeyNames2 = registryKey2.GetSubKeyNames();
				foreach (string text in subKeyNames2)
				{
					int num = text.LastIndexOf("UID", StringComparison.OrdinalIgnoreCase);
					if (num < 0)
					{
						continue;
					}
					string text2 = text;
					int num2 = num + 3;
					if (!uint.TryParse(text2.Substring(num2, text2.Length - num2), out var result) || dictionary.ContainsKey(result))
					{
						continue;
					}
					using RegistryKey registryKey3 = registryKey2.OpenSubKey(text + "\\Device Parameters");
					if (registryKey3?.GetValue("EDID") is byte[] edid)
					{
						string text3 = EdidMonitorName(edid);
						if (text3.Length > 0)
						{
							dictionary[result] = text3;
						}
					}
				}
			}
		}
		catch
		{
		}
		return dictionary;
	}

	private static string EdidMonitorName(byte[] edid)
	{
		if (edid.Length < 126)
		{
			return "";
		}
		for (int i = 54; i + 18 <= 126; i += 18)
		{
			if (edid[i] != 0 || edid[i + 1] != 0 || edid[i + 2] != 0 || edid[i + 3] != 252)
			{
				continue;
			}
			StringBuilder stringBuilder = new StringBuilder(13);
			for (int j = i + 5; j < i + 18; j++)
			{
				char c = (char)edid[j];
				if (c == '\n' || c == '\0')
				{
					break;
				}
				stringBuilder.Append(c);
			}
			string text = stringBuilder.ToString().Trim();
			if (text.Length > 0)
			{
				return text;
			}
		}
		return "";
	}

	private static string FromCharArray(object? value)
	{
		if (!(value is ushort[] array))
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder(array.Length);
		ushort[] array2 = array;
		foreach (ushort num in array2)
		{
			if (num == 0)
			{
				break;
			}
			stringBuilder.Append((char)num);
		}
		return stringBuilder.ToString().Trim();
	}

	private static string Squash(string? s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		foreach (char c in s)
		{
			if (char.IsLetterOrDigit(c))
			{
				stringBuilder.Append(char.ToLowerInvariant(c));
			}
		}
		return stringBuilder.ToString();
	}

	private static NetworkInfo CollectNetwork()
	{
		bool hasWiredActive = false;
		bool hasWirelessActive = false;
		bool hasVpnActive = false;
		string text = "";
		string text2 = "";
		foreach (ManagementObject item in Query("SELECT Name, NetConnectionID, PhysicalAdapter FROM Win32_NetworkAdapter WHERE NetConnectionStatus = 2"))
		{
			object obj = item["PhysicalAdapter"];
			if (obj is bool && !(bool)obj)
			{
				continue;
			}
			string name = ToStr(item["Name"]);
			string text3 = ToStr(item["NetConnectionID"]);
			if (VirtualLanMarkers.Any((string m) => name.Contains(m, StringComparison.OrdinalIgnoreCase)))
			{
				continue;
			}
			if (TunnelMarkers.Any((string m) => name.Contains(m, StringComparison.OrdinalIgnoreCase)))
			{
				hasVpnActive = true;
				if (text2.Length == 0)
				{
					text2 = name;
				}
				continue;
			}
			if (new string[2] { name, text3 }.Any((string x) => x.Contains("Wireless", StringComparison.OrdinalIgnoreCase) || x.Contains("Wi-Fi", StringComparison.OrdinalIgnoreCase) || x.Contains("WiFi", StringComparison.OrdinalIgnoreCase) || x.Contains("802.11", StringComparison.OrdinalIgnoreCase) || x.Contains("Беспроводная", StringComparison.OrdinalIgnoreCase)))
			{
				hasWirelessActive = true;
			}
			else
			{
				hasWiredActive = true;
			}
			if (text.Length == 0)
			{
				text = name;
			}
		}
		return new NetworkInfo(hasWiredActive, hasWirelessActive, hasVpnActive, text, text2);
	}

	private static PagefileInfo CollectPagefile()
	{
		bool automaticManaged = false;
		bool flag = default;
		foreach (ManagementObject item in Query("SELECT AutomaticManagedPagefile FROM Win32_ComputerSystem"))
		{
			object obj = item["AutomaticManagedPagefile"];
			int num;
			if (obj is bool)
			{
				flag = (bool)obj;
				num = 1;
			}
			else
			{
				num = 0;
			}
			automaticManaged = (byte)((uint)num & (flag ? 1u : 0u)) != 0;
		}
		long num2 = 0L;
		bool present = false;
		foreach (ManagementObject item2 in Query("SELECT AllocatedBaseSize FROM Win32_PageFileUsage"))
		{
			present = true;
			num2 += ToLong(item2["AllocatedBaseSize"]);
		}
		return new PagefileInfo(automaticManaged, present, num2);
	}

	private static WinFeaturesInfo CollectWinFeatures()
	{
		bool? hagsOn = null;
		bool? gameModeOn = null;
		bool? transparencyOn = null;
		using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers"))
		{
			if (registryKey?.GetValue("HwSchMode") is int num)
			{
				hagsOn = num == 2;
			}
		}
		using (RegistryKey registryKey2 = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Microsoft\\GameBar"))
		{
			if (registryKey2?.GetValue("AutoGameModeEnabled") is int num2)
			{
				gameModeOn = num2 != 0;
			}
		}
		using (RegistryKey registryKey3 = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize"))
		{
			if (registryKey3?.GetValue("EnableTransparency") is int num3)
			{
				transparencyOn = num3 != 0;
			}
		}
		return new WinFeaturesInfo(hagsOn, gameModeOn, transparencyOn);
	}

	private static BcdInfo CollectBcd()
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Encoding standardOutputEncoding;
		try
		{
			standardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
		}
		catch
		{
			standardOutputEncoding = Encoding.Default;
		}
		using (Process process = Process.Start(new ProcessStartInfo(PcDiagApplier.SystemToolPath("bcdedit"), "/enum {current}")
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = standardOutputEncoding,
			UseShellExecute = false,
			CreateNoWindow = true
		}) ?? throw new InvalidOperationException("bcdedit не запустился"))
		{
			string text = process.StandardOutput.ReadToEnd();
			process.WaitForExit(5000);
			if (process.ExitCode != 0)
			{
				throw new InvalidOperationException("bcdedit: нет прав (нужен запуск от администратора)");
			}
			return new BcdInfo(Flag(text, "useplatformclock"), Flag(text, "disabledynamictick"));
		}
		static bool? Flag(string input, string name)
		{
			Match match = Regex.Match(input, name + "\\s+(\\S+)", RegexOptions.IgnoreCase);
			if (!match.Success)
			{
				return null;
			}
			string value = match.Groups[1].Value;
			return value.Equals("Yes", StringComparison.OrdinalIgnoreCase) || value.Equals("Да", StringComparison.OrdinalIgnoreCase);
		}
	}

	private static GameInstallInfo CollectGame(string gtaPath)
	{
		DiskMedia media = DiskMedia.Unknown;
		string pathRoot = Path.GetPathRoot(gtaPath);
		char c = ((!string.IsNullOrEmpty(pathRoot)) ? char.ToUpperInvariant(pathRoot[0]) : '\0');
		if (c >= 'A' && c <= 'Z')
		{
			int num = -1;
			foreach (ManagementObject item in Query($"SELECT DiskNumber FROM MSFT_Partition WHERE DriveLetter = '{c}'", "\\\\.\\root\\microsoft\\windows\\storage"))
			{
				num = ToInt(item["DiskNumber"]);
			}
			if (num >= 0)
			{
				foreach (ManagementObject item2 in Query($"SELECT MediaType FROM MSFT_PhysicalDisk WHERE DeviceId = '{num}'", "\\\\.\\root\\microsoft\\windows\\storage"))
				{
					media = ToInt(item2["MediaType"]) switch
					{
						3 => DiskMedia.Hdd, 
						4 => DiskMedia.Ssd, 
						5 => DiskMedia.Scm, 
						_ => DiskMedia.Unknown, 
					};
				}
			}
		}
		bool? inDefenderExclusions = null;
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows Defender\\Exclusions\\Paths");
			if (registryKey != null)
			{
				string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gtaPath));
				inDefenderExclusions = registryKey.GetValueNames().Any((string name) =>
				{
					string text = Path.TrimEndingDirectorySeparator(name.Trim());
					return full.StartsWith(text, StringComparison.OrdinalIgnoreCase) && text.Length >= 3;
				});
			}
		}
		catch
		{
		}
		return new GameInstallInfo(gtaPath, media, inDefenderExclusions);
	}

	private static List<AvProductInfo> CollectAv()
	{
		List<AvProductInfo> list = new List<AvProductInfo>();
		foreach (ManagementObject item in Query("SELECT displayName FROM AntiVirusProduct", "\\\\.\\root\\SecurityCenter2"))
		{
			string text = ToStr(item["displayName"]);
			if (text.Length > 0)
			{
				list.Add(new AvProductInfo(text));
			}
		}
		return list;
	}

	private static PrefetchInfo CollectPrefetch()
	{
		int? enablePrefetcher = null;
		int? enableSuperfetch = null;
		using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management\\PrefetchParameters");
		if (registryKey?.GetValue("EnablePrefetcher") is int value)
		{
			enablePrefetcher = value;
		}
		if (registryKey?.GetValue("EnableSuperfetch") is int value2)
		{
			enableSuperfetch = value2;
		}
		return new PrefetchInfo(enablePrefetcher, enableSuperfetch);
	}

	private static int? GetAcValue(string subGuid, string settingGuid)
	{
		using Process process = Process.Start(new ProcessStartInfo(PcDiagApplier.SystemToolPath("powercfg"), "/getacvalueindex scheme_current " + subGuid + " " + settingGuid)
		{
			RedirectStandardOutput = true,
			UseShellExecute = false,
			CreateNoWindow = true
		});
		if (process == null)
		{
			return null;
		}
		string input = process.StandardOutput.ReadToEnd();
		process.WaitForExit(5000);
		Match match = Regex.Match(input, "0x([0-9a-fA-F]+)");
		return match.Success ? new int?(Convert.ToInt32(match.Groups[1].Value, 16)) : ((int?)null);
	}

	private static PowerDetailsInfo CollectPowerDetails()
	{
		int? acValue = GetAcValue("54533251-82be-4824-96c1-47b60b740d00", "893dee8e-2bef-41e0-89c6-b55d0929964c");
		int? acValue2 = GetAcValue("2a737441-1930-4402-8d77-b2bebba308a3", "48e6b7a6-50f5-4782-a5d4-53bb8f07e226");
		return new PowerDetailsInfo(PcieAspm: GetAcValue("501a4d13-42af-4429-9fd1-a8218c268e20", "ee12f906-d277-404b-b6da-e5fa1a576df5"), MinProcessorPercent: acValue, UsbSelectiveSuspend: (!acValue2.HasValue) ? ((bool?)null) : new bool?(acValue2 != 0));
	}

	private static VisualFxInfo CollectVisualFx()
	{
		using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\VisualEffects");
		return new VisualFxInfo((registryKey?.GetValue("VisualFXSetting") is int value) ? new int?(value) : ((int?)null));
	}

	private static GameProcessInfo? CollectGameProcess()
	{
		string[] gameProcessNames = GameProcessNames;
		for (int i = 0; i < gameProcessNames.Length; i++)
		{
			Process[] processesByName = Process.GetProcessesByName(gameProcessNames[i]);
			int num = 0;
			if (num >= processesByName.Length)
			{
				continue;
			}
			Process process = processesByName[num];
			try
			{
				long num2 = process.ProcessorAffinity;
				int num3 = 0;
				for (ulong num4 = (ulong)num2; num4 != 0L; num4 >>= 1)
				{
					if ((num4 & 1) != 0L)
					{
						num3++;
					}
				}
				return new GameProcessInfo(process.ProcessName, process.PriorityClass.ToString(), num3, Environment.ProcessorCount);
			}
			catch (Exception ex)
			{
				return new GameProcessInfo(process.ProcessName, "недоступно: " + ex.Message, 0, Environment.ProcessorCount);
			}
			finally
			{
				process.Dispose();
			}
		}
		return null;
	}
}
