using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace MiamiGraphics.Shell.Services;

internal static class GpuAccelSettings
{
	private sealed class Stored
	{
		public string Mode { get; set; } = "high";

		public List<string> RegistryPaths { get; set; } = new List<string>();
	}

	[ComImport]
	[Guid("770aae78-f26f-4dba-a829-253c83d1b387")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IDXGIFactory1
	{
		void SetPrivateData();

		void SetPrivateDataInterface();

		void GetPrivateData();

		void GetParent();

		void EnumAdapters();

		void MakeWindowAssociation();

		void GetWindowAssociation();

		void CreateSwapChain();

		void CreateSoftwareAdapter();

		[PreserveSig]
		int EnumAdapters1(uint adapter, [MarshalAs(UnmanagedType.Interface)] out IDXGIAdapter1? ppAdapter);

		[PreserveSig]
		int IsCurrent();
	}

	[ComImport]
	[Guid("29038f61-3839-4626-91fd-086879011a05")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IDXGIAdapter1
	{
		void SetPrivateData();

		void SetPrivateDataInterface();

		void GetPrivateData();

		void GetParent();

		void EnumOutputs();

		void GetDesc();

		void CheckInterfaceSupport();

		[PreserveSig]
		int GetDesc1(out DXGI_ADAPTER_DESC1 desc);
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct DXGI_ADAPTER_DESC1
	{
		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string Description;

		public uint VendorId;

		public uint DeviceId;

		public uint SubSysId;

		public uint Revision;

		public nuint DedicatedVideoMemory;

		public nuint DedicatedSystemMemory;

		public nuint SharedSystemMemory;

		public uint AdapterLuidLow;

		public int AdapterLuidHigh;

		public uint Flags;
	}

	public const string Auto = "auto";

	public const string High = "high";

	public const string Off = "off";

	public const string Fallback = "fallback";

	private const string HighArgs = "--force_high_performance_gpu";

	private const string OffArgs = "--disable-gpu --disable-gpu-compositing";

	private const string UserGpuPrefsKey = "Software\\Microsoft\\DirectX\\UserGpuPreferences";

	private const string HighPerfValue = "GpuPreference=2;";

	private static readonly object Gate = new object();

	private static string? _appliedProfile;

	private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
		WriteIndented = true
	};

	private static List<string> _highPaths = new List<string>();

	private static int _releaseGen;

	private static int _lastGpuPid;

	private static readonly Lazy<List<GpuAdapterDto>> Adapters = new Lazy<List<GpuAdapterDto>>(EnumerateAdapters, isThreadSafe: true);

	private static string ConfigDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config");

	private static string ConfigPath => Path.Combine(ConfigDir, "gpu.json");

	public static string SoftwareFlagPath => Path.Combine(ConfigDir, "wv2_software.flag");

	private static string RestartPidPath => Path.Combine(ConfigDir, "gpu_restart.pid");

	public static bool SoftwareFallbackActive
	{
		get
		{
			try
			{
				return File.Exists(SoftwareFlagPath);
			}
			catch
			{
				return false;
			}
		}
	}

	private static string Normalize(string? mode)
	{
		if (mode?.Trim().ToLowerInvariant() == "off")
		{
			return "off";
		}
		return "high";
	}

	private static Stored Load()
	{
		try
		{
			if (File.Exists(ConfigPath))
			{
				Stored stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(ConfigPath), JsonOpts);
				if (stored != null)
				{
					stored.Mode = Normalize(stored.Mode);
					Stored stored2 = stored;
					if (stored2.RegistryPaths == null)
					{
						List<string> list = (stored2.RegistryPaths = new List<string>());
					}
					return stored;
				}
			}
		}
		catch (Exception ex)
		{
			SessionLog.Warn("gpu", "gpu.json не читается, режим high: " + ex.Message);
		}
		return new Stored();
	}

	private static void Save(Stored s)
	{
		Directory.CreateDirectory(ConfigDir);
		string text = ConfigPath + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(s, JsonOpts));
		File.Move(text, ConfigPath, overwrite: true);
	}

	public static string ReadMode()
	{
		lock (Gate)
		{
			return Load().Mode;
		}
	}

