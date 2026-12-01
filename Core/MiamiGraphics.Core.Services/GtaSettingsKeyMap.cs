using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public static class GtaSettingsKeyMap
{
	private sealed record Accessor(Func<GtaSettingsModel, string> Read, Func<GtaSettingsModel, string, bool> TryWrite);

	private static readonly Dictionary<string, Accessor> Map = new Dictionary<string, Accessor>(StringComparer.OrdinalIgnoreCase)
	{
		["TextureQuality"] = Int((GtaSettingsModel m) => m.TextureQuality, (GtaSettingsModel m, int v) =>
		{
			m.TextureQuality = v;
		}),
		["ShaderQuality"] = Int((GtaSettingsModel m) => m.ShaderQuality, (GtaSettingsModel m, int v) =>
		{
			m.ShaderQuality = v;
		}),
		["WaterQuality"] = Int((GtaSettingsModel m) => m.WaterQuality, (GtaSettingsModel m, int v) =>
		{
			m.WaterQuality = v;
		}),
		["ParticleQuality"] = Int((GtaSettingsModel m) => m.ParticleQuality, (GtaSettingsModel m, int v) =>
		{
			m.ParticleQuality = v;
		}),
		["PostFX"] = Int((GtaSettingsModel m) => m.PostFx, (GtaSettingsModel m, int v) =>
		{
			m.PostFx = v;
		}),
		["ShadowQuality"] = Int((GtaSettingsModel m) => m.ShadowQuality, (GtaSettingsModel m, int v) =>
		{
			m.ShadowQuality = v;
		}),
		["FXAA_Enabled"] = Bln((GtaSettingsModel m) => m.Fxaa, (GtaSettingsModel m, bool v) =>
		{
			m.Fxaa = v;
		}),
		["TXAA_Enabled"] = Bln((GtaSettingsModel m) => m.Txaa, (GtaSettingsModel m, bool v) =>
		{
			m.Txaa = v;
		}),
		["MSAA"] = Int((GtaSettingsModel m) => m.Msaa, (GtaSettingsModel m, int v) =>
		{
			m.Msaa = v;
		}),
		["ReflectionMSAA"] = Int((GtaSettingsModel m) => m.ReflectionMsaa, (GtaSettingsModel m, int v) =>
		{
			m.ReflectionMsaa = v;
		}),
		["CityDensity"] = Flt((GtaSettingsModel m) => m.CityDensity, (GtaSettingsModel m, double v) =>
		{
			m.CityDensity = v;
		}),
		["PedVarietyMultiplier"] = Flt((GtaSettingsModel m) => m.PedVariety, (GtaSettingsModel m, double v) =>
		{
			m.PedVariety = v;
		}),
		["VehicleVarietyMultiplier"] = Flt((GtaSettingsModel m) => m.VehicleVariety, (GtaSettingsModel m, double v) =>
		{
			m.VehicleVariety = v;
		}),
		["LodScale"] = Flt((GtaSettingsModel m) => m.LodScale, (GtaSettingsModel m, double v) =>
		{
			m.LodScale = v;
		}),
		["MaxLodScale"] = Flt((GtaSettingsModel m) => m.MaxLodScale, (GtaSettingsModel m, double v) =>
		{
			m.MaxLodScale = v;
		}),
		["VehicleLodBias"] = Flt((GtaSettingsModel m) => m.VehicleLodBias, (GtaSettingsModel m, double v) =>
		{
			m.VehicleLodBias = v;
		}),
		["PedLodBias"] = Flt((GtaSettingsModel m) => m.PedLodBias, (GtaSettingsModel m, double v) =>
		{
			m.PedLodBias = v;
		}),
		["GrassQuality"] = Int((GtaSettingsModel m) => m.GrassQuality, (GtaSettingsModel m, int v) =>
		{
			m.GrassQuality = v;
		}),
		["ReflectionQuality"] = Int((GtaSettingsModel m) => m.ReflectionQuality, (GtaSettingsModel m, int v) =>
		{
			m.ReflectionQuality = v;
		}),
		["Shadow_Distance"] = Flt((GtaSettingsModel m) => m.ShadowDistance, (GtaSettingsModel m, double v) =>
		{
			m.ShadowDistance = v;
		}),
		["Shadow_SoftShadows"] = Int((GtaSettingsModel m) => m.ShadowSoftShadows, (GtaSettingsModel m, int v) =>
		{
			m.ShadowSoftShadows = v;
		}),
		["Shadow_SplitZStart"] = Flt((GtaSettingsModel m) => m.ShadowSplitZStart, (GtaSettingsModel m, double v) =>
		{
			m.ShadowSplitZStart = v;
		}),
		["Shadow_SplitZEnd"] = Flt((GtaSettingsModel m) => m.ShadowSplitZEnd, (GtaSettingsModel m, double v) =>
		{
			m.ShadowSplitZEnd = v;
		}),
		["Shadow_ParticleShadows"] = Bln((GtaSettingsModel m) => m.ShadowParticles, (GtaSettingsModel m, bool v) =>
		{
			m.ShadowParticles = v;
		}),
		["Shadow_LongShadows"] = Bln((GtaSettingsModel m) => m.ShadowLongShadows, (GtaSettingsModel m, bool v) =>
		{
			m.ShadowLongShadows = v;
		}),
		["UltraShadows_Enabled"] = Bln((GtaSettingsModel m) => m.UltraShadows, (GtaSettingsModel m, bool v) =>
		{
			m.UltraShadows = v;
		}),
		["Tessellation"] = Int((GtaSettingsModel m) => m.Tessellation, (GtaSettingsModel m, int v) =>
		{
			m.Tessellation = v;
		}),
		["AnisotropicFiltering"] = Int((GtaSettingsModel m) => m.AnisotropicFiltering, (GtaSettingsModel m, int v) =>
		{
			m.AnisotropicFiltering = v;
		}),
		["SSAO"] = Int((GtaSettingsModel m) => m.Ssao, (GtaSettingsModel m, int v) =>
		{
			m.Ssao = v;
		}),
		["Reflection_MipBlur"] = Bln((GtaSettingsModel m) => m.ReflectionMipBlur, (GtaSettingsModel m, bool v) =>
		{
			m.ReflectionMipBlur = v;
		}),
		["DX_Version"] = Int((GtaSettingsModel m) => m.DxVersion, (GtaSettingsModel m, int v) =>
		{
			m.DxVersion = v;
		}),
		["DoF"] = Bln((GtaSettingsModel m) => m.Dof, (GtaSettingsModel m, bool v) =>
		{
			m.Dof = v;
		}),
		["HdStreamingInFlight"] = Bln((GtaSettingsModel m) => m.HdStreaming, (GtaSettingsModel m, bool v) =>
		{
			m.HdStreaming = v;
		}),
		["MotionBlurStrength"] = Flt((GtaSettingsModel m) => m.MotionBlur, (GtaSettingsModel m, double v) =>
		{
			m.MotionBlur = v;
		}),
		["Lighting_FogVolumes"] = Bln((GtaSettingsModel m) => m.FogVolumes, (GtaSettingsModel m, bool v) =>
		{
			m.FogVolumes = v;
		})
	};

	public static IReadOnlyCollection<string> KnownKeys { get; } = Map.Keys.OrderBy((string k) => k, StringComparer.OrdinalIgnoreCase).ToArray();

	private static Accessor Int(Func<GtaSettingsModel, int> get, Action<GtaSettingsModel, int> set)
	{
		return new Accessor((GtaSettingsModel m) => get(m).ToString(CultureInfo.InvariantCulture), (GtaSettingsModel m, string raw) =>
		{
			if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
			{
				return false;
			}
			set(m, result);
			return true;
		});
	}

	private static Accessor Flt(Func<GtaSettingsModel, double> get, Action<GtaSettingsModel, double> set)
	{
		return new Accessor((GtaSettingsModel m) => get(m).ToString("0.000000", CultureInfo.InvariantCulture), (GtaSettingsModel m, string raw) =>
		{
			if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				return false;
			}
			set(m, result);
			return true;
		});
	}

	private static Accessor Bln(Func<GtaSettingsModel, bool> get, Action<GtaSettingsModel, bool> set)
	{
		return new Accessor((GtaSettingsModel m) => (!get(m)) ? "false" : "true", (GtaSettingsModel m, string raw) =>
		{
			if (bool.TryParse(raw, out var result))
			{
				set(m, result);
				return true;
			}
			if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2))
			{
				set(m, result2 != 0);
				return true;
			}
			return false;
		});
	}

	public static bool IsKnown(string key)
	{
		return Map.ContainsKey(key);
	}

	public static string? Read(GtaSettingsModel model, string key)
	{
		if (!Map.TryGetValue(key, out Accessor value))
		{
			return null;
		}
		return value.Read(model);
	}

	public static bool TryWrite(GtaSettingsModel model, string key, string value, out string? error)
	{
		if (!Map.TryGetValue(key, out Accessor value2))
		{
			error = Loc.T("error.gtaSettings.keyUnsupported", ("key", key));
			return false;
		}
		if (!value2.TryWrite(model, value))
		{
			error = Loc.T("error.gtaSettings.valueInvalidForKey", ("value", value), ("key", key));
			return false;
		}
		error = null;
		return true;
	}
}
