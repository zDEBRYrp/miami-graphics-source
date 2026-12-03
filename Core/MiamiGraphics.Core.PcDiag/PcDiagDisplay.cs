using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.PcDiag;

[SupportedOSPlatform("windows")]
internal static class PcDiagDisplay
{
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

	private const int EnumCurrentSettings = -1;

	private const uint CdsUpdateRegistry = 1u;

	private const uint DmDisplayFrequency = 4194304u;

	private const int SmCMonitors = 80;

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool EnumDisplaySettingsW(string? deviceName, int modeNum, ref DEVMODE devMode);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int ChangeDisplaySettingsW(ref DEVMODE devMode, uint flags);

	public static (int CurrentHz, int MaxHz) Current()
	{
		DEVMODE devMode = new DEVMODE
		{
			dmSize = (ushort)Marshal.SizeOf<DEVMODE>()
		};
		if (!EnumDisplaySettingsW(null, -1, ref devMode))
		{
			throw new InvalidOperationException(Loc.T("pcdiag.displayModeUnreadable"));
		}
		uint dmPelsWidth = devMode.dmPelsWidth;
		uint dmPelsHeight = devMode.dmPelsHeight;
		uint dmDisplayFrequency = devMode.dmDisplayFrequency;
		DEVMODE devMode2 = new DEVMODE
		{
			dmSize = devMode.dmSize
		};
		for (int i = 0; EnumDisplaySettingsW(null, i, ref devMode2); i++)
		{
			if (devMode2.dmPelsWidth == dmPelsWidth && devMode2.dmPelsHeight == dmPelsHeight && devMode2.dmDisplayFrequency > dmDisplayFrequency)
			{
				dmDisplayFrequency = devMode2.dmDisplayFrequency;
			}
		}
		return (CurrentHz: (int)devMode.dmDisplayFrequency, MaxHz: (int)dmDisplayFrequency);
	}

	[DllImport("user32.dll")]
	private static extern int GetSystemMetrics(int index);

	public static int? MaxHzSingleMonitor()
	{
		if (GetSystemMetrics(80) != 1)
		{
			return null;
		}
		DEVMODE devMode = new DEVMODE
		{
			dmSize = (ushort)Marshal.SizeOf<DEVMODE>()
		};
		uint num = 0u;
		for (int i = 0; EnumDisplaySettingsW(null, i, ref devMode); i++)
		{
			if (devMode.dmDisplayFrequency > num)
			{
				num = devMode.dmDisplayFrequency;
			}
		}
		if (num <= 1)
		{
			return null;
		}
		return (int)num;
	}

	public static bool SetHz(int hz)
	{
		DEVMODE devMode = new DEVMODE
		{
			dmSize = (ushort)Marshal.SizeOf<DEVMODE>()
		};
		if (!EnumDisplaySettingsW(null, -1, ref devMode))
		{
			return false;
		}
		devMode.dmDisplayFrequency = (uint)hz;
		devMode.dmFields = 4194304u;
		return ChangeDisplaySettingsW(ref devMode, 1u) == 0;
	}
}
