using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxControls
{
	public sealed record Knob(string Key, FxKnobStatus Status, string? PassedFlag, string Engine);

	public static readonly IReadOnlyList<Knob> Knobs = new Knob[27]
	{
		new Knob("look.colour", FxKnobStatus.Game, null, "ptxu_Colour rgbaMin/rgbaMax RGB тела"),
		new Knob("look.base", FxKnobStatus.Game, null, "донор bullet_tracer | bullet_tracer_mg"),
		new Knob("look.base.extra", FxKnobStatus.Data, null, "донор bullet_tracer_railgun | bullet_tracer_jet, копии ptfx_bullet_tacer_heat и ptfx_bullet_tracer_rg"),
		new Knob("look.thickness", FxKnobStatus.Data, null, "ptxu_Size tblrScalarKFP Z, W тела"),
		new Knob("look.brightness", FxKnobStatus.Data, null, "ptxu_Colour emissiveIntensityKFP тела"),
		new Knob("look.smoke", FxKnobStatus.Data, null, "событие *_smoke слота"),
		new Knob("look.chance", FxKnobStatus.Game, null, "TracerFxChanceSP и MP"),
		new Knob("weapon.none", FxKnobStatus.Game, null, "<TracerFx />"),
		new Knob("tracers.rest", FxKnobStatus.Game, null, "вид на стволы, которых нет в словаре"),
		new Knob("look.ownHidden", FxKnobStatus.Lab, "ownHidden", "LodEvoDistanceMin/Max, sizeScalar эмиттеров"),
		new Knob("look.length", FxKnobStatus.Data, null, "tblrScalarKFP X, Y тела (опыт E1)"),
		new Knob("look.gradient", FxKnobStatus.Data, null, "ключи цвета по времени и LOD-эволюция lerp (опыт E2)"),
		new Knob("look.alpha", FxKnobStatus.Data, null, "альфа rgbaMin/rgbaMax тела и LOD-эволюции lerp"),
		new Knob("look.flicker", FxKnobStatus.Data, null, "emissiveIntensityKFP X = Y·(1-k)"),
		new Knob("kill.mode", FxKnobStatus.Game, null, "тела hud_def_desat_cold_kill и hud_def_lensdistortion_subtle"),
		new Knob("kill.desaturation", FxKnobStatus.Data, null, "postfx_desaturation = 1 - x·сила (опыт E3)"),
		new Knob("kill.lab.duration", FxKnobStatus.Lab, null, "misc.PedKillOverlay.duration"),
		new Knob("blood.mode", FxKnobStatus.Game, null, "bloodfx.dat и правила крови в ядрах"),
		new Knob("blood.tune.size", FxKnobStatus.Data, null, "копия mg_hit_*: sizeScalar излучателей и lerp-эволюций × k"),
		new Knob("blood.tune.count", FxKnobStatus.Data, null, "копия mg_hit_*: spawnRateOverTime/OverDist × k"),
		new Knob("blood.tune.life", FxKnobStatus.Data, null, "копия mg_hit_*: particleLife × k"),
		new Knob("blood.tune.spread", FxKnobStatus.Data, null, "копия mg_hit_*: speedScalar × k"),
		new Knob("blood.tune.lift", FxKnobStatus.Data, null, "копия mg_hit_*: z точки домена рождения + м / zoom"),
		new Knob("blood.tune.colour", FxKnobStatus.Data, null, "копия mg_hit_*: RGB ключей ptxu_Colour, оттенки событий в серый"),
		new Knob("blood.tune.place", FxKnobStatus.Data, null, "bloodfx.dat: FX_SYSTEM входа и выхода записей зоны"),
		new Knob("blood.tune.head", FxKnobStatus.Data, null, "bloodfx.dat: клетки HEAD на свою запись, копии mg_hit_h_*"),
		new Knob("screenHits.mode", FxKnobStatus.Data, "hits", "misc.DamageOverlay.* и .FP.* (опыт E8)")
	};

	public const string DonorThin = "bullet_tracer";

	public const string DonorMg = "bullet_tracer_mg";

	public const string DonorRail = "bullet_tracer_railgun";

	public const string DonorJet = "bullet_tracer_jet";

	public const string SourceTexture = "ptfx_bullet_tracer";

	public const string SlotTexture = "mg_tracer_tex";

	public const string HeatTexture = "ptfx_bullet_tacer_heat";

	public const string RgTexture = "ptfx_bullet_tracer_rg";

	public static bool LabEnabled()
	{
		try
		{
			return File.Exists(Path.Combine(AppDataRoot.DefaultBase, "fx_lab.flag"));
		}
		catch
		{
			return false;
		}
	}

	public static string DonorEffect(string lookBase)
	{
		return lookBase switch
		{
			"mg" => "bullet_tracer_mg", 
			"rail" => "bullet_tracer_railgun", 
			"jet" => "bullet_tracer_jet", 
			_ => "bullet_tracer", 
		};
	}

	public static IReadOnlyList<string> DonorTextures(string lookBase)
	{
		if (!(lookBase == "rail"))
		{
			if (lookBase == "jet")
			{
				return new string[2] { "ptfx_bullet_tracer", "ptfx_bullet_tacer_heat" };
			}
			return new string[1] { "ptfx_bullet_tracer" };
		}
		return new string[3] { "ptfx_bullet_tracer", "ptfx_bullet_tacer_heat", "ptfx_bullet_tracer_rg" };
	}

	public static IReadOnlyList<string> SlotSourceTextures(IEnumerable<string> lookBases)
	{
		HashSet<string> hashSet = new HashSet<string>(lookBases.SelectMany(DonorTextures), StringComparer.OrdinalIgnoreCase);
		return new string[3] { "ptfx_bullet_tracer", "ptfx_bullet_tacer_heat", "ptfx_bullet_tracer_rg" }.Where(hashSet.Contains).ToList();
	}

	public static string? SlotTextureOf(string sourceTexture)
	{
		return sourceTexture.ToLowerInvariant() switch
		{
			"ptfx_bullet_tracer" => "mg_tracer_tex", 
			"ptfx_bullet_tacer_heat" => "mg_tracer_tex_heat", 
			"ptfx_bullet_tracer_rg" => "mg_tracer_tex_rg", 
			_ => null, 
		};
	}

	public static bool IsSmoke(string particleName)
	{
		return particleName.Contains("smoke", StringComparison.OrdinalIgnoreCase);
	}

	public static void ApplyEffect(XmlNode effect, FxLook look, bool ownHiddenAllowed)
	{
		ApplyEvolvedColour(effect, look);
		FxOwnHidden ownHidden = look.OwnHidden;
		if (ownHidden == null || !ownHiddenAllowed)
		{
			SetValue(effect, "LodEvoDistanceMin", 0.0);
			SetValue(effect, "LodEvoDistanceMax", 0.05);
			return;
		}
		SetValue(effect, "LodEvoDistanceMin", ownHidden.From);
		SetValue(effect, "LodEvoDistanceMax", ownHidden.From + 3.0);
		foreach (XmlNode item in effect.SelectNodes("EventEmitters/Item"))
		{
			foreach (XmlElement item2 in item.SelectNodes("EvolutionList/EvolvedKeyframeProps/Item[Name='ptxEmitterRule:m_sizeScalarKFP']/Items/Item/Keyframes/Item/KeyframeValue"))
			{
				SetXyzw(item2, 100.0, 100.0, 100.0, 0.0);
			}
		}
	}

	private static void ApplyEvolvedColour(XmlNode effect, FxLook look)
	{
		double valueOrDefault = default;
		foreach (XmlNode item in effect.SelectNodes("EventEmitters/Item"))
		{
			bool flag = IsSmoke(item.SelectSingleNode("ParticleRule")?.InnerText ?? "");
			string text;
			if (flag)
			{
				text = ((look.Smoke.Mode == "tint") ? look.Smoke.Colour : null);
			}
			else
			{
				text = look.Colour;
			}
			object obj;
			if (!flag)
			{
				string[] gradient = look.Gradient;
				obj = ((gradient != null && gradient.Length == 3) ? gradient : null);
			}
			else
			{
				obj = null;
			}
			string[] array = (string[])obj;
			double? num = (flag ? ((double?)null) : look.Alpha);
			if (text == null && array == null && !num.HasValue)
			{
				continue;
			}
			foreach (XmlNode item2 in item.SelectNodes("EvolutionList/EvolvedKeyframeProps/Item"))
			{
				string text2 = item2.SelectSingleNode("Name")?.InnerText ?? "";
				if (text2.IndexOf("rgbaMin", StringComparison.OrdinalIgnoreCase) < 0 && text2.IndexOf("rgbaMax", StringComparison.OrdinalIgnoreCase) < 0)
				{
					continue;
				}
				bool flag2 = (item2.SelectSingleNode("BlendMode") as XmlElement)?.GetAttribute("value") == "1";
				foreach (XmlNode item3 in item2.SelectNodes("Items/Item"))
				{
					List<XmlElement> list = item3.SelectNodes("Keyframes/Item/KeyframeValue").OfType<XmlElement>().ToList();
					if (array != null)
					{
						if (flag2)
						{
							Gradient(list, array);
						}
						else
						{
							foreach (XmlElement item4 in list)
							{
								SetRgb(item4, 1.0, 1.0, 1.0);
							}
						}
					}
					else if (text != null)
					{
						var (r, g, b) = FxDoc.Rgb(text);
						foreach (XmlElement item5 in list)
						{
							if (flag2)
							{
								SetRgb(item5, r, g, b);
							}
							else
							{
								SetRgb(item5, 1.0, 1.0, 1.0);
							}
						}
					}
					int num2;
					if (num.HasValue)
					{
						valueOrDefault = num.GetValueOrDefault();
						num2 = 1;
					}
					else
					{
						num2 = 0;
					}
					if (((uint)num2 & (flag2 ? 1u : 0u)) == 0 || !(Math.Abs(valueOrDefault - 1.0) > 1E-09))
					{
						continue;
					}
					foreach (XmlElement item6 in list)
					{
						Scale(item6, valueOrDefault, x: false, y: false, z: false, w: true);
					}
				}
			}
		}
	}

	public static void ApplyEmitter(XmlNode emitter, FxLook look, bool ownHiddenAllowed)
	{
		if (look.OwnHidden == null || !ownHiddenAllowed)
		{
			return;
		}
		XmlNode xmlNode = emitter.SelectSingleNode("KeyframeProps/Item[Name='ptxEmitterRule:m_sizeScalarKFP']");
		if (xmlNode != null)
		{
			XmlElement xmlElement = xmlNode.SelectSingleNode("Keyframes") as XmlElement;
			if (xmlElement == null)
			{
				xmlElement = xmlNode.OwnerDocument.CreateElement("Keyframes");
				xmlNode.AppendChild(xmlElement);
			}
			xmlElement.RemoveAll();
			XmlDocument? ownerDocument = xmlNode.OwnerDocument;
			XmlElement xmlElement2 = ownerDocument.CreateElement("Item");
			XmlElement xmlElement3 = ownerDocument.CreateElement("KeyframeTime");
			SetXyzw(xmlElement3, 0.0, 0.0, 0.0, 0.0);
			XmlElement xmlElement4 = ownerDocument.CreateElement("KeyframeValue");
			SetXyzw(xmlElement4, 0.0, 0.0, 0.0, 100.0);
			xmlElement2.AppendChild(xmlElement3);
			xmlElement2.AppendChild(xmlElement4);
			xmlElement.AppendChild(xmlElement2);
		}
	}

	public static void ApplyBody(XmlNode particle, FxLook look, bool lab)
	{
		XmlNode xmlNode = Behaviour(particle, "Colour");
		XmlNode xmlNode2 = Behaviour(particle, "Size");
		double? alpha;
		if (xmlNode != null)
		{
			string[] gradient = look.Gradient;
			if (gradient != null && gradient.Length == 3)
			{
				Gradient(Keys(xmlNode, "RGBAMinKFP").ToList(), gradient);
				Gradient(Keys(xmlNode, "RGBAMaxKFP").ToList(), gradient);
			}
			else if (look.Colour != null)
			{
				var (r, g, b) = FxDoc.Rgb(look.Colour);
				foreach (XmlElement item in Keys(xmlNode, "RGBAMinKFP").Concat(Keys(xmlNode, "RGBAMaxKFP")))
				{
					SetRgb(item, r, g, b);
				}
			}
			alpha = look.Alpha;
			if (alpha.HasValue)
			{
				double valueOrDefault = alpha.GetValueOrDefault();
				if (Math.Abs(valueOrDefault - 1.0) > 1E-09)
				{
					foreach (XmlElement item2 in Keys(xmlNode, "RGBAMinKFP").Concat(Keys(xmlNode, "RGBAMaxKFP")))
					{
						Scale(item2, valueOrDefault, x: false, y: false, z: false, w: true);
					}
				}
			}
			if (Math.Abs(look.Brightness - 1.0) > 1E-09)
			{
				foreach (XmlElement item3 in Keys(xmlNode, "EmissiveIntensityKFP"))
				{
					Scale(item3, look.Brightness, x: true, y: true, z: false, w: false);
				}
			}
			if (Math.Abs(look.Brightness - 1.0) > 1E-09)
			{
				ScaleSuperAlpha(particle, look.Brightness);
			}
			alpha = look.Flicker;
			if (alpha.HasValue)
			{
				double valueOrDefault2 = alpha.GetValueOrDefault();
				if (valueOrDefault2 > 0.0)
				{
					foreach (XmlElement item4 in Keys(xmlNode, "EmissiveIntensityKFP"))
					{
						Flicker(item4, valueOrDefault2);
					}
				}
			}
		}
		if (xmlNode2 == null)
		{
			return;
		}
		if (Math.Abs(look.Thickness - 1.0) > 1E-09)
		{
			foreach (XmlElement item5 in Keys(xmlNode2, "TblrScalarKFP"))
			{
				Scale(item5, look.Thickness, x: false, y: false, z: true, w: true);
			}
		}
		alpha = look.Length;
		if (!alpha.HasValue)
		{
			return;
		}
		double valueOrDefault3 = alpha.GetValueOrDefault();
		if (!(Math.Abs(valueOrDefault3 - 1.0) > 1E-09))
		{
			return;
		}
		foreach (XmlElement item6 in Keys(xmlNode2, "TblrScalarKFP"))
		{
			Scale(item6, valueOrDefault3, x: true, y: true, z: false, w: false);
		}
	}

	private static void Flicker(XmlElement kv, double k)
	{
		double num = Math.Max(Get("x"), Get("y"));
		kv.SetAttribute("x", F(num * (1.0 - k)));
		kv.SetAttribute("y", F(num));
		double Get(string a)
		{
			if (!double.TryParse(kv.GetAttribute(a), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				return 0.0;
			}
			return result;
		}
	}

	private static void ScaleSuperAlpha(XmlNode particle, double k)
	{
		string value = "hash_" + JenkHash.GenHash("superalpha").ToString("X8");
		foreach (XmlNode item in particle.SelectNodes("ShaderVars/Item"))
		{
			string text = item.SelectSingleNode("Name")?.InnerText?.Trim() ?? "";
			if (!text.Equals("superalpha", StringComparison.OrdinalIgnoreCase) && !text.Equals(value, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			foreach (XmlElement item2 in item.SelectNodes("Items/Item/Unknown10"))
			{
				if (double.TryParse(item2.GetAttribute("value"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
				{
					item2.SetAttribute("value", F(Math.Min(1.0, result * k)));
				}
			}
		}
	}

	public static void ApplySmoke(XmlNode particle, FxLook look)
	{
		if (look.Smoke.Mode != "tint" || look.Smoke.Colour == null)
		{
			return;
		}
		XmlNode xmlNode = Behaviour(particle, "Colour");
		if (xmlNode == null)
		{
			return;
		}
		var (r, g, b) = FxDoc.Rgb(look.Smoke.Colour);
		foreach (XmlElement item in Keys(xmlNode, "RGBAMinKFP").Concat(Keys(xmlNode, "RGBAMaxKFP")))
		{
			SetRgb(item, r, g, b);
		}
	}

	private static void Gradient(IReadOnlyList<XmlElement> values, string[] stops)
	{
		int count = values.Count;
		if (count != 0)
		{
			List<(double, int)> list = (from x in values.Select((XmlElement v, int i) => (T: KeyTime(v), I: i))
				orderby x.T, x.I
				select x).ToList();
			for (int num = 0; num < count; num++)
			{
				int value = ((count == 1) ? 1 : ((int)Math.Floor((double)num / (double)(count - 1) * 2.0 + 0.5)));
				var (r, g, b) = FxDoc.Rgb(stops[Math.Clamp(value, 0, 2)]);
				SetRgb(values[list[num].Item2], r, g, b);
			}
		}
	}

	private static double KeyTime(XmlElement value)
	{
		if (!(value.ParentNode?.SelectSingleNode("KeyframeTime") is XmlElement xmlElement) || !double.TryParse(xmlElement.GetAttribute("x"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return 0.0;
		}
		return result;
	}

	public static XmlNode? Behaviour(XmlNode particle, string type)
	{
		return particle.SelectSingleNode("AllBehaviours/Item[Type/@value='" + type + "']");
	}

	public static IEnumerable<XmlElement> Keys(XmlNode behaviour, string kfp)
	{
		return behaviour.SelectNodes(kfp + "/Keyframes/Item/KeyframeValue").OfType<XmlElement>();
	}

	public static void SetValue(XmlNode node, string child, double v)
	{
		if (node.SelectSingleNode(child) is XmlElement xmlElement)
		{
			xmlElement.SetAttribute("value", F(v));
		}
	}

	private static void SetRgb(XmlElement kv, double r, double g, double b)
	{
		kv.SetAttribute("x", F(r));
		kv.SetAttribute("y", F(g));
		kv.SetAttribute("z", F(b));
	}

	private static void SetXyzw(XmlElement e, double x, double y, double z, double w)
	{
		e.SetAttribute("x", F(x));
		e.SetAttribute("y", F(y));
		e.SetAttribute("z", F(z));
		e.SetAttribute("w", F(w));
	}

	private static void Scale(XmlElement kv, double k, bool x, bool y, bool z, bool w)
	{
		if (x)
		{
			One("x");
		}
		if (y)
		{
			One("y");
		}
		if (z)
		{
			One("z");
		}
		if (w)
		{
			One("w");
		}
		void One(string a)
		{
			if (double.TryParse(kv.GetAttribute(a), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				kv.SetAttribute(a, F(result * k));
			}
		}
	}

	public static string F(double v)
	{
		float num = (float)v;
		if (num == 0f)
		{
			return "0";
		}
		return num.ToString("R", CultureInfo.InvariantCulture);
	}
}
