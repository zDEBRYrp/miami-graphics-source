using System;
using System.Runtime.InteropServices;
using System.Text;
using MiamiGraphics.Core.I18n;
using Microsoft.Win32;

namespace MiamiGraphics.Core.System;

public static class AnisotropicFilterDetector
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

	private const uint ANISO_MODE_SELECTOR_ID = 282245910u;

	private const uint ANISO_MODE_LEVEL_ID = 270426537u;

	private const int NVDRS_SETTING_SIZE = 12320;

	private const int OFFSET_SETTING_ID = 4100;

	private const int OFFSET_SETTING_TYPE = 4104;

	private const int OFFSET_CURRENT_VALUE = 8220;

	private static readonly uint NVDRS_SETTING_VER = 77856u;

	public static AfDetectResult Detect()
	{
		try
		{
			AfDetectResult afDetectResult = DetectNvidia();
			if (afDetectResult.Detectable)
			{
				return afDetectResult;
			}
		}
		catch
		{
		}
		try
		{
			AfDetectResult afDetectResult2 = DetectAmd();
			if (afDetectResult2.Detectable)
			{
				return afDetectResult2;
			}
		}
		catch
		{
		}
		return new AfDetectResult("other", Applied: false, Detectable: false, "no supported GPU driver detected");
	}

	public static AfApplyResult Apply()
	{
		try
		{
			AfApplyResult afApplyResult = ApplyNvidia();
			if (afApplyResult.Handled)
			{
				return afApplyResult;
			}
		}
		catch (Exception ex)
		{
			return new AfApplyResult(Handled: true, Success: false, "nvidia", ex.Message);
		}
		try
		{
			AfApplyResult afApplyResult2 = ApplyAmd();
			if (afApplyResult2.Handled)
			{
				return afApplyResult2;
			}
		}
		catch (Exception ex2)
		{
			return new AfApplyResult(Handled: true, Success: false, "amd", ex2.Message);
		}
		return new AfApplyResult(Handled: false, Success: false, "other", Loc.T("error.gpuVendorUnknown"));
	}

	private static AfDetectResult DetectNvidia()
	{
		nint s = IntPtr.Zero;
		try
		{
			if (Nvapi.Initialize() != 0)
			{
				return new AfDetectResult("nvidia", Applied: false, Detectable: false, "NvAPI_Initialize failed");
			}
			if (Nvapi.CreateSession(out s) != 0 || s == IntPtr.Zero)
			{
				return new AfDetectResult("nvidia", Applied: false, Detectable: false, "NvAPI_DRS_CreateSession failed");
			}
			if (Nvapi.LoadSettings(s) != 0)
			{
				return new AfDetectResult("nvidia", Applied: false, Detectable: false, "NvAPI_DRS_LoadSettings failed");
			}
			nint num = AllocUnicodeString("Grand Theft Auto V");
			try
			{
				int num2 = Nvapi.FindProfileByName(s, num, out var p);
				if (num2 != 0 || p == IntPtr.Zero)
				{
					return new AfDetectResult("nvidia", Applied: false, Detectable: true, $"GTA profile not found (nvapi {num2})");
				}
				int settingU = GetSettingU32(s, p, 282245910u, out var found);
				int settingU2 = GetSettingU32(s, p, 270426537u, out var found2);
				bool applied = ((found && settingU == 1) & found2) && settingU2 == 16;
				string detail = "selector=" + (found ? settingU.ToString() : "-") + " level=" + (found2 ? settingU2.ToString() : "-");
				return new AfDetectResult("nvidia", applied, Detectable: true, detail);
			}
			finally
			{
				Marshal.FreeHGlobal(num);
			}
		}
		catch (DllNotFoundException)
		{
			return new AfDetectResult("nvidia", Applied: false, Detectable: false, "nvapi64.dll not found");
		}
		catch (EntryPointNotFoundException ex2)
		{
			return new AfDetectResult("nvidia", Applied: false, Detectable: false, ex2.Message);
		}
		catch (Exception ex3)
		{
			return new AfDetectResult("nvidia", Applied: false, Detectable: false, ex3.Message);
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

	private static AfApplyResult ApplyNvidia()
	{
		nint s = IntPtr.Zero;
		try
		{
			if (Nvapi.Initialize() != 0)
			{
				return new AfApplyResult(Handled: true, Success: false, "nvidia", "NvAPI_Initialize failed");
			}
			if (Nvapi.CreateSession(out s) != 0 || s == IntPtr.Zero)
			{
				return new AfApplyResult(Handled: true, Success: false, "nvidia", "NvAPI_DRS_CreateSession failed");
			}
			if (Nvapi.LoadSettings(s) != 0)
			{
				return new AfApplyResult(Handled: true, Success: false, "nvidia", "NvAPI_DRS_LoadSettings failed");
			}
			nint num = AllocUnicodeString("Grand Theft Auto V");
			try
			{
				if (Nvapi.FindProfileByName(s, num, out var p) != 0 || p == IntPtr.Zero)
				{
					return new AfApplyResult(Handled: true, Success: false, "nvidia", Loc.T("error.nvidiaProfileMissing"));
				}
				int num2 = SetSettingU32(s, p, 282245910u, 1u);
				int num3 = SetSettingU32(s, p, 270426537u, 16u);
				if (num2 != 0 || num3 != 0)
				{
					return new AfApplyResult(Handled: true, Success: false, "nvidia", $"NvAPI_DRS_SetSetting failed ({num2}/{num3})");
				}
				int num4 = Nvapi.SaveSettings(s);
				if (num4 != 0)
				{
					return new AfApplyResult(Handled: true, Success: false, "nvidia", $"NvAPI_DRS_SaveSettings failed ({num4})");
				}
				return new AfApplyResult(Handled: true, Success: true, "nvidia", null);
			}
			finally
			{
				Marshal.FreeHGlobal(num);
			}
		}
		catch (DllNotFoundException)
		{
			return new AfApplyResult(Handled: false, Success: false, "nvidia", "nvapi64.dll not found");
		}
		catch (EntryPointNotFoundException ex2)
		{
			return new AfApplyResult(Handled: true, Success: false, "nvidia", ex2.Message);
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

	private static AfDetectResult DetectAmd()
	{
		using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}");
		if (registryKey == null)
		{
			return new AfDetectResult("amd", Applied: false, Detectable: false, "display class key missing");
		}
		string[] subKeyNames = registryKey.GetSubKeyNames();
		foreach (string text in subKeyNames)
		{
			if (text.Length != 4)
			{
				continue;
			}
			using RegistryKey registryKey2 = registryKey.OpenSubKey(text);
			if (registryKey2 != null)
			{
				string text2 = (registryKey2.GetValue("DriverDesc") as string) ?? string.Empty;
				if (text2.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 || text2.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					string text3 = ReadRegString(registryKey2, "AnisoDegree");
					bool applied = text3 == "16";
					return new AfDetectResult("amd", applied, Detectable: true, "AnisoDegree=" + (text3 ?? "<none>"));
				}
			}
		}
		return new AfDetectResult("amd", Applied: false, Detectable: false, "no AMD adapter in registry");
	}

	private static AfApplyResult ApplyAmd()
	{
		using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}");
		if (registryKey == null)
		{
			return new AfApplyResult(Handled: false, Success: false, "amd", "display class key missing");
		}
		string[] subKeyNames = registryKey.GetSubKeyNames();
		foreach (string text in subKeyNames)
		{
			if (text.Length != 4)
			{
				continue;
			}
			using (RegistryKey registryKey2 = registryKey.OpenSubKey(text))
			{
				string text2 = (registryKey2?.GetValue("DriverDesc") as string) ?? string.Empty;
				if (text2.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) < 0 && text2.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) < 0)
				{
					continue;
				}
			}
			using RegistryKey registryKey3 = registryKey.OpenSubKey(text, writable: true);
			if (registryKey3 == null)
			{
				return new AfApplyResult(Handled: true, Success: false, "amd", Loc.T("error.amdRegistryNoAccess"));
			}
			registryKey3.SetValue("AnisoDegree", Encoding.Unicode.GetBytes("16\0"), RegistryValueKind.Binary);
			registryKey3.SetValue("AnisoDegree_NA", Encoding.Unicode.GetBytes("0\0"), RegistryValueKind.Binary);
			return new AfApplyResult(Handled: true, Success: true, "amd", null);
		}
		return new AfApplyResult(Handled: false, Success: false, "amd", "no AMD adapter in registry");
	}

	private static string? ReadRegString(RegistryKey key, string name)
	{
		object value = key.GetValue(name);
		if (value is byte[] bytes)
		{
			return Encoding.Unicode.GetString(bytes).TrimEnd('\0');
		}
		if (value is string result)
		{
			return result;
		}
		return null;
	}
}
