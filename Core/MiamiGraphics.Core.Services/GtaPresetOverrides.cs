using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public static class GtaPresetOverrides
{
	public enum Kind
	{
		Int,
		Float,
		Bool
	}

	public sealed record Rule(Kind Kind, double Min = 0.0, double Max = 0.0, int[]? Allowed = null)
	{
		public string Describe()
		{
			Kind kind = Kind;
			if (kind == Kind.Bool)
			{
				return "true/false";
			}
			if (Allowed == null)
			{
				if (kind == Kind.Int)
				{
					return Min.ToString(CultureInfo.InvariantCulture) + "…" + Max.ToString(CultureInfo.InvariantCulture);
				}
				return Min.ToString("0.0#", CultureInfo.InvariantCulture) + "…" + Max.ToString("0.0#", CultureInfo.InvariantCulture);
			}
			return string.Join(", ", Allowed);
		}
	}

	public sealed record Result(string? Error, int Changed, IReadOnlyList<string> Log, IReadOnlyList<KeyValuePair<string, string>>? VideoEdits = null)
	{
		public bool Ok => Error == null;
	}

	private static readonly Rule B = new Rule(Kind.Bool);

	public static readonly IReadOnlyDictionary<string, Rule> Rules = new Dictionary<string, Rule>(StringComparer.Ordinal)
	{
		["TextureQuality"] = I(0, 2),
		["Texture_Quality"] = I(0, 2),
		["ShaderQuality"] = I(0, 2),
		["Shader_Quality"] = I(0, 2),
		["WaterQuality"] = I(-1, 2),
		["Water_Quality"] = I(-1, 2),
		["ParticleQuality"] = I(-1, 2),
		["Particles_Quality"] = I(-1, 2),
		["ShadowQuality"] = I(0, 3),
		["Shadow_Quality"] = I(0, 3),
		["ReflectionQuality"] = I(0, 3),
		["Reflection_Quality"] = I(0, 3),
		["GrassQuality"] = I(0, 3),
		["Grass_Quality"] = I(0, 3),
		["PostFX"] = I(0, 3),
		["FXAA_Enabled"] = B,
		["TXAA_Enabled"] = B,
		["MSAA"] = Set(0, 2, 4, 8),
		["ReflectionMSAA"] = Set(0, 2, 4, 8),
		["AnisotropicFiltering"] = Set(0, 2, 4, 8, 16),
		["Tessellation"] = I(0, 3),
		["SSAO"] = I(0, 2),
		["Shadow_SoftShadows"] = I(0, 5),
		["Shadow_LongShadows"] = B,
		["Shadow_ParticleShadows"] = B,
		["UltraShadows_Enabled"] = B,
		["Shadow_Distance"] = F(0.0, 1.0),
		["Shadow_SplitZStart"] = F(0.0, 1.0),
		["Shadow_SplitZEnd"] = F(0.0, 1.0),
		["Reflection_MipBlur"] = B,
		["Lighting_FogVolumes"] = B,
		["DoF"] = B,
		["MotionBlurStrength"] = F(0.0, 1.0),
		["Shader_SSA"] = B,
		["Shadow_aircraftExpWeight"] = F(0.9, 1.0),
		["Shadow_DisableScreenSizeCheck"] = B,
		["DX_Version"] = I(0, 2),
		["SamplingMode"] = I(0, 8),
		["CityDensity"] = F(0.0, 1.0),
		["PedVarietyMultiplier"] = F(0.0, 1.0),
		["VehicleVarietyMultiplier"] = F(0.0, 1.0),
		["LodScale"] = F(0.0, 1.0),
		["MaxLodScale"] = F(0.0, 1.0),
		["PedLodBias"] = F(0.0, 1.0),
		["VehicleLodBias"] = F(-0.5, 1.0),
		["HdStreamingInFlight"] = B
	};

	public static readonly IReadOnlyDictionary<string, Rule> VideoRules = new Dictionary<string, Rule>(StringComparer.Ordinal)
	{
		["ScreenWidth"] = I(640, 15360),
		["ScreenHeight"] = I(480, 8640),
		["RefreshRate"] = I(24, 1000),
		["AspectRatio"] = I(0, 10),
		["Windowed"] = I(0, 2),
		["VSync"] = Set(0, 1, 2),
		["PauseOnFocusLoss"] = B,
		["Stereo"] = Set(0, 1),
		["Convergence"] = F(0.0, 1.0),
		["Separation"] = F(0.0, 1.0)
	};

	public static readonly IReadOnlyDictionary<string, Rule> AudioRules = new Dictionary<string, Rule>(StringComparer.Ordinal) { ["Audio3d"] = B };

	private static Rule I(int min, int max)
	{
		return new Rule(Kind.Int, min, max);
	}

	private static Rule Set(params int[] allowed)
	{
		return new Rule(Kind.Int, 0.0, 0.0, allowed);
	}

	private static Rule F(double min, double max)
	{
		return new Rule(Kind.Float, min, max);
	}

	public static Result Apply(XDocument presetDoc, IReadOnlyDictionary<string, string>? overrides)
	{
		XElement xElement = presetDoc.Root?.Element("graphics");
		List<(XElement[], string, string)> list = new List<(XElement[], string, string)>();
		List<KeyValuePair<string, string>> list2 = new List<KeyValuePair<string, string>>();
		List<string> list3 = new List<string>();
		foreach (var (text3, text4) in overrides ?? new Dictionary<string, string>())
		{
			string text5 = (text4 ?? "").Trim();
			if (!string.IsNullOrEmpty(text3) && VideoRules.TryGetValue(text3, out Rule value))
			{
				string text6 = Validate(value, text5, "");
				if (text6 == null)
				{
					return Fail(Loc.T("error.gtaSettings.overrideValueOutOfRange", ("key", text3), ("value", (text5.Length == 0) ? "\"\"" : text5), ("allowed", value.Describe())));
				}
				list2.Add(new KeyValuePair<string, string>(text3, text6));
				list3.Add(text3 + "→" + text6);
				continue;
			}
			XElement xElement2 = xElement;
			Rule value2 = null;
			if (!string.IsNullOrEmpty(text3) && !Rules.TryGetValue(text3, out value2) && AudioRules.TryGetValue(text3, out value2))
			{
				xElement2 = presetDoc.Root?.Element("audio");
			}
			if (string.IsNullOrEmpty(text3) || (object)value2 == null)
			{
				return Fail(Loc.T("error.gtaSettings.overrideKeyNotEditable", ("key", text3 ?? "")));
			}
			XElement[] array = xElement2?.Elements(text3).ToArray() ?? Array.Empty<XElement>();
			if (array.Length == 0)
			{
				return Fail(Loc.T("error.gtaSettings.overrideKeyNotInPreset", ("key", text3)));
			}
			string text7 = array[0].Attribute("value")?.Value ?? "";
			if (!SameValue(text7, text5))
			{
				string text8 = Validate(value2, text5, text7);
				if (text8 == null)
				{
					return Fail(Loc.T("error.gtaSettings.overrideValueOutOfRange", ("key", text3), ("value", (text5.Length == 0) ? "\"\"" : text5), ("allowed", value2.Describe())));
				}
				list.Add((array, text8, $"{text3} {text7}→{text8}"));
			}
		}
		foreach (var item3 in list)
		{
			XElement[] item = item3.Item1;
			string item2 = item3.Item2;
			XElement[] array2 = item;
			for (int i = 0; i < array2.Length; i++)
			{
				array2[i].SetAttributeValue("value", item2);
			}
		}
		ApplyVideoEdits(presetDoc.Root, list2);
		List<string> log = list.Select(((XElement[] Els, string Value, string Log) p) => p.Log).Concat(list3).ToList();
		return new Result(null, list.Count + list2.Count, log, list2);
		static Result Fail(string error)
		{
			return new Result(error, 0, Array.Empty<string>());
		}
	}

	internal static void ApplyVideoEdits(XElement? root, IReadOnlyList<KeyValuePair<string, string>>? edits)
	{
		if (root == null || edits == null || edits.Count == 0)
		{
			return;
		}
		XElement xElement = root.Element("video");
		if (xElement == null)
		{
			xElement = new XElement("video");
			root.Add(xElement);
		}
		foreach (var (text3, text4) in edits)
		{
			XElement xElement2 = xElement.Element(text3);
			if (xElement2 == null)
			{
				xElement2 = new XElement(text3);
				xElement.Add(xElement2);
			}
			string value = text4;
			if ((text4 == "true" || text4 == "false") ? true : false)
			{
				string text5 = xElement2.Attribute("value")?.Value?.Trim() ?? "";
				bool flag = ((text5 == "0" || text5 == "1") ? true : false);
				if (flag)
				{
					value = ((text4 == "true") ? "1" : "0");
				}
				else
				{
					value = text4;
				}
			}
			xElement2.SetAttributeValue("value", value);
		}
	}

	internal static string? Validate(Rule rule, string value, string presetValue)
	{
		switch (rule.Kind)
		{
		case Kind.Bool:
		{
			bool? flag;
			switch (value.ToLowerInvariant())
			{
			case "true":
			case "1":
				flag = true;
				break;
			case "false":
			case "0":
				flag = false;
				break;
			default:
				flag = null;
				break;
			}
			bool? flag2 = flag;
			if (!flag2.HasValue)
			{
				return null;
			}
			string text = presetValue.Trim();
			if ((!(text == "0") && !(text == "1")) || 1 == 0)
			{
				if (!flag2.Value)
				{
					return "false";
				}
				return "true";
			}
			if (!flag2.Value)
			{
				return "0";
			}
			return "1";
		}
		case Kind.Int:
		{
			if (!int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var result2))
			{
				return null;
			}
			if (rule.Allowed != null)
			{
				if (!Enumerable.Contains(rule.Allowed, result2))
				{
					return null;
				}
				return result2.ToString(CultureInfo.InvariantCulture);
			}
			if (!((double)result2 >= rule.Min) || !((double)result2 <= rule.Max))
			{
				return null;
			}
			return result2.ToString(CultureInfo.InvariantCulture);
		}
		default:
		{
			if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || !double.IsFinite(result))
			{
				return null;
			}
			if (result < rule.Min - 1E-09 || result > rule.Max + 1E-09)
			{
				return null;
			}
			return result.ToString("0.000000", CultureInfo.InvariantCulture);
		}
		}
	}

	internal static bool SameValue(string a, string b)
	{
		double? num = Num(a);
		double? num2 = Num(b);
		if (num.HasValue && num2.HasValue)
		{
			return Math.Abs(num.Value - num2.Value) < 0.0001;
		}
		return string.Equals(a.Trim(), b.Trim(), StringComparison.Ordinal);
		static double? Num(string v)
		{
			string text = v.Trim().ToLowerInvariant();
			if (text == "true")
			{
				return 1.0;
			}
			if (text == "false")
			{
				return 0.0;
			}
			if (text.Length <= 0 || !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				return null;
			}
			return result;
		}
	}
}
