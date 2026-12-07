using System;
using System.Runtime.InteropServices;

namespace MiamiGraphics.Core.System;

public static class SmoothMotionController
{
	private static class Nvapi
	{
		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate int InitDele();

		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate int CreateSessionDele(out nint session);

		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate int LoadSettingsDele(nint session);

		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate int FindProfileDele(nint session, nint name, out nint profile);

		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate int GetSettingDele(nint session, nint profile, uint settingId, nint setting);

		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate int SetSettingDele(nint session, nint profile, nint setting);

		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate int SaveSettingsDele(nint session);

		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate int DestroySessionDele(nint session);

		private static InitDele? _init;

		private static CreateSessionDele? _create;

		private static LoadSettingsDele? _load;

		private static FindProfileDele? _find;

		private static GetSettingDele? _get;

		private static SetSettingDele? _set;

		private static SaveSettingsDele? _save;

		private static DestroySessionDele? _destroy;

		[DllImport("nvapi64.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvapi_QueryInterface")]
		private static extern nint NvAPI_QueryInterface(uint id);

		private static T Resolve<T>(uint id) where T : Delegate
		{
			nint num = NvAPI_QueryInterface(id);
			if (num == IntPtr.Zero)
			{
				throw new EntryPointNotFoundException($"NvAPI function 0x{id:X8} unavailable");
			}
			return Marshal.GetDelegateForFunctionPointer<T>(num);
		}

		public static int Initialize()
		{
			return (_init ?? (_init = Resolve<InitDele>(22079528u)))();
		}

		public static int CreateSession(out nint s)
		{
			return (_create ?? (_create = Resolve<CreateSessionDele>(110417198u)))(out s);
		}

		public static int LoadSettings(nint s)
		{
			return (_load ?? (_load = Resolve<LoadSettingsDele>(928890219u)))(s);
		}

		public static int FindProfileByName(nint s, nint n, out nint p)
		{
			return (_find ?? (_find = Resolve<FindProfileDele>(2118818315u)))(s, n, out p);
		}

		public static int GetSetting(nint s, nint pr, uint id, nint set)
		{
			return (_get ?? (_get = Resolve<GetSettingDele>(1941930808u)))(s, pr, id, set);
		}

		public static int SetSetting(nint s, nint pr, nint set)
		{
			return (_set ?? (_set = Resolve<SetSettingDele>(1467863554u)))(s, pr, set);
		}

		public static int SaveSettings(nint s)
		{
			return (_save ?? (_save = Resolve<SaveSettingsDele>(4240211476u)))(s);
		}

		public static int DestroySession(nint s)
		{
			return (_destroy ?? (_destroy = Resolve<DestroySessionDele>(3671707640u)))(s);
		}
	}

	private const uint SMOOTH_MOTION_ENABLE_ID = 2966652096u;

	private const int NVDRS_SETTING_SIZE = 12320;

	private const int OFFSET_SETTING_ID = 4100;

	private const int OFFSET_SETTING_TYPE = 4104;

	private const int OFFSET_CURRENT_VALUE = 8220;

	private static readonly uint NVDRS_SETTING_VER = 77856u;

	public static SmoothMotionStatus Detect()
	{
		try
		{
			return DetectNvidia();
		}
		catch (DllNotFoundException)
		{
			return new SmoothMotionStatus(Supported: false, Enabled: false, Detectable: false, "nvapi64.dll not found");
		}
		catch (Exception ex2)
		{
			return new SmoothMotionStatus(Supported: false, Enabled: false, Detectable: false, ex2.Message);
		}
	}

	public static SmoothMotionStatus SetEnabled(bool enabled)
	{
		try
		{
			return ApplyNvidia(enabled);
		}
		catch (DllNotFoundException)
		{
			return new SmoothMotionStatus(Supported: false, Enabled: false, Detectable: false, "nvapi64.dll not found");
		}
		catch (Exception ex2)
		{
			return new SmoothMotionStatus(Supported: false, Enabled: false, Detectable: false, ex2.Message);
		}
	}