	public static void SetMode(string? mode)
	{
		string text = mode?.Trim().ToLowerInvariant();
		bool flag;
		switch (text)
		{
		case "auto":
		case "high":
		case "off":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			throw new ArgumentException("unknown gpu mode '" + mode + "'");
		}
		text = Normalize(text);
		lock (Gate)
		{
			Stored stored = Load();
			stored.Mode = text;
			Save(stored);
		}
		if (text == "high")
		{
			try
			{
				if (File.Exists(SoftwareFlagPath))
				{
					File.Delete(SoftwareFlagPath);
					SessionLog.Info("gpu", "режим " + text + " выбран вручную - флаг программного рендера снят");
				}
			}
			catch (Exception ex)
			{
				SessionLog.Error("gpu", "не удалось снять флаг программного рендера", ex);
			}
		}
		SessionLog.Info("gpu", "режим ускорения: " + text + " (со следующего запуска)");
	}

	public static string PrepareForStart(string mode, string? bundledRuntimeFolder, string? runtimeVersion)
	{
		try
		{
			if (mode == "high")
			{
				_highPaths = WebViewExeCandidates(bundledRuntimeFolder, runtimeVersion);
				ApplyHighPerfPreference(_highPaths);
			}
			else
			{
				_highPaths = new List<string>();
				ApplyHighPerfPreference(Array.Empty<string>());
			}
		}
		catch (Exception ex)
		{
			SessionLog.Error("gpu", "предпочтение видеокарты Windows не выставилось", ex);
		}
		if (!(mode == "high"))
		{
			if (mode == "off")
			{
				return "--disable-gpu --disable-gpu-compositing";
			}
			return "";
		}
		return "--force_high_performance_gpu";
	}

	public static void RemoveOwnedPreferences()
	{
		try
		{
			ApplyHighPerfPreference(Array.Empty<string>());
		}
		catch (Exception ex)
		{
			SessionLog.Warn("gpu", "предпочтение видеокарты не снялось: " + ex.Message);
		}
	}

	public static async Task ReleaseAfterGpuStartAsync(CoreWebView2Environment env, int previousGpuPid = 0)
	{
		if (_highPaths.Count == 0)
		{
			return;
		}
		int gen = Interlocked.Increment(ref _releaseGen);
		int seen = 0;
		for (int i = 0; i < 60; i++)
		{
			if (seen != 0)
			{
				break;
			}
			try
			{
				foreach (CoreWebView2ProcessInfo processInfo in env.GetProcessInfos())
				{
					if (processInfo.Kind == CoreWebView2ProcessKind.Gpu && processInfo.ProcessId != previousGpuPid)
					{
						seen = processInfo.ProcessId;
						break;
					}
				}
			}
			catch
			{
			}
			if (seen == 0)
			{
				await Task.Delay(250);
			}
		}
		await Task.Delay(1500);
		if (gen == Volatile.Read(in _releaseGen))
		{
			_lastGpuPid = seen;
			RemoveOwnedPreferences();
			SessionLog.Info("gpu", (seen > 0) ? $"GPU-процесс {seen} поднялся - временное предпочтение Windows снято" : "GPU-процесс не замечен за 15 с - временное предпочтение Windows снято");
		}
	}

	public static void RearmAfterGpuCrash(CoreWebView2Environment env)
	{
		if (_highPaths.Count != 0 && !(_appliedProfile != "high"))
		{
			try
			{
				ApplyHighPerfPreference(_highPaths);
			}
			catch (Exception ex)
			{
				SessionLog.Warn("gpu", "предпочтение после падения GPU не встало: " + ex.Message);
				return;
			}
			ReleaseAfterGpuStartAsync(env, _lastGpuPid);
		}
	}

	public static void MarkApplied(string profile)
	{
		_appliedProfile = profile;
		SessionLog.Info("gpu", "WebView2 стартовал в режиме " + profile);
	}

	public static void WaitForPreviousBrowser()
	{
		try
		{
			if (!File.Exists(RestartPidPath))
			{
				return;
			}
			string s = File.ReadAllText(RestartPidPath).Trim();
			try
			{
				File.Delete(RestartPidPath);
			}
			catch
			{
			}
			if (!int.TryParse(s, out var result) || result <= 0)
			{
				return;
			}
			using Process process = Process.GetProcessById(result);
			if (!process.WaitForExit(10000))
			{
				SessionLog.Warn("gpu", $"браузер прошлого экземпляра (pid {result}) не вышел за 10 с");
			}
		}
		catch
		{
		}
	}

