using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;

namespace MiamiGraphics.Core.Services;

public sealed class GtaSettingsAnalyzer
{
	public sealed record Result(int GainPercent, string CpuBias, IReadOnlyList<SettingContribution> Contributions);

	public sealed record SettingContribution(string Key, double GainPercent, SettingCategory Category);

	public enum SettingCategory
	{
		Cpu,
		GpuShadow,
		GpuOther,
		Display
	}

	private enum ValueKind
	{
		Int,
		Float,
		Bool
	}

	private sealed record Weight(string Key, string Section, ValueKind Kind, double Points, double DefaultValue, double MinValue, SettingCategory Category);

	public const int MaxGainPercent = 43;

	private const double ResolutionMaxWeight = 6.0;

	private const double BaselinePixels = 2073600.0;

	private static readonly Weight[] WeightTable = new Weight[34]
	{
		new Weight("CityDensity", "graphics", ValueKind.Float, 12.0, 1.0, 0.0, SettingCategory.Cpu),
		new Weight("LodScale", "graphics", ValueKind.Float, 7.0, 1.0, 0.0, SettingCategory.Cpu),
		new Weight("PedVarietyMultiplier", "graphics", ValueKind.Float, 6.0, 1.0, 0.0, SettingCategory.Cpu),
		new Weight("VehicleVarietyMultiplier", "graphics", ValueKind.Float, 5.0, 1.0, 0.0, SettingCategory.Cpu),
		new Weight("VehicleLodBias", "graphics", ValueKind.Float, 4.0, 1.0, -0.5, SettingCategory.Cpu),
		new Weight("PedLodBias", "graphics", ValueKind.Float, 3.0, 1.0, 0.0, SettingCategory.Cpu),
		new Weight("Shadow_Distance", "graphics", ValueKind.Float, 2.0, 1.0, 0.0, SettingCategory.Cpu),
		new Weight("ShadowQuality", "graphics", ValueKind.Int, 6.0, 3.0, 0.0, SettingCategory.GpuShadow),
		new Weight("Shadow_SoftShadows", "graphics", ValueKind.Int, 1.5, 4.0, 0.0, SettingCategory.GpuShadow),
		new Weight("Shadow_SplitZStart", "graphics", ValueKind.Float, 0.5, 0.93, 0.0, SettingCategory.GpuShadow),
		new Weight("Shadow_SplitZEnd", "graphics", ValueKind.Float, 0.5, 0.89, 0.0, SettingCategory.GpuShadow),
		new Weight("UltraShadows_Enabled", "graphics", ValueKind.Bool, 1.0, 1.0, 0.0, SettingCategory.GpuShadow),
		new Weight("Shadow_ParticleShadows", "graphics", ValueKind.Bool, 0.5, 1.0, 0.0, SettingCategory.GpuShadow),
		new Weight("Shadow_LongShadows", "graphics", ValueKind.Bool, 0.3, 1.0, 0.0, SettingCategory.GpuShadow),
		new Weight("MSAA", "graphics", ValueKind.Int, 3.0, 8.0, 0.0, SettingCategory.GpuOther),
		new Weight("ReflectionQuality", "graphics", ValueKind.Int, 3.0, 3.0, 0.0, SettingCategory.GpuOther),
		new Weight("SSAO", "graphics", ValueKind.Int, 2.0, 2.0, 0.0, SettingCategory.GpuOther),
		new Weight("Tessellation", "graphics", ValueKind.Int, 1.5, 3.0, 0.0, SettingCategory.GpuOther),
		new Weight("GrassQuality", "graphics", ValueKind.Int, 1.5, 3.0, 0.0, SettingCategory.GpuOther),
		new Weight("PostFX", "graphics", ValueKind.Int, 1.5, 3.0, 0.0, SettingCategory.GpuOther),
		new Weight("ParticleQuality", "graphics", ValueKind.Int, 1.0, 2.0, -1.0, SettingCategory.GpuOther),
		new Weight("ShaderQuality", "graphics", ValueKind.Int, 1.0, 2.0, 0.0, SettingCategory.GpuOther),
		new Weight("ReflectionMSAA", "graphics", ValueKind.Int, 1.0, 8.0, 0.0, SettingCategory.GpuOther),
		new Weight("WaterQuality", "graphics", ValueKind.Int, 0.5, 2.0, -1.0, SettingCategory.GpuOther),
		new Weight("TextureQuality", "graphics", ValueKind.Int, 0.5, 2.0, 0.0, SettingCategory.GpuOther),
		new Weight("AnisotropicFiltering", "graphics", ValueKind.Int, 0.5, 16.0, 0.0, SettingCategory.GpuOther),
		new Weight("FXAA_Enabled", "graphics", ValueKind.Bool, 0.3, 1.0, 0.0, SettingCategory.GpuOther),
		new Weight("TXAA_Enabled", "graphics", ValueKind.Bool, 0.5, 1.0, 0.0, SettingCategory.GpuOther),
		new Weight("MotionBlurStrength", "graphics", ValueKind.Float, 0.5, 1.0, 0.0, SettingCategory.GpuOther),
		new Weight("DoF", "graphics", ValueKind.Bool, 0.3, 1.0, 0.0, SettingCategory.GpuOther),
		new Weight("Lighting_FogVolumes", "graphics", ValueKind.Bool, 0.3, 1.0, 0.0, SettingCategory.GpuOther),
		new Weight("Reflection_MipBlur", "graphics", ValueKind.Bool, 0.3, 1.0, 0.0, SettingCategory.GpuOther),
		new Weight("HdStreamingInFlight", "graphics", ValueKind.Bool, 0.5, 1.0, 0.0, SettingCategory.GpuOther),
		new Weight("DX_Version", "graphics", ValueKind.Int, 0.5, 2.0, 0.0, SettingCategory.Display)
	};

