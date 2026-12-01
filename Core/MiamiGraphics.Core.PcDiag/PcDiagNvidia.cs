using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.PcDiag;

[SupportedOSPlatform("windows")]
public static class PcDiagNvidia
{
	private delegate int InitializeDel();

	private delegate int UnloadDel();

	private delegate int CreateSessionDel(out nint session);

	private delegate int DestroySessionDel(nint session);

	private delegate int LoadSettingsDel(nint session);

	private delegate int SaveSettingsDel(nint session);

	private delegate int FindProfileByNameDel(nint session, [MarshalAs(UnmanagedType.LPWStr)] string name, out nint profile);

	private delegate int CreateProfileDel(nint session, ref NvdrsProfile profile, out nint handle);

	private delegate int DeleteProfileDel(nint session, nint profile);

	private delegate int CreateApplicationDel(nint session, nint profile, ref NvdrsApplication app);

	private delegate int FindApplicationByNameDel(nint session, [MarshalAs(UnmanagedType.LPWStr)] string appName, out nint profile, ref NvdrsApplication app);

	private delegate int SetSettingDel(nint session, nint profile, ref NvdrsSetting setting);

	private delegate int GetSettingDel(nint session, nint profile, uint settingId, ref NvdrsSetting setting);

	private delegate int DeleteProfileSettingDel(nint session, nint profile, uint settingId);

	[StructLayout(LayoutKind.Explicit, Size = 4100)]
	private struct SettingUnion
	{
		[FieldOffset(0)]
		public uint DwordValue;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
	private struct NvdrsSetting
	{
		public uint Version;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 2048)]
		public string SettingName;

		public uint SettingId;

		public uint SettingType;

		public uint SettingLocation;

		public uint IsCurrentPredefined;

		public uint IsPredefinedValid;

		public SettingUnion Predefined;

		public SettingUnion Current;