	private static List<string> WebViewExeCandidates(string? bundledRuntimeFolder, string? runtimeVersion)
	{
		List<string> list = new List<string>();
		if (!string.IsNullOrWhiteSpace(bundledRuntimeFolder))
		{
			string path = Path.Combine(bundledRuntimeFolder, "msedgewebview2.exe");
			if (File.Exists(path))
			{
				list.Add(Path.GetFullPath(path));
			}
			return list;
		}
		string text = runtimeVersion?.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
		if (string.IsNullOrWhiteSpace(text))
		{
			return list;
		}
		string[] array = new string[3]
		{
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
			Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
		};
		foreach (string text2 in array)
		{
			if (string.IsNullOrWhiteSpace(text2))
			{
				continue;
			}
			string text3 = Path.Combine(text2, "Microsoft", "EdgeWebView", "Application", text, "msedgewebview2.exe");
			try
			{
				if (File.Exists(text3) && !list.Contains(text3, StringComparer.OrdinalIgnoreCase))
				{
					list.Add(text3);
				}
			}
			catch
			{
			}
		}
		return list;
	}

	private static void ApplyHighPerfPreference(IReadOnlyCollection<string> wanted)
	{
		lock (Gate)
		{
			Stored stored = Load();
			if (wanted.Count == 0 && stored.RegistryPaths.Count == 0)
			{
				return;
			}
			using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\DirectX\\UserGpuPreferences", writable: true);
			if (registryKey == null)
			{
				return;
			}
			bool flag = false;
			foreach (string old in stored.RegistryPaths.ToList())
			{
				if (wanted.Contains(old, StringComparer.OrdinalIgnoreCase))
				{
					continue;
				}
				try
				{
					if (registryKey.GetValue(old) is string text && text == "GpuPreference=2;")
					{
						registryKey.DeleteValue(old, throwOnMissingValue: false);
					}
				}
				catch (Exception ex)
				{
					SessionLog.Warn("gpu", "не снялось предпочтение для " + old + ": " + ex.Message);
				}
				stored.RegistryPaths.RemoveAll((string x) => string.Equals(x, old, StringComparison.OrdinalIgnoreCase));
				flag = true;
			}
			foreach (string item in wanted)
			{
				bool flag2 = stored.RegistryPaths.Contains(item, StringComparer.OrdinalIgnoreCase);
				if (!(registryKey.GetValue(item) is string text2))
				{
					registryKey.SetValue(item, "GpuPreference=2;", RegistryValueKind.String);
					if (!flag2)
					{
						stored.RegistryPaths.Add(item);
						flag = true;
					}
					SessionLog.Info("gpu", "мощная видеокарта для " + item);
				}
				else if (text2 != "GpuPreference=2;" && !flag2)
				{
					SessionLog.Info("gpu", $"у {item} своё предпочтение Windows ({text2}) - не трогаем");
				}
				else if ((text2 != "GpuPreference=2;") & flag2)
				{
					registryKey.SetValue(item, "GpuPreference=2;", RegistryValueKind.String);
				}
			}
			if (!flag)
			{
				return;
			}
			try
			{
				Save(stored);
			}
			catch (Exception ex2)
			{
				SessionLog.Error("gpu", "gpu.json не записался", ex2);
			}
		}
	}

	public static GpuAccelInfoDto GetInfo()
	{
		string text = ReadMode();
		bool softwareFallbackActive = SoftwareFallbackActive;
		List<GpuAdapterDto> value = Adapters.Value;
		GpuAdapterDto gpuAdapterDto = (from a in value
			where !a.Integrated
			orderby a.DedicatedMb descending
			select a).FirstOrDefault();
		bool hybrid = (object)gpuAdapterDto != null && value.Any((GpuAdapterDto a) => a.Integrated);
		string text2 = (softwareFallbackActive ? "fallback" : text);
		string appliedProfile = _appliedProfile;
		bool needsRestart = appliedProfile != null && appliedProfile != text2;
		return new GpuAccelInfoDto(text, softwareFallbackActive, value, hybrid, gpuAdapterDto?.Name, needsRestart, appliedProfile);
	}