	public Result Analyze(GtaSettingsModel model)
	{
		return Analyze(model.ToXml());
	}

	public Result Analyze(string xml)
	{
		if (string.IsNullOrWhiteSpace(xml))
		{
			throw new ArgumentException("XML is empty", "xml");
		}
		XElement xElement = GtaSettingsXml.Parse(xml).Root ?? throw new InvalidOperationException("Settings XML has no root");
		XElement xElement2 = xElement.Element("graphics");
		XElement xElement3 = xElement.Element("video");
		List<SettingContribution> list = new List<SettingContribution>(WeightTable.Length);
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		Weight[] weightTable = WeightTable;
		foreach (Weight weight in weightTable)
		{
			string section = weight.Section;
			XElement xElement4;
			if (section == "graphics")
			{
				xElement4 = xElement2;
			}
			else
			{
				xElement4 = ((!(section == "video")) ? xElement : xElement3);
			}
			XElement xElement5 = xElement4;
			if (xElement5 == null)
			{
				continue;
			}
			XElement xElement6 = xElement5.Element(weight.Key);
			if (xElement6 == null)
			{
				continue;
			}
			double num4 = NormalisedDelta(weight.Kind switch
			{
				ValueKind.Float => ReadFloatAttr(xElement6, weight.DefaultValue), 
				ValueKind.Int => ReadIntAttr(xElement6, (int)weight.DefaultValue), 
				ValueKind.Bool => ReadBoolAttr(xElement6, weight.DefaultValue > 0.5) ? 1.0 : 0.0, 
				_ => weight.DefaultValue, 
			}, weight.DefaultValue, weight.MinValue, weight.Kind);
			if (!(num4 <= 0.0))
			{
				double num5 = weight.Points * num4;
				num += num5;
				if (weight.Category == SettingCategory.Cpu)
				{
					num2 += num5;
				}
				else if (weight.Category != SettingCategory.Display)
				{
					num3 += num5;
				}
				list.Add(new SettingContribution(weight.Key, Math.Round(num5, 2), weight.Category));
			}
		}
		double num6 = ResolutionGain(xElement3);
		if (num6 > 0.0)
		{
			num += num6;
			list.Add(new SettingContribution("Resolution", Math.Round(num6, 2), SettingCategory.Display));
		}
		double num7 = VsyncGain(xElement3);
		if (num7 > 0.0)
		{
			num += num7;
			list.Add(new SettingContribution("VSync", Math.Round(num7, 2), SettingCategory.Display));
		}
		double value = Math.Min(43.0, num);
		return new Result(CpuBias: ResolveBias(num2, num3), GainPercent: (int)Math.Round(value, MidpointRounding.AwayFromZero), Contributions: list);
	}

	private static string ResolveBias(double cpuGain, double gpuGain)
	{
		double num = cpuGain + gpuGain;
		if (num < 1.0)
		{
			return "balanced";
		}
		double num2 = cpuGain / num;
		if (num2 >= 0.6)
		{
			return "cpu";
		}
		if (num2 <= 0.3)
		{
			return "gpu";
		}
		return "balanced";
	}

	private static double ResolutionGain(XElement? video)
	{
		if (video == null)
		{
			return 0.0;
		}
		int num = ReadIntAttr(video.Element("ScreenWidth"), 1920);
		int num2 = ReadIntAttr(video.Element("ScreenHeight"), 1080);
		if (num <= 0 || num2 <= 0)
		{
			return 0.0;
		}
		double num3 = (double)num * (double)num2;
		if (num3 >= 2073600.0)
		{
			return 0.0;
		}
		double val = 1.0 - num3 / 2073600.0;
		double num4 = Math.Min(0.55, val);
		return 6.0 * (num4 / 0.55);
	}

	private static double VsyncGain(XElement? video)
	{
		if (video == null)
		{
			return 0.0;
		}
		if (ReadIntAttr(video.Element("VSync"), 1) != 0)
		{
			return 0.0;
		}
		return 3.0;
	}

	private static double ReadFloatAttr(XElement? el, double fallback)
	{
		if (el == null)
		{
			return fallback;
		}
		string text = el.Attribute("value")?.Value;
		if (text == null)
		{
			return fallback;
		}
		if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return fallback;
		}
		return result;
	}

	private static int ReadIntAttr(XElement? el, int fallback)
	{
		if (el == null)
		{
			return fallback;
		}
		string text = el.Attribute("value")?.Value;
		if (text == null)
		{
			return fallback;
		}
		if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return fallback;
		}
		return result;
	}

	private static bool ReadBoolAttr(XElement? el, bool fallback)
	{
		if (el == null)
		{
			return fallback;
		}
		string text = el.Attribute("value")?.Value;
		if (text == null)
		{
			return fallback;
		}
		if (bool.TryParse(text, out var result))
		{
			return result;
		}
		if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2))
		{
			return result2 != 0;
		}
		return fallback;
	}

	private static double NormalisedDelta(double current, double def, double min, ValueKind kind)
	{
		if (kind == ValueKind.Bool)
		{
			if (!(Math.Abs(current - def) > 0.5))
			{
				return 0.0;
			}
			return 1.0;
		}
		if (Math.Abs(def - min) < 1E-09)
		{
			return 0.0;
		}
		double num = (def - current) / (def - min);
		if (num <= 0.0)
		{
			return 0.0;
		}
		return Math.Min(1.0, num);
	}
}