		public static NvdrsSetting Create()
		{
			return new NvdrsSetting
			{
				Version = (uint)(Marshal.SizeOf<NvdrsSetting>() | 0x10000),
				SettingName = ""
			};
		}
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
	private struct NvdrsProfile
	{
		public uint Version;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 2048)]
		public string ProfileName;

		public uint GpuSupport;

		public uint IsPredefined;

		public uint NumOfApps;

		public uint NumOfSettings;

		public static NvdrsProfile Create(string name)
		{
			return new NvdrsProfile
			{
				Version = (uint)(Marshal.SizeOf<NvdrsProfile>() | 0x10000),
				ProfileName = name,
				GpuSupport = 1u
			};
		}
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
	private struct NvdrsApplication
	{
		public uint Version;

		public uint IsPredefined;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 2048)]
		public string AppName;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 2048)]
		public string UserFriendlyName;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 2048)]
		public string Launcher;

		public static NvdrsApplication Create(string appName)
		{
			return new NvdrsApplication
			{
				Version = (uint)(Marshal.SizeOf<NvdrsApplication>() | 0x10000),
				AppName = appName,
				UserFriendlyName = appName,
				Launcher = ""
			};
		}
	}

	private sealed class DrsSession : IDisposable
	{
		public nint Handle;

		private readonly DestroySessionDel _destroy;

		private readonly UnloadDel _unload;

		public DrsSession()
		{
			Check(Fn<InitializeDel>(22079528u)(), "Initialize");
			_unload = Fn<UnloadDel>(3526090110u);
			Check(Fn<CreateSessionDel>(110417198u)(out Handle), "CreateSession");
			_destroy = Fn<DestroySessionDel>(3671707640u);
			Check(Fn<LoadSettingsDel>(928890219u)(Handle), "LoadSettings");
		}

		public void Dispose()
		{
			try
			{
				_destroy(Handle);
			}
			catch
			{
			}
			try
			{
				_unload();
			}
			catch
			{
			}
		}
	}

	public sealed record ProfileState(bool AppBound, uint?[] CurrentValues);

	public const string ProfileName = "Miami Graphics - GTA V";

	public const string AppName = "gta5.exe";

	private const uint PreferredPstateId = 274197361u;

	private const uint PrerenderLimitId = 8102046u;

	private const uint ShaderCacheMaxSizeId = 11306135u;

	private const uint PstatePreferMax = 1u;

	private const uint PrerenderMin = 1u;

	private const uint ShaderCacheKb = 10485760u;

	public static readonly (uint Id, uint Value)[] TargetSettings = new (uint, uint)[3]
	{
		(274197361u, 1u),
		(8102046u, 1u),
		(11306135u, 10485760u)
	};

	private static readonly (uint Min, uint Max)[] RevertRanges = new (uint, uint)[3]
	{
		(0u, 5u),
		(0u, 255u),
		(0u, uint.MaxValue)
	};

	[DllImport("nvapi64.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvapi_QueryInterface")]
	private static extern nint QueryInterface(uint id);

	private static T Fn<T>(uint id) where T : Delegate
	{
		nint num = QueryInterface(id);
		if (num == IntPtr.Zero)
		{
			throw new InvalidOperationException(Loc.T("pcdiag.nvapiFunctionMissing", ("id", $"0x{id:X8}")));
		}
		return Marshal.GetDelegateForFunctionPointer<T>(num);
	}

	private static void Check(int status, string what)
	{
		if (status != 0)
		{
			throw new InvalidOperationException(Loc.T("pcdiag.nvapiError", ("what", what), ("code", status.ToString(CultureInfo.InvariantCulture))));
		}
	}

	public static bool IsAvailable()
	{
		try
		{
			return QueryInterface(22079528u) != IntPtr.Zero;
		}
		catch
		{
			return false;
		}
	}

	public static ProfileState ReadState()
	{
		using DrsSession drsSession = new DrsSession();
		NvdrsApplication app = NvdrsApplication.Create("");
		if (Fn<FindApplicationByNameDel>(4008011442u)(drsSession.Handle, "gta5.exe", out var profile, ref app) != 0)
		{
			return new ProfileState(AppBound: false, new uint?[TargetSettings.Length]);
		}
		GetSettingDel getSettingDel = Fn<GetSettingDel>(1941930808u);
		uint?[] array = new uint?[TargetSettings.Length];
		for (int i = 0; i < TargetSettings.Length; i++)
		{
			NvdrsSetting setting = NvdrsSetting.Create();
			array[i] = ((getSettingDel(drsSession.Handle, profile, TargetSettings[i].Id, ref setting) == 0) ? new uint?(setting.Current.DwordValue) : ((uint?)null));
		}
		return new ProfileState(AppBound: true, array);
	}

	public static (string Message, Dictionary<string, string?> Previous) Apply()
	{
		using DrsSession drsSession = new DrsSession();
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		NvdrsApplication app = NvdrsApplication.Create("");
		if (Fn<FindApplicationByNameDel>(4008011442u)(drsSession.Handle, "gta5.exe", out var profile, ref app) == 0)
		{
			dictionary["created"] = "0";
			GetSettingDel getSettingDel = Fn<GetSettingDel>(1941930808u);
			for (int i = 0; i < TargetSettings.Length; i++)
			{
				NvdrsSetting setting = NvdrsSetting.Create();
				dictionary["v" + i] = ((getSettingDel(drsSession.Handle, profile, TargetSettings[i].Id, ref setting) == 0) ? setting.Current.DwordValue.ToString(CultureInfo.InvariantCulture) : "");
			}
		}
		else
		{
			dictionary["created"] = "1";
			NvdrsProfile profile2 = NvdrsProfile.Create("Miami Graphics - GTA V");
			Check(Fn<CreateProfileDel>(3424084072u)(drsSession.Handle, ref profile2, out profile), "CreateProfile");
			NvdrsApplication app2 = NvdrsApplication.Create("gta5.exe");
			Check(Fn<CreateApplicationDel>(1128770014u)(drsSession.Handle, profile, ref app2), "CreateApplication");
		}
		SetSettingDel setSettingDel = Fn<SetSettingDel>(1467863554u);
		(uint, uint)[] targetSettings = TargetSettings;
		for (int j = 0; j < targetSettings.Length; j++)
		{
			(uint, uint) tuple = targetSettings[j];
			uint item = tuple.Item1;
			uint item2 = tuple.Item2;
			NvdrsSetting setting2 = NvdrsSetting.Create();
			setting2.SettingId = item;
			setting2.SettingType = 0u;
			setting2.Current.DwordValue = item2;
			Check(setSettingDel(drsSession.Handle, profile, ref setting2), $"SetSetting 0x{item:X8}");
		}
		Check(Fn<SaveSettingsDel>(4240211476u)(drsSession.Handle), "SaveSettings");
		return (Message: Loc.T("pcdiag.nvidia.applied"), Previous: dictionary);
	}

	private static uint?[] ValidateRevert(IReadOnlyDictionary<string, string?> prev)
	{
		string valueOrDefault = prev.GetValueOrDefault("created");
		if ((!(valueOrDefault == "0") && !(valueOrDefault == "1")) || 1 == 0)
		{
			throw new PcDiagApplier.JournalValueException("created");
		}
		uint?[] array = new uint?[TargetSettings.Length];
		if (valueOrDefault == "1")
		{
			return array;
		}
		for (int i = 0; i < TargetSettings.Length; i++)
		{
			string valueOrDefault2 = prev.GetValueOrDefault("v" + i);
			if (!string.IsNullOrEmpty(valueOrDefault2))
			{
				if (valueOrDefault2.Length > 10 || !valueOrDefault2.All(char.IsAsciiDigit) || !uint.TryParse(valueOrDefault2, NumberStyles.None, CultureInfo.InvariantCulture, out var result) || result < RevertRanges[i].Min || result > RevertRanges[i].Max)
				{
					throw new PcDiagApplier.JournalValueException("v" + i);
				}
				array[i] = result;
			}
		}
		return array;
	}

	public static string Revert(IReadOnlyDictionary<string, string?> prev)
	{
		uint?[] array = ValidateRevert(prev);
		using DrsSession drsSession = new DrsSession();
		if (prev.TryGetValue("created", out string value) && value == "1")
		{
			if (Fn<FindProfileByNameDel>(2118818315u)(drsSession.Handle, "Miami Graphics - GTA V", out var profile) == 0)
			{
				Check(Fn<DeleteProfileDel>(386478598u)(drsSession.Handle, profile), "DeleteProfile");
				Check(Fn<SaveSettingsDel>(4240211476u)(drsSession.Handle), "SaveSettings");
			}
			return Loc.T("pcdiag.nvidia.removedOurs");
		}
		NvdrsApplication app = NvdrsApplication.Create("");
		if (Fn<FindApplicationByNameDel>(4008011442u)(drsSession.Handle, "gta5.exe", out var profile2, ref app) != 0)
		{
			return Loc.T("pcdiag.nvidia.nothingToRevert");
		}
		SetSettingDel setSettingDel = Fn<SetSettingDel>(1467863554u);
		DeleteProfileSettingDel deleteProfileSettingDel = Fn<DeleteProfileSettingDel>(3835847522u);
		for (int i = 0; i < TargetSettings.Length; i++)
		{
			uint? num = array[i];
			if (!num.HasValue)
			{
				deleteProfileSettingDel(drsSession.Handle, profile2, TargetSettings[i].Id);
				continue;
			}
			NvdrsSetting setting = NvdrsSetting.Create();
			setting.SettingId = TargetSettings[i].Id;
			setting.SettingType = 0u;
			setting.Current.DwordValue = num.Value;
			Check(setSettingDel(drsSession.Handle, profile2, ref setting), "SetSetting");
		}
		Check(Fn<SaveSettingsDel>(4240211476u)(drsSession.Handle), "SaveSettings");
		return Loc.T("pcdiag.nvidia.reverted");
	}
}