	public static bool TryRestart(int? browserProcessId)
	{
		if (CriticalOperationGuard.IsActive)
		{
			SessionLog.Warn("gpu", "перезапуск отклонён: идёт критичная операция");
			return false;
		}
		string processPath = Environment.ProcessPath;
		if (string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath))
		{
			return false;
		}
		if (browserProcessId.HasValue)
		{
			int valueOrDefault = browserProcessId.GetValueOrDefault();
			if (valueOrDefault > 0)
			{
				try
				{
					Directory.CreateDirectory(ConfigDir);
					File.WriteAllText(RestartPidPath, valueOrDefault.ToString());
				}
				catch
				{
				}
			}
		}
		try
		{
			Process.Start(new ProcessStartInfo
			{
				FileName = processPath,
				Arguments = $"--wait-pid={Environment.ProcessId}",
				UseShellExecute = true,
				WorkingDirectory = (Path.GetDirectoryName(processPath) ?? AppContext.BaseDirectory)
			});
		}
		catch (Exception ex)
		{
			SessionLog.Error("gpu", "перезапуск не удался", ex);
			try
			{
				File.Delete(RestartPidPath);
			}
			catch
			{
			}
			return false;
		}
		SessionLog.Info("gpu", "перезапуск лаунчера из настроек");
		(Application.Current?.Dispatcher)?.BeginInvoke((Action)(() =>
		{
			Application.Current?.Shutdown();
		}), DispatcherPriority.Background);
		return true;
	}

	private static List<GpuAdapterDto> EnumerateAdapters()
	{
		List<GpuAdapterDto> list = new List<GpuAdapterDto>();
		IDXGIFactory1 factory = null;
		try
		{
			Guid riid = typeof(IDXGIFactory1).GUID;
			if (CreateDXGIFactory1(ref riid, out factory) < 0 || factory == null)
			{
				return list;
			}
			IDXGIAdapter1 ppAdapter;
			for (uint num = 0u; num < 16 && factory.EnumAdapters1(num, out ppAdapter) >= 0; num++)
			{
				if (ppAdapter == null)
				{
					break;
				}
				try
				{
					if (ppAdapter.GetDesc1(out var desc) >= 0 && (desc.Flags & 2) == 0 && desc.VendorId != 5140)
					{
						string name = (desc.Description ?? "").Trim();
						long dedicatedMb = (long)((ulong)desc.DedicatedVideoMemory / 1048576uL);
						string text;
						switch (desc.VendorId)
						{
						case 4318u:
							text = "nvidia";
							break;
						case 4098u:
						case 4130u:
							text = "amd";
							break;
						case 32902u:
							text = "intel";
							break;
						case 20803u:
							text = "qualcomm";
							break;
						default:
							text = "other";
							break;
						}
						string vendor = text;
						list.Add(new GpuAdapterDto(name, vendor, dedicatedMb, LooksIntegrated(vendor, name, dedicatedMb)));
					}
				}
				finally
				{
					Marshal.ReleaseComObject(ppAdapter);
				}
			}
		}
		catch (Exception ex)
		{
			SessionLog.Warn("gpu", "DXGI: видеокарты не прочитались: " + ex.Message);
		}
		finally
		{
			if (factory != null)
			{
				Marshal.ReleaseComObject(factory);
			}
		}
		return list;
	}

	private static bool LooksIntegrated(string vendor, string name, long dedicatedMb)
	{
		return vendor switch
		{
			"nvidia" => false, 
			"intel" => dedicatedMb < 2048, 
			"amd" => dedicatedMb < 1024 || (Regex.IsMatch(name, "Graphics\\s*$", RegexOptions.IgnoreCase) && !name.Contains("RX", StringComparison.OrdinalIgnoreCase)), 
			_ => dedicatedMb < 1024, 
		};
	}

	[DllImport("dxgi.dll", ExactSpelling = true)]
	private static extern int CreateDXGIFactory1(ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IDXGIFactory1? factory);
}
