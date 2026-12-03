using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public sealed class GtaSettingsModel
{
	private const double LevelMin = -1.0;

	private const double LevelMax = 8.0;

	private const double SamplesMax = 16.0;

	private const double ScaleMin = -100.0;

	private const double ScaleMax = 100.0;

	public int ScreenWidth { get; set; } = 1920;

	public int ScreenHeight { get; set; } = 1080;

	public int RefreshRate { get; set; } = 144;

	public int AspectRatio { get; set; }

	public int Windowed { get; set; }

	public bool VSync { get; set; }

	public int TextureQuality { get; set; } = 2;

	public int ShaderQuality { get; set; } = 2;

	public int WaterQuality { get; set; } = 1;

	public int ParticleQuality { get; set; } = 1;

	public int PostFx { get; set; } = 2;

	public int ShadowQuality { get; set; } = 3;

	public bool Fxaa { get; set; }

	public bool Txaa { get; set; }

	public int Msaa { get; set; }

	public int ReflectionMsaa { get; set; }

	public double CityDensity { get; set; } = 1.0;

	public double PedVariety { get; set; } = 1.0;

	public double VehicleVariety { get; set; } = 1.0;

	public double LodScale { get; set; } = 1.0;

	public double VehicleLodBias { get; set; } = 1.0;

	public double PedLodBias { get; set; } = 1.0;

	public int GrassQuality { get; set; } = 3;

	public int ReflectionQuality { get; set; } = 3;

	public double ShadowDistance { get; set; } = 1.0;

	public double MaxLodScale { get; set; }

	public int Tessellation { get; set; } = 3;

	public int AnisotropicFiltering { get; set; } = 16;

	public int Ssao { get; set; } = 2;

	public int ShadowSoftShadows { get; set; } = 3;

	public double ShadowSplitZStart { get; set; } = 0.93;

	public double ShadowSplitZEnd { get; set; } = 0.89;

	public bool UltraShadows { get; set; }

	public bool ShadowParticles { get; set; }

	public bool ShadowLongShadows { get; set; }

	public bool ReflectionMipBlur { get; set; }

	public int DxVersion { get; set; } = 2;

	public bool Dof { get; set; }

	public bool HdStreaming { get; set; }

	public double MotionBlur { get; set; }

	public bool FogVolumes { get; set; }

	public static GtaSettingsModel Defaults()
	{
		return new GtaSettingsModel();
	}

	public static GtaSettingsModel FromXml(string xml)
	{
		GtaSettingsModel gtaSettingsModel = new GtaSettingsModel();
		if (string.IsNullOrWhiteSpace(xml))
		{
			return gtaSettingsModel;
		}
		XDocument xDocument;
		try
		{
			xDocument = GtaSettingsXml.Parse(xml);
		}
		catch
		{
			return gtaSettingsModel;
		}
		XElement root = xDocument.Root;
		if (root == null)
		{
			return gtaSettingsModel;
		}
		XElement xElement = root.Element("graphics");
		XElement xElement2 = root.Element("video");
		if (xElement2 != null)
		{
			gtaSettingsModel.ScreenWidth = ReadInt(xElement2, "ScreenWidth", gtaSettingsModel.ScreenWidth);
			gtaSettingsModel.ScreenHeight = ReadInt(xElement2, "ScreenHeight", gtaSettingsModel.ScreenHeight);
			gtaSettingsModel.RefreshRate = ReadInt(xElement2, "RefreshRate", gtaSettingsModel.RefreshRate);
			gtaSettingsModel.AspectRatio = ReadInt(xElement2, "AspectRatio", gtaSettingsModel.AspectRatio);
			gtaSettingsModel.Windowed = ReadInt(xElement2, "Windowed", gtaSettingsModel.Windowed);
			gtaSettingsModel.VSync = ReadInt(xElement2, "VSync", 0) != 0;
		}
		if (xElement == null)
		{
			return gtaSettingsModel;
		}
		gtaSettingsModel.TextureQuality = ReadInt(xElement, "TextureQuality", gtaSettingsModel.TextureQuality);
		gtaSettingsModel.ShaderQuality = ReadInt(xElement, "ShaderQuality", gtaSettingsModel.ShaderQuality);
		gtaSettingsModel.WaterQuality = ReadInt(xElement, "WaterQuality", gtaSettingsModel.WaterQuality);
		gtaSettingsModel.ParticleQuality = ReadInt(xElement, "ParticleQuality", gtaSettingsModel.ParticleQuality);
		gtaSettingsModel.PostFx = ReadInt(xElement, "PostFX", gtaSettingsModel.PostFx);
		gtaSettingsModel.ShadowQuality = ReadInt(xElement, "ShadowQuality", gtaSettingsModel.ShadowQuality);
		gtaSettingsModel.Fxaa = ReadBool(xElement, "FXAA_Enabled", gtaSettingsModel.Fxaa);
		gtaSettingsModel.Txaa = ReadBool(xElement, "TXAA_Enabled", gtaSettingsModel.Txaa);
		gtaSettingsModel.Msaa = ReadInt(xElement, "MSAA", gtaSettingsModel.Msaa);
		gtaSettingsModel.ReflectionMsaa = ReadInt(xElement, "ReflectionMSAA", gtaSettingsModel.ReflectionMsaa);
		gtaSettingsModel.CityDensity = ReadFloat(xElement, "CityDensity", gtaSettingsModel.CityDensity);
		gtaSettingsModel.PedVariety = ReadFloat(xElement, "PedVarietyMultiplier", gtaSettingsModel.PedVariety);
		gtaSettingsModel.VehicleVariety = ReadFloat(xElement, "VehicleVarietyMultiplier", gtaSettingsModel.VehicleVariety);
		gtaSettingsModel.LodScale = ReadFloat(xElement, "LodScale", gtaSettingsModel.LodScale);
		gtaSettingsModel.VehicleLodBias = ReadFloat(xElement, "VehicleLodBias", gtaSettingsModel.VehicleLodBias);
		gtaSettingsModel.PedLodBias = ReadFloat(xElement, "PedLodBias", gtaSettingsModel.PedLodBias);
		gtaSettingsModel.GrassQuality = ReadInt(xElement, "GrassQuality", gtaSettingsModel.GrassQuality);
		gtaSettingsModel.ReflectionQuality = ReadInt(xElement, "ReflectionQuality", gtaSettingsModel.ReflectionQuality);
		gtaSettingsModel.ShadowDistance = ReadFloat(xElement, "Shadow_Distance", gtaSettingsModel.ShadowDistance);
		gtaSettingsModel.MaxLodScale = ReadFloat(xElement, "MaxLodScale", gtaSettingsModel.MaxLodScale);
		gtaSettingsModel.Tessellation = ReadInt(xElement, "Tessellation", gtaSettingsModel.Tessellation);
		gtaSettingsModel.AnisotropicFiltering = ReadInt(xElement, "AnisotropicFiltering", gtaSettingsModel.AnisotropicFiltering);
		gtaSettingsModel.Ssao = ReadInt(xElement, "SSAO", gtaSettingsModel.Ssao);
		gtaSettingsModel.ShadowSoftShadows = ReadInt(xElement, "Shadow_SoftShadows", gtaSettingsModel.ShadowSoftShadows);
		gtaSettingsModel.ShadowSplitZStart = ReadFloat(xElement, "Shadow_SplitZStart", gtaSettingsModel.ShadowSplitZStart);
		gtaSettingsModel.ShadowSplitZEnd = ReadFloat(xElement, "Shadow_SplitZEnd", gtaSettingsModel.ShadowSplitZEnd);
		gtaSettingsModel.UltraShadows = ReadBool(xElement, "UltraShadows_Enabled", gtaSettingsModel.UltraShadows);
		gtaSettingsModel.ShadowParticles = ReadBool(xElement, "Shadow_ParticleShadows", gtaSettingsModel.ShadowParticles);
		gtaSettingsModel.ShadowLongShadows = ReadBool(xElement, "Shadow_LongShadows", gtaSettingsModel.ShadowLongShadows);
		gtaSettingsModel.ReflectionMipBlur = ReadBool(xElement, "Reflection_MipBlur", gtaSettingsModel.ReflectionMipBlur);
		gtaSettingsModel.DxVersion = ReadInt(xElement, "DX_Version", gtaSettingsModel.DxVersion);
		gtaSettingsModel.Dof = ReadBool(xElement, "DoF", gtaSettingsModel.Dof);
		gtaSettingsModel.HdStreaming = ReadBool(xElement, "HdStreamingInFlight", gtaSettingsModel.HdStreaming);
		gtaSettingsModel.MotionBlur = ReadFloat(xElement, "MotionBlurStrength", gtaSettingsModel.MotionBlur);
		gtaSettingsModel.FogVolumes = ReadBool(xElement, "Lighting_FogVolumes", gtaSettingsModel.FogVolumes);
		return gtaSettingsModel;
	}

	public string? Problem()
	{
		foreach (var (item, num, num2, num3) in Bounds())
		{
			if (!double.IsFinite(num) || num < num2 || num > num3)
			{
				return Loc.T("error.gtaSettings.modelValueOutOfRange", ("key", item), ("value", num.ToString(CultureInfo.InvariantCulture)), ("allowed", num2.ToString(CultureInfo.InvariantCulture) + "…" + num3.ToString(CultureInfo.InvariantCulture)));
			}
		}
		return null;
	}

	private IEnumerable<(string Key, double Value, double Min, double Max)> Bounds()
	{
		yield return (Key: "ScreenWidth", Value: ScreenWidth, Min: 320.0, Max: 16384.0);
		yield return (Key: "ScreenHeight", Value: ScreenHeight, Min: 200.0, Max: 16384.0);
		yield return (Key: "RefreshRate", Value: RefreshRate, Min: 0.0, Max: 1000.0);
		yield return (Key: "AspectRatio", Value: AspectRatio, Min: 0.0, Max: 32.0);
		yield return (Key: "Windowed", Value: Windowed, Min: 0.0, Max: 2.0);
		yield return (Key: "TextureQuality", Value: TextureQuality, Min: -1.0, Max: 8.0);
		yield return (Key: "ShaderQuality", Value: ShaderQuality, Min: -1.0, Max: 8.0);
		yield return (Key: "WaterQuality", Value: WaterQuality, Min: -1.0, Max: 8.0);
		yield return (Key: "ParticleQuality", Value: ParticleQuality, Min: -1.0, Max: 8.0);
		yield return (Key: "PostFX", Value: PostFx, Min: -1.0, Max: 8.0);
		yield return (Key: "ShadowQuality", Value: ShadowQuality, Min: -1.0, Max: 8.0);
		yield return (Key: "MSAA", Value: Msaa, Min: 0.0, Max: 16.0);
		yield return (Key: "ReflectionMSAA", Value: ReflectionMsaa, Min: 0.0, Max: 16.0);
		yield return (Key: "CityDensity", Value: CityDensity, Min: -100.0, Max: 100.0);
		yield return (Key: "PedVarietyMultiplier", Value: PedVariety, Min: -100.0, Max: 100.0);
		yield return (Key: "VehicleVarietyMultiplier", Value: VehicleVariety, Min: -100.0, Max: 100.0);
		yield return (Key: "LodScale", Value: LodScale, Min: -100.0, Max: 100.0);
		yield return (Key: "VehicleLodBias", Value: VehicleLodBias, Min: -100.0, Max: 100.0);
		yield return (Key: "PedLodBias", Value: PedLodBias, Min: -100.0, Max: 100.0);
		yield return (Key: "GrassQuality", Value: GrassQuality, Min: -1.0, Max: 8.0);
		yield return (Key: "ReflectionQuality", Value: ReflectionQuality, Min: -1.0, Max: 8.0);
		yield return (Key: "Shadow_Distance", Value: ShadowDistance, Min: -100.0, Max: 100.0);
		yield return (Key: "MaxLodScale", Value: MaxLodScale, Min: -100.0, Max: 100.0);
		yield return (Key: "Tessellation", Value: Tessellation, Min: -1.0, Max: 8.0);
		yield return (Key: "AnisotropicFiltering", Value: AnisotropicFiltering, Min: 0.0, Max: 16.0);
		yield return (Key: "SSAO", Value: Ssao, Min: -1.0, Max: 8.0);
		yield return (Key: "Shadow_SoftShadows", Value: ShadowSoftShadows, Min: -1.0, Max: 8.0);
		yield return (Key: "Shadow_SplitZStart", Value: ShadowSplitZStart, Min: -100.0, Max: 100.0);
		yield return (Key: "Shadow_SplitZEnd", Value: ShadowSplitZEnd, Min: -100.0, Max: 100.0);
		yield return (Key: "DX_Version", Value: DxVersion, Min: -1.0, Max: 8.0);
		yield return (Key: "MotionBlurStrength", Value: MotionBlur, Min: -100.0, Max: 100.0);
	}

	public void ApplyTo(XDocument doc)
	{
		XElement xElement = doc.Root ?? throw new InvalidOperationException("settings.xml has no root");
		XElement? parent = xElement.Element("graphics") ?? AddChild(xElement, "graphics");
		XElement? parent2 = xElement.Element("video") ?? AddChild(xElement, "video");
		WriteInt(parent2, "ScreenWidth", ScreenWidth);
		WriteInt(parent2, "ScreenHeight", ScreenHeight);
		WriteInt(parent2, "RefreshRate", RefreshRate);
		WriteInt(parent2, "AspectRatio", AspectRatio);
		WriteInt(parent2, "Windowed", Windowed);
		WriteInt(parent2, "VSync", VSync ? 1 : 0);
		WriteInt(parent, "TextureQuality", TextureQuality);
		WriteInt(parent, "ShaderQuality", ShaderQuality);
		WriteInt(parent, "WaterQuality", WaterQuality);
		WriteInt(parent, "ParticleQuality", ParticleQuality);
		WriteInt(parent, "PostFX", PostFx);
		WriteInt(parent, "ShadowQuality", ShadowQuality);
		WriteBool(parent, "FXAA_Enabled", Fxaa);
		WriteBool(parent, "TXAA_Enabled", Txaa);
		WriteInt(parent, "MSAA", Msaa);
		WriteInt(parent, "ReflectionMSAA", ReflectionMsaa);
		WriteFloat(parent, "CityDensity", CityDensity);
		WriteFloat(parent, "PedVarietyMultiplier", PedVariety);
		WriteFloat(parent, "VehicleVarietyMultiplier", VehicleVariety);
		WriteFloat(parent, "LodScale", LodScale);
		WriteFloat(parent, "VehicleLodBias", VehicleLodBias);
		WriteFloat(parent, "PedLodBias", PedLodBias);
		WriteInt(parent, "GrassQuality", GrassQuality);
		WriteInt(parent, "ReflectionQuality", ReflectionQuality);
		WriteFloat(parent, "Shadow_Distance", ShadowDistance);
		WriteFloat(parent, "MaxLodScale", MaxLodScale);
		WriteInt(parent, "Tessellation", Tessellation);
		WriteInt(parent, "AnisotropicFiltering", AnisotropicFiltering);
		WriteInt(parent, "SSAO", Ssao);
		WriteInt(parent, "Shadow_SoftShadows", ShadowSoftShadows);
		WriteFloat(parent, "Shadow_SplitZStart", ShadowSplitZStart);
		WriteFloat(parent, "Shadow_SplitZEnd", ShadowSplitZEnd);
		WriteBool(parent, "UltraShadows_Enabled", UltraShadows);
		WriteBool(parent, "Shadow_ParticleShadows", ShadowParticles);
		WriteBool(parent, "Shadow_LongShadows", ShadowLongShadows);
		WriteBool(parent, "Reflection_MipBlur", ReflectionMipBlur);
		WriteInt(parent, "DX_Version", DxVersion);
		WriteBool(parent, "DoF", Dof);
		WriteBool(parent, "HdStreamingInFlight", HdStreaming);
		WriteFloat(parent, "MotionBlurStrength", MotionBlur);
		WriteBool(parent, "Lighting_FogVolumes", FogVolumes);
	}

	public string ToXml()
	{
		XDocument xDocument = new XDocument(new XDeclaration("1.0", "utf-8", null), new XElement("Settings", new XElement("graphics"), new XElement("video")));
		ApplyTo(xDocument);
		return xDocument.ToString();
	}

	private static int ReadInt(XElement parent, string name, int fallback)
	{
		string text = parent.Element(name)?.Attribute("value")?.Value;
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

	private static double ReadFloat(XElement parent, string name, double fallback)
	{
		string text = parent.Element(name)?.Attribute("value")?.Value;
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

	private static bool ReadBool(XElement parent, string name, bool fallback)
	{
		string text = parent.Element(name)?.Attribute("value")?.Value;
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

	private static void WriteInt(XElement parent, string name, int value)
	{
		SetValueAttr(parent, name, value.ToString(CultureInfo.InvariantCulture));
	}

	private static void WriteFloat(XElement parent, string name, double value)
	{
		SetValueAttr(parent, name, value.ToString("0.000000", CultureInfo.InvariantCulture));
	}

	private static void WriteBool(XElement parent, string name, bool value)
	{
		SetValueAttr(parent, name, value ? "true" : "false");
	}

	private static void SetValueAttr(XElement parent, string name, string value)
	{
		XElement xElement = parent.Element(name);
		if (xElement == null)
		{
			xElement = new XElement(name);
			parent.Add(xElement);
		}
		XAttribute xAttribute = xElement.Attribute("value");
		if (xAttribute == null)
		{
			xElement.SetAttributeValue("value", value);
		}
		else
		{
			xAttribute.Value = value;
		}
	}

	private static XElement AddChild(XElement parent, string name)
	{
		XElement xElement = new XElement(name);
		parent.Add(xElement);
		return xElement;
	}
}
