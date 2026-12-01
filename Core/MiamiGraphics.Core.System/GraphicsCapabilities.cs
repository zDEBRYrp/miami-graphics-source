using System;
using System.Globalization;
using System.Management;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace MiamiGraphics.Core.System;

public sealed class GraphicsCapabilities
{
	public GpuVendor Vendor { get; init; }

	public string GpuName { get; init; } = "Unknown GPU";

	public RtxGeneration RtxGen { get; init; }

	public string DriverVersionRaw { get; init; } = "";

	public double NvidiaDriverVersion { get; init; }

	public bool HagsEnabled { get; init; }

	public bool SmoothMotionSupported => RtxGen switch
	{
		RtxGeneration.Rtx50 => NvidiaDriverVersion >= 572.16, 
		RtxGeneration.Rtx40 => NvidiaDriverVersion >= 590.26, 
		_ => false, 
	};

	public string SmoothMotionMinDriver => RtxGen switch
	{
		RtxGeneration.Rtx50 => "572.16", 
		RtxGeneration.Rtx40 => "590.26", 
		_ => "", 
	};

	public string Dlss5Tier
	{
		get
		{
			switch (RtxGen)
			{
			case RtxGeneration.Rtx50:
				return "native";
			case RtxGeneration.Rtx20:
			case RtxGeneration.Rtx30:
			case RtxGeneration.Rtx40:
				return "fp16";
			default:
				return "none";
			}
		}
	}

	public double Dlss5MinDriver
	{
		get
		{
			if (RtxGen == RtxGeneration.Rtx50)
			{
				return 616.64;
			}
			return 616.56;
		}
	}

	public bool Dlss5DriverOk
	{
		get
		{
			if (Dlss5Tier != "none")
			{
				return NvidiaDriverVersion >= Dlss5MinDriver;
			}
			return false;
		}
	}

	public static GraphicsCapabilities Detect()
	{
		try
		{
			Task<GraphicsCapabilities> task = Task.Run((Func<GraphicsCapabilities>)DetectCore);
			return task.Wait(TimeSpan.FromSeconds(12.0)) ? task.Result : Fallback();
		}
		catch
		{
			return Fallback();
		}
	}

	private static GraphicsCapabilities Fallback()
	{
		return new GraphicsCapabilities
		{
			Vendor = GpuVendor.Unknown,
			GpuName = "Unknown GPU",
			RtxGen = RtxGeneration.None
		};
	}

	private static GraphicsCapabilities DetectCore()
	{
		string gpuName = "Unknown GPU";
		string text = "";
		GpuVendor gpuVendor = GpuVendor.Unknown;
		try
		{
			using ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("select Name, DriverVersion from Win32_VideoController");
			foreach (ManagementObject item in managementObjectSearcher.Get())
			{
				string text2 = item["Name"]?.ToString() ?? "";
				if (string.IsNullOrEmpty(text2))
				{
					continue;
				}
				if (text2.Contains("Intel", StringComparison.OrdinalIgnoreCase) || text2.Contains("HD Graphics", StringComparison.OrdinalIgnoreCase) || text2.Contains("UHD", StringComparison.OrdinalIgnoreCase))
				{
					if (gpuVendor == GpuVendor.Unknown)
					{
						gpuName = text2;
						gpuVendor = GpuVendor.Intel;
						text = item["DriverVersion"]?.ToString() ?? "";
					}
					continue;
				}
				if (text2.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
				{
					gpuName = text2;
					gpuVendor = GpuVendor.Nvidia;
					text = item["DriverVersion"]?.ToString() ?? "";
					break;
				}
				if (text2.Contains("AMD", StringComparison.OrdinalIgnoreCase) || text2.Contains("Radeon", StringComparison.OrdinalIgnoreCase))
				{
					gpuName = text2;
					gpuVendor = GpuVendor.Amd;
					text = item["DriverVersion"]?.ToString() ?? "";
				}
			}
		}
		catch
		{
		}
		RtxGeneration rtxGen = DetectRtxGen(gpuName);
		double nvidiaDriverVersion = ((gpuVendor == GpuVendor.Nvidia) ? ParseNvidiaDriverVersion(text) : 0.0);
		bool hagsEnabled = DetectHags();
		return new GraphicsCapabilities
		{
			Vendor = gpuVendor,
			GpuName = gpuName,
			RtxGen = rtxGen,
			DriverVersionRaw = text,
			NvidiaDriverVersion = nvidiaDriverVersion,
			HagsEnabled = hagsEnabled
		};
	}

	private static RtxGeneration DetectRtxGen(string gpuName)
	{
		if (string.IsNullOrEmpty(gpuName))
		{
			return RtxGeneration.None;
		}
		Match match = Regex.Match(gpuName, "RTX\\s+(\\d)", RegexOptions.IgnoreCase);
		if (!match.Success)
		{
			return RtxGeneration.None;
		}
		return match.Groups[1].Value switch
		{
			"2" => RtxGeneration.Rtx20, 
			"3" => RtxGeneration.Rtx30, 
			"4" => RtxGeneration.Rtx40, 
			"5" => RtxGeneration.Rtx50, 
			_ => RtxGeneration.None, 
		};
	}

	private static double ParseNvidiaDriverVersion(string raw)
	{
		if (string.IsNullOrEmpty(raw))
		{
			return 0.0;
		}
		string[] array = raw.Split('.');
		if (array.Length < 2)
		{
			return 0.0;
		}
		string text = array[^2] + array[^1];
		if (text.Length < 5)
		{
			return 0.0;
		}
		int length = text.Length;
		int num = length - 5;
		string text2 = text.Substring(num, length - num);
		string text3 = text2.Substring(0, 3);
		string text4 = text2;
		if (double.TryParse(text3 + "." + text4.Substring(3, text4.Length - 3), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return result;
		}
		return 0.0;
	}

	private static bool DetectHags()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers");
			return registryKey?.GetValue("HwSchMode") is int num && num == 2;
		}
		catch
		{
			return false;
		}
	}
}
