using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace MiamiGraphics.Core.PcDiag;

[SupportedOSPlatform("windows")]
public static class PcDiagTweakCatalog
{
	public enum TweakState
	{
		Ready,
		Done,
		NotApplicable
	}

	public sealed record CatalogItem(string Id, string Grade, bool RequiresRestart, bool InAllSafe, TweakState State, Dictionary<string, string> Data);

	private const string GraphicsDriversPath = "SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers";

	private const string SystemProfile = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile";

	private const string GamesTask = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games";

	private const string PriorityControl = "SYSTEM\\CurrentControlSet\\Control\\PriorityControl";

	private const string MousePath = "Control Panel\\Mouse";

	private const string GameBarPath = "SOFTWARE\\Microsoft\\GameBar";

	internal static readonly string[] PlaceboFlags = new string[4] { "-high", "-norestrictions", "-nomemrestrict", "-veryhigh" };

	public static List<CatalogItem> List(string? gtaPath)
	{
		List<CatalogItem> list = new List<CatalogItem>
		{
			Item("mmcss-games", "micro", restart: false, inAllSafe: true, MmcssDone() ? TweakState.Done : TweakState.Ready),
			Item("system-responsiveness", "micro", restart: false, inAllSafe: true, (ReadDword(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile", "SystemResponsiveness") == 10) ? TweakState.Done : TweakState.Ready),
			Item("gamebar-nexus-off", "micro", restart: false, inAllSafe: true, (ReadDword(Registry.CurrentUser, "SOFTWARE\\Microsoft\\GameBar", "UseNexusForGameBarEnabled") == 0) ? TweakState.Done : TweakState.Ready),
			Item("stickykeys-off", "device", restart: false, inAllSafe: true, StickyDone() ? TweakState.Done : TweakState.Ready),
			Item("mouse-accel-off", "device", restart: false, inAllSafe: false, MouseAccelDone() ? TweakState.Done : TweakState.Ready),
			Item("w32-priority-separation", "experiment", restart: false, inAllSafe: false, (ReadDword(Registry.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\PriorityControl", "Win32PrioritySeparation") == 38) ? TweakState.Done : TweakState.Ready),
			Item("network-throttling-off", "experiment", restart: false, inAllSafe: false, (ReadDword(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile", "NetworkThrottlingIndex") == -1) ? TweakState.Done : TweakState.Ready),
			new CatalogItem("nvidia-profile", "works", RequiresRestart: false, InAllSafe: false, NvidiaState(), new Dictionary<string, string>()),
			Item("hags-on", "experiment", restart: true, inAllSafe: false, (Environment.OSVersion.Version.Build < 19041) ? TweakState.NotApplicable : ((ReadDword(Registry.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers", "HwSchMode") == 2) ? TweakState.Done : TweakState.Ready)),
			Item("fso-off-gta", "experiment", restart: false, inAllSafe: false, FsoState(gtaPath)),
			Item("power-throttling-gta", "micro", restart: false, inAllSafe: true, PowerThrottleState(gtaPath)),
			Item("widgets-off", "micro", restart: true, inAllSafe: true, (Environment.OSVersion.Version.Build < 22000) ? TweakState.NotApplicable : ((ReadDword(Registry.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Dsh", "AllowNewsAndInterests") == 0) ? TweakState.Done : TweakState.Ready)),
			Item("background-apps-off", "micro", restart: false, inAllSafe: true, (ReadDword(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\BackgroundAccessApplications", "GlobalUserDisabled") == 1) ? TweakState.Done : TweakState.Ready)
		};
		(TweakState, Dictionary<string, string>) tuple = CommandlineState(gtaPath);
		list.Add(new CatalogItem("commandline-clean", "works", RequiresRestart: false, tuple.Item1 == TweakState.Ready, tuple.Item1, tuple.Item2));
		(TweakState, Dictionary<string, string>) tuple2 = ShaderCacheState();
		list.Add(new CatalogItem("shader-cache-clean", "maintenance", RequiresRestart: false, InAllSafe: false, tuple2.Item1, tuple2.Item2));
		(TweakState, Dictionary<string, string>) tuple3 = TempState();
		list.Add(new CatalogItem("temp-clean", "maintenance", RequiresRestart: false, InAllSafe: false, tuple3.Item1, tuple3.Item2));
		return list;
		static CatalogItem Item(string id, string grade, bool restart, bool inAllSafe, TweakState state)
		{
			return new CatalogItem(id, grade, restart, inAllSafe, state, new Dictionary<string, string>());
		}
	}

	private static TweakState FsoState(string? gtaPath)
	{
		if (string.IsNullOrEmpty(gtaPath))
		{
			return TweakState.NotApplicable;
		}
		string text = Path.Combine(gtaPath, "GTA5.exe");
		if (!File.Exists(text))
		{
			return TweakState.NotApplicable;
		}
		string? text2 = ReadString(Registry.CurrentUser, "Software\\Microsoft\\Windows NT\\CurrentVersion\\AppCompatFlags\\Layers", text);
		if (text2 == null || !text2.Contains("DISABLEDXMAXIMIZEDWINDOWEDMODE", StringComparison.OrdinalIgnoreCase))
		{
			return TweakState.Ready;
		}
		return TweakState.Done;
	}

	private static TweakState PowerThrottleState(string? gtaPath)
	{
		if (string.IsNullOrEmpty(gtaPath))
		{
			return TweakState.NotApplicable;
		}
		if (!File.Exists(Path.Combine(gtaPath, "GTA5.exe")))
		{
			return TweakState.NotApplicable;
		}
		try
		{
			var (num, text) = PcDiagApplier.RunTool("powercfg", "/powerthrottling list");
			if (num != 0)
			{
				return TweakState.Ready;
			}
			return text.Contains("GTA5.exe", StringComparison.OrdinalIgnoreCase) ? TweakState.Done : TweakState.Ready;
		}
		catch
		{
			return TweakState.Ready;
		}
	}

	private static TweakState NvidiaState()
	{
		try
		{
			if (!PcDiagNvidia.IsAvailable())
			{
				return TweakState.NotApplicable;
			}
			PcDiagNvidia.ProfileState profileState = PcDiagNvidia.ReadState();
			if (!profileState.AppBound)
			{
				return TweakState.Ready;
			}
			for (int i = 0; i < PcDiagNvidia.TargetSettings.Length; i++)
			{
				if (profileState.CurrentValues[i] != PcDiagNvidia.TargetSettings[i].Value)
				{
					return TweakState.Ready;
				}
			}
			return TweakState.Done;
		}
		catch
		{
			return TweakState.NotApplicable;
		}
	}

	internal static int? ReadDword(RegistryKey root, string path, string name)
	{
		using RegistryKey registryKey = root.OpenSubKey(path);
		return (registryKey?.GetValue(name) is int value) ? new int?(value) : ((int?)null);
	}

	private static string? ReadString(RegistryKey root, string path, string name)
	{
		using RegistryKey registryKey = root.OpenSubKey(path);
		return registryKey?.GetValue(name)?.ToString();
	}

	private static bool MmcssDone()
	{
		if (ReadDword(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "GPU Priority") == 8 && ReadDword(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "Priority") == 6)
		{
			return ReadString(Registry.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "Scheduling Category") == "High";
		}
		return false;
	}

	private static bool StickyDone()
	{
		return ReadString(Registry.CurrentUser, "Control Panel\\Accessibility\\StickyKeys", "Flags") == "506";
	}

	private static bool MouseAccelDone()
	{
		return ReadString(Registry.CurrentUser, "Control Panel\\Mouse", "MouseSpeed") == "0";
	}

	private static (TweakState State, Dictionary<string, string> Data) CommandlineState(string? gtaPath)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		if (string.IsNullOrEmpty(gtaPath))
		{
			return (State: TweakState.NotApplicable, Data: dictionary);
		}
		string path = Path.Combine(gtaPath, "commandline.txt");
		if (!File.Exists(path))
		{
			return (State: TweakState.Done, Data: dictionary);
		}
		try
		{
			string text = File.ReadAllText(path);
			List<string> list = PlaceboFlags.Where((string f) => text.Contains(f, StringComparison.OrdinalIgnoreCase)).ToList();
			if (list.Count == 0)
			{
				return (State: TweakState.Done, Data: dictionary);
			}
			dictionary["flags"] = string.Join(", ", list);
			return (State: TweakState.Ready, Data: dictionary);
		}
		catch
		{
			return (State: TweakState.NotApplicable, Data: dictionary);
		}
	}

	internal static IEnumerable<string> ShaderCacheDirs()
	{
		string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		yield return Path.Combine(local, "NVIDIA", "DXCache");
		yield return Path.Combine(local, "NVIDIA", "GLCache");
		yield return Path.Combine(local, "D3DSCache");
		yield return Path.Combine(local, "AMD", "DxCache");
		yield return Path.Combine(local, "AMD", "DxcCache");
	}

	private static (TweakState State, Dictionary<string, string> Data) ShaderCacheState()
	{
		long num = 0L;
		foreach (string item2 in ShaderCacheDirs())
		{
			try
			{
				if (Directory.Exists(item2))
				{
					num += new DirectoryInfo(item2).EnumerateFiles("*", SearchOption.AllDirectories).Sum((FileInfo f) => f.Length);
				}
			}
			catch
			{
			}
		}
		Dictionary<string, string> item = new Dictionary<string, string> { ["mb"] = (num / 1048576).ToString(CultureInfo.InvariantCulture) };
		return (State: (num <= 67108864) ? TweakState.Done : TweakState.Ready, Data: item);
	}

	private static (TweakState State, Dictionary<string, string> Data) TempState()
	{
		long num = 0L;
		try
		{
			string tempPath = Path.GetTempPath();
			DateTime cutoff = DateTime.UtcNow.AddDays(-7.0);
			num = new DirectoryInfo(tempPath).EnumerateFiles("*", SearchOption.AllDirectories).Where((FileInfo f) =>
			{
				try
				{
					return f.LastWriteTimeUtc < cutoff;
				}
				catch
				{
					return false;
				}
			}).Sum((FileInfo f) =>
			{
				try
				{
					return f.Length;
				}
				catch
				{
					return 0L;
				}
			});
		}
		catch
		{
		}
		Dictionary<string, string> item = new Dictionary<string, string> { ["mb"] = (num / 1048576).ToString(CultureInfo.InvariantCulture) };
		return (State: (num <= 268435456) ? TweakState.Done : TweakState.Ready, Data: item);
	}
}