	private static SmoothMotionStatus DetectNvidia()
	{
		nint s = IntPtr.Zero;
		try
		{
			if (Nvapi.Initialize() != 0)
			{
				return new SmoothMotionStatus(Supported: false, Enabled: false, Detectable: false, "NvAPI_Initialize failed");
			}
			if (Nvapi.CreateSession(out s) != 0 || s == IntPtr.Zero)
			{
				return new SmoothMotionStatus(Supported: false, Enabled: false, Detectable: false, "NvAPI_DRS_CreateSession failed");
			}
			if (Nvapi.LoadSettings(s) != 0)
			{
				return new SmoothMotionStatus(Supported: false, Enabled: false, Detectable: false, "NvAPI_DRS_LoadSettings failed");
			}
			nint num = AllocUnicodeString("Grand Theft Auto V");
			try
			{
				if (Nvapi.FindProfileByName(s, num, out var p) != 0 || p == IntPtr.Zero)
				{
					return new SmoothMotionStatus(Supported: true, Enabled: false, Detectable: true, "GTA profile not found - Smooth Motion not configured");
				}
				int settingU = GetSettingU32(s, p, 2966652096u, out var found);
				bool enabled = found && settingU == 1;
				return new SmoothMotionStatus(Supported: true, enabled, Detectable: true, "SmoothMotion=" + ((!found) ? "unset" : settingU.ToString()));
			}
			finally
			{
				Marshal.FreeHGlobal(num);
			}
		}
		finally
		{
			if (s != IntPtr.Zero)
			{
				try
				{
					Nvapi.DestroySession(s);
				}
				catch
				{
				}
			}
		}
	}

	private static SmoothMotionStatus ApplyNvidia(bool enabled)
	{
		nint s = IntPtr.Zero;
		try
		{
			if (Nvapi.Initialize() != 0)
			{
				return new SmoothMotionStatus(Supported: false, Enabled: false, Detectable: false, "NvAPI_Initialize failed");
			}
			if (Nvapi.CreateSession(out s) != 0 || s == IntPtr.Zero)
			{
				return new SmoothMotionStatus(Supported: false, Enabled: false, Detectable: false, "NvAPI_DRS_CreateSession failed");
			}
			if (Nvapi.LoadSettings(s) != 0)
			{
				return new SmoothMotionStatus(Supported: false, Enabled: false, Detectable: false, "NvAPI_DRS_LoadSettings failed");
			}
			nint num = AllocUnicodeString("Grand Theft Auto V");
			try
			{
				if (Nvapi.FindProfileByName(s, num, out var p) != 0 || p == IntPtr.Zero)
				{
					return new SmoothMotionStatus(Supported: true, Enabled: false, Detectable: false, "GTA V NVIDIA profile not found");
				}
				uint value = (enabled ? 1u : 0u);
				int num2 = SetSettingU32(s, p, 2966652096u, value);
				if (num2 != 0)
				{
					return new SmoothMotionStatus(Supported: true, Enabled: false, Detectable: false, $"NvAPI_DRS_SetSetting failed ({num2})");
				}
				int num3 = Nvapi.SaveSettings(s);
				if (num3 != 0)
				{
					return new SmoothMotionStatus(Supported: true, Enabled: false, Detectable: false, $"NvAPI_DRS_SaveSettings failed ({num3})");
				}
				return new SmoothMotionStatus(Supported: true, enabled, Detectable: true, null);
			}
			finally
			{
				Marshal.FreeHGlobal(num);
			}
		}
		finally
		{
			if (s != IntPtr.Zero)
			{
				try
				{
					Nvapi.DestroySession(s);
				}
				catch
				{
				}
			}
		}
	}

	private static int GetSettingU32(nint session, nint profile, uint settingId, out bool found)
	{
		found = false;
		nint num = Marshal.AllocHGlobal(12320);
		try
		{
			for (int i = 0; i < 12320; i += 4)
			{
				Marshal.WriteInt32(num, i, 0);
			}
			Marshal.WriteInt32(num, 0, (int)NVDRS_SETTING_VER);
			if (Nvapi.GetSetting(session, profile, settingId, num) != 0)
			{
				return 0;
			}
			found = true;
			return Marshal.ReadInt32(num, 8220);
		}
		finally
		{
			Marshal.FreeHGlobal(num);
		}
	}

	private static int SetSettingU32(nint session, nint profile, uint settingId, uint value)
	{
		nint num = Marshal.AllocHGlobal(12320);
		try
		{
			for (int i = 0; i < 12320; i += 4)
			{
				Marshal.WriteInt32(num, i, 0);
			}
			Marshal.WriteInt32(num, 0, (int)NVDRS_SETTING_VER);
			Marshal.WriteInt32(num, 4100, (int)settingId);
			Marshal.WriteInt32(num, 4104, 0);
			Marshal.WriteInt32(num, 8220, (int)value);
			return Nvapi.SetSetting(session, profile, num);
		}
		finally
		{
			Marshal.FreeHGlobal(num);
		}
	}

	private static nint AllocUnicodeString(string s)
	{
		nint num = Marshal.AllocHGlobal(4096);
		for (int i = 0; i < 2048; i++)
		{
			Marshal.WriteInt16(num, i * 2, 0);
		}
		for (int j = 0; j < s.Length && j < 2047; j++)
		{
			Marshal.WriteInt16(num, j * 2, (short)s[j]);
		}
		return num;
	}
}
