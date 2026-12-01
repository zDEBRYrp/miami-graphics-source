using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.TracerPreview;

public sealed class TracerEffectExport
{
	private readonly Dictionary<string, ParticleEffectRule> _effects;

	private readonly Dictionary<string, ParticleEmitterRule> _emitters;

	private readonly Dictionary<string, ParticleRule> _particles;

	private readonly Dictionary<string, Texture> _textures;

	private readonly Dictionary<string, XElement> _xml = new Dictionary<string, XElement>(StringComparer.Ordinal);

	public HashSet<string> EffectNames { get; }

	public YptFile Ypt { get; }

	public TracerEffectExport(byte[] coreYpt)
	{
		YptFile yptFile = new YptFile();
		yptFile.Load(coreYpt);
		if (yptFile.PtfxList == null)
		{
			string errorMessage = yptFile.ErrorMessage;
			throw new InvalidOperationException("core.ypt не разобрался" + ((errorMessage != null) ? (": " + errorMessage.Split('\n')[0]) : ""));
		}
		Ypt = yptFile;
		ParticleEffectsList ptfxList = yptFile.PtfxList;
		_effects = ByName(ptfxList.EffectRuleDictionary?.EffectRules?.data_items, (ParticleEffectRule r) => r.Name?.Value);
		_emitters = ByName(ptfxList.EmitterRuleDictionary?.EmitterRules?.data_items, (ParticleEmitterRule r) => r.Name?.Value);
		_particles = ByName(ptfxList.ParticleRuleDictionary?.ParticleRules?.data_items, (ParticleRule r) => r.Name?.Value);
		_textures = new Dictionary<string, Texture>(StringComparer.Ordinal);
		Texture[] array = ptfxList.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();
		foreach (Texture texture in array)
		{
			if (texture != null)
			{
				_textures[(texture.Name ?? "").ToLowerInvariant()] = texture;
			}
		}
		EffectNames = new HashSet<string>(_effects.Keys.Where((string k) => k.Length > 0), StringComparer.Ordinal);
	}

	private static Dictionary<string, T> ByName<T>(T[]? items, Func<T, string?> name) where T : class
	{
		Dictionary<string, T> dictionary = new Dictionary<string, T>(StringComparer.Ordinal);
		if (items == null)
		{
			return dictionary;
		}
		List<T> list = items.Where((T x) => x != null).ToList();
		list.Sort((T a, T b) => name(a)?.CompareTo(name(b)) ?? ((name(b) != null) ? 1 : 0));
		foreach (T item in list)
		{
			dictionary[name(item) ?? ""] = item;
		}
		return dictionary;
	}

	public Texture? TextureByName(string lowerName)
	{
		if (!_textures.TryGetValue(lowerName, out Texture value))
		{
			return null;
		}
		return value;
	}

	private XElement RuleXml(string key, Action<StringBuilder> write, Action<XElement>? fix = null)
	{
		if (_xml.TryGetValue(key, out XElement value))
		{
			return value;
		}
		StringBuilder stringBuilder = new StringBuilder(16384);
		stringBuilder.Append("<Item>\r\n");
		write(stringBuilder);
		stringBuilder.Append("</Item>");
		value = XElement.Parse(stringBuilder.ToString(), LoadOptions.PreserveWhitespace);
		fix?.Invoke(value);
		_xml[key] = value;
		return value;
	}

	private XElement EffectXml(ParticleEffectRule r)
	{
		return RuleXml("ef:" + r.Name?.Value, (StringBuilder sb) =>
		{
			r.WriteXml(sb, 1);
		});
	}

	private XElement EmitterXml(ParticleEmitterRule r)
	{
		return RuleXml("em:" + r.Name?.Value, (StringBuilder sb) =>
		{
			r.WriteXml(sb, 1);
		});
	}

	private XElement ParticleXml(ParticleRule r)
	{
		return RuleXml("pr:" + r.Name?.Value, (StringBuilder sb) =>
		{
			r.WriteXml(sb, 1, null);
		}, (XElement x) =>
		{
			FixShaderVarNames(x, r);
		});
	}

	private static void FixShaderVarNames(XElement prXml, ParticleRule r)
	{
		List<ParticleShaderVar> list = (r.ShaderVars?.data_items ?? Array.Empty<ParticleShaderVar>()).Where((ParticleShaderVar v) => v != null).ToList();
		List<XElement> list2 = FindAll(prXml, "ShaderVars/Item").ToList();
		if (list2.Count != list.Count)
		{
			return;
		}
		for (int num = 0; num < list2.Count; num++)
		{
			uint num2 = list[num].Name;
			XElement xElement = list2[num].Element("Name");
			if (xElement != null && num2 != 0)
			{
				string value = ((MetaNames.TryGetString(num2, out var str) && !string.IsNullOrEmpty(str)) ? str : MetaXmlBase.HashString((MetaHash)num2));
				xElement.RemoveNodes();
				if (!string.IsNullOrEmpty(value))
				{
					xElement.Add(new XText(value));
				}
			}
		}
	}

	internal static IEnumerable<XElement> FindAll(XElement? e, string path)
	{
		if (e == null)
		{
			return Enumerable.Empty<XElement>();
		}
		IEnumerable<XElement> enumerable = new XElement[1] { e };
		string[] array = path.Split('/');
		foreach (string part in array)
		{
			enumerable = enumerable.SelectMany((XElement c) => c.Elements(part));
		}
		return enumerable;
	}

	internal static XElement? Find(XElement? e, string path)
	{
		return FindAll(e, path).FirstOrDefault();
	}

	internal static string? Text(XElement e)
	{
		StringBuilder stringBuilder = null;
		foreach (XNode item in e.Nodes())
		{
			if (item is XElement)
			{
				break;
			}
			if (item is XText xText)
			{
				(stringBuilder ?? (stringBuilder = new StringBuilder())).Append(xText.Value);
			}
		}
		return stringBuilder?.ToString();
	}

	internal static string? FindText(XElement? e, string path)
	{
		XElement xElement = Find(e, path);
		object obj;
		if (xElement != null)
		{
			obj = Text(xElement);
			if (obj == null)
			{
				return "";
			}
		}
		else
		{
			obj = null;
		}
		return (string?)obj;
	}

	internal static double PyFloat(string? s)
	{
		if (s == null)
		{
			throw new FormatException("float(None)");
		}
		string text = s.Trim();
		if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return result;
		}
		switch (text.ToLowerInvariant())
		{
		case "inf":
		case "+inf":
		case "+infinity":
		case "infinity":
			return double.PositiveInfinity;
		case "-inf":
		case "-infinity":
			return double.NegativeInfinity;
		case "nan":
		case "+nan":
		case "-nan":
			return double.NaN;
		default:
			throw new FormatException("float(" + s + ")");
		}
	}

	internal static long PyInt(string v)
	{
		string text = v.Trim();
		if (text.StartsWith("0x", StringComparison.Ordinal))
		{
			string text2 = text;
			return Convert.ToInt64(text2.Substring(2, text2.Length - 2), 16);
		}
		return long.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
	}

	internal static object? Val(XElement node, string tag, bool asInt = false)
	{
		XElement xElement = Find(node, tag);
		if (xElement == null)
		{
			return null;
		}
		XAttribute xAttribute = xElement.Attribute("value");
		if (xAttribute != null)
		{
			if (!asInt)
			{
				return PyFloat(xAttribute.Value);
			}
			return PyInt(xAttribute.Value);
		}
		if (xElement.Attribute("x") != null)
		{
			return new List<object>
			{
				PyFloat(xElement.Attribute("x")?.Value),
				PyFloat(xElement.Attribute("y")?.Value),
				PyFloat(xElement.Attribute("z")?.Value)
			};
		}
		return Text(xElement);
	}

	internal static bool Is1(object? v)
	{
		if (v is long num)
		{
			return num == 1;
		}
		return false;
	}

	internal static List<object?> Kf(XElement? node)
	{
		List<object> list = new List<object>();
		if (node == null)
		{
			return list;
		}
		foreach (XElement item in FindAll(node, "Keyframes/Item"))
		{
			XElement xElement = item.Element("KeyframeTime");
			XElement xElement2 = item.Element("KeyframeValue");
			list.Add(new double[5]
			{
				PyFloat(xElement?.Attribute("x")?.Value),
				PyFloat(xElement2?.Attribute("x")?.Value),
				PyFloat(xElement2?.Attribute("y")?.Value),
				PyFloat(xElement2?.Attribute("z")?.Value),
				PyFloat(xElement2?.Attribute("w")?.Value)
			});
		}
		return list;
	}

	private static string PropName(string? n)
	{
		string text = n ?? throw new FormatException("нет Name у свойства");
		int num = text.LastIndexOf(":m_", StringComparison.Ordinal);
		if (num >= 0)
		{
			string text2 = text;
			int num2 = num + 3;
			text = text2.Substring(num2, text2.Length - num2);
		}
		return text.Replace("KFP", "");
	}

	private static Dictionary<string, object?>? Domain(XElement? node)
	{
		if (node == null)
		{
			return null;
		}
		return new Dictionary<string, object>
		{
			["type"] = FindText(node, "DomainType"),
			["worldSpace"] = Is1(Val(node, "IsWorldSpace", asInt: true)),
			["pointRelative"] = Is1(Val(node, "IsPointRelative", asInt: true)),
			["position"] = Kf(Find(node, "PositionKFP")),
			["rotation"] = Kf(Find(node, "RotationKFP")),
			["sizeOuter"] = Kf(Find(node, "SizeOuterKFP")),
			["sizeInner"] = Kf(Find(node, "SizeInnerKFP"))
		};
	}

	private static Dictionary<string, object?> ShaderVars(XElement pr)
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object>(StringComparer.Ordinal);
		foreach (XElement sv in FindAll(pr, "ShaderVars/Item"))
		{
			string key = FindText(sv, "Name") ?? throw new FormatException("ShaderVar без Name");
			List<XElement> list = FindAll(sv, "Items/Item").ToList();
			if (list.Count > 0)
			{
				dictionary[key] = ((IEnumerable<XElement>)list).Select((Func<XElement, object>)((XElement it) => new double[2]
				{
					PyFloat(Find(it, "Unknown0")?.Attribute("value")?.Value),
					PyFloat(Find(it, "Unknown10")?.Attribute("value")?.Value)
				})).ToList();
			}
			else if (Find(sv, "VectorX") != null)
			{
				dictionary[key] = new string[4] { "VectorX", "VectorY", "VectorZ", "VectorW" }.Select((string k) => PyFloat(Find(sv, k)?.Attribute("value")?.Value)).ToArray();
			}
		}
		return dictionary;
	}

	public Dictionary<string, object?> Export(string effectName, IReadOnlyDictionary<string, TracerClipRegions.Grid> grids, ISet<string> usedTextures, List<string>? notes = null)
	{
		if (!_effects.TryGetValue(effectName, out ParticleEffectRule value))
		{
			throw new KeyNotFoundException(effectName);
		}
		XElement xElement = EffectXml(value);
		Dictionary<string, List<object?>> effKp = new Dictionary<string, List<object>>(StringComparer.Ordinal);
		foreach (XElement item in FindAll(xElement, "KeyframeProps/Item"))
		{
			effKp[PropName(FindText(item, "Name"))] = Kf(item);
		}
		List<object> list = new List<object>();
		Dictionary<string, object> result = new Dictionary<string, object>
		{
			["effect"] = effectName,
			["lodMin"] = Val(xElement, "LodEvoDistanceMin"),
			["lodMax"] = Val(xElement, "LodEvoDistanceMax"),
			["playbackMin"] = Val(xElement, "PlaybackRateScalarMin"),
			["playbackMax"] = Val(xElement, "PlaybackRateScalarMax"),
			["zoomLevel"] = Val(xElement, "ZoomLevel"),
			["zoomKeys"] = KpOr("zoomScalar"),
			["tintMin"] = KpOr("colourTintMin"),
			["tintMax"] = KpOr("colourTintMax"),
			["tintMaxEnable"] = Is1(Val(xElement, "ColourTintMaxEnable", asInt: true)),
			["emitters"] = list
		};
		foreach (XElement item2 in FindAll(xElement, "EventEmitters/Item"))
		{
			string text = FindText(item2, "EmitterRule");
			string text2 = FindText(item2, "ParticleRule");
			if (text == null || text2 == null || !_emitters.TryGetValue(text, out ParticleEmitterRule value2) || !_particles.TryGetValue(text2, out ParticleRule value3))
			{
				notes?.Add($"{effectName}: нет {text}/{text2}");
				continue;
			}
			XElement e = EmitterXml(value2);
			XElement xElement2 = ParticleXml(value3);
			List<string> list2 = FindAll(item2, "EvolutionList/Evolutions/Item").Select(Text).ToList();
			List<object> list3 = new List<object>();
			foreach (XElement item3 in FindAll(item2, "EvolutionList/EvolvedKeyframeProps/Item"))
			{
				foreach (XElement item4 in FindAll(item3, "Items/Item"))
				{
					object obj = Val(item4, "EvolutionID", asInt: true);
					list3.Add(new Dictionary<string, object>
					{
						["prop"] = PropName(FindText(item3, "Name")),
						["blend"] = Val(item3, "BlendMode", asInt: true),
						["lod"] = Is1(Val(item4, "IsLodEvolution", asInt: true)) || (obj is long num && 0 <= num && num < list2.Count && list2[(int)num] == "LOD"),
						["keys"] = Kf(item4)
					});
				}
			}
			Dictionary<string, object> dictionary = new Dictionary<string, object>(StringComparer.Ordinal);
			foreach (XElement item5 in FindAll(e, "KeyframeProps/Item"))
			{
				dictionary[PropName(FindText(item5, "Name"))] = Kf(item5);
			}
			Dictionary<string, object> dictionary2 = new Dictionary<string, object>(StringComparer.Ordinal);
			foreach (XElement item6 in FindAll(xElement2, "AllBehaviours/Item"))
			{
				switch (Find(item6, "Type")?.Attribute("value")?.Value)
				{
				case "Size":
					dictionary2["size"] = new Dictionary<string, object>
					{
						["whdMin"] = Kf(Find(item6, "WhdMinKFP")),
						["whdMax"] = Kf(Find(item6, "WhdMaxKFP")),
						["tblr"] = Kf(Find(item6, "TblrScalarKFP")),
						["tblrVel"] = Kf(Find(item6, "TblrVelScalarKFP")),
						["proportional"] = Is1(Val(item6, "IsProportional", asInt: true))
					};
					break;
				case "Colour":
					dictionary2["colour"] = new Dictionary<string, object>
					{
						["min"] = Kf(Find(item6, "RGBAMinKFP")),
						["max"] = Kf(Find(item6, "RGBAMaxKFP")),
						["emissive"] = Kf(Find(item6, "EmissiveIntensityKFP")),
						["maxEnable"] = Is1(Val(item6, "RGBAMaxEnable", asInt: true)),
						["proportional"] = Is1(Val(item6, "RGBAProportional", asInt: true))
					};
					break;
				case "Sprite":
					dictionary2["sprite"] = new Dictionary<string, object>
					{
						["alignAxis"] = Val(item6, "AlignAxis"),
						["alignment"] = Val(item6, "AlignmentMode", asInt: true),
						["flipU"] = Val(item6, "FlipChanceU"),
						["flipV"] = Val(item6, "FlipChanceV"),
						["nearClip"] = Is1(Val(item6, "NearClip", asInt: true)),
						["farClip"] = Is1(Val(item6, "FarClip", asInt: true)),
						["nearClipDist"] = Val(item6, "NearClipDist"),
						["farClipDist"] = Val(item6, "FarClipDist")
					};
					break;
				case "AnimateTexture":
				{
					Dictionary<string, object> dictionary3 = new Dictionary<string, object>(StringComparer.Ordinal);
					string[] array = new string[7] { "KeyframeEndFrameMode", "LastFrameID", "LoopMode", "IsRandomised", "IsScaledOverParticleLife", "IsHeldOnLastFrame", "DoFrameBlending" };
					foreach (string text3 in array)
					{
						dictionary3[text3] = Val(item6, text3);
					}
					dictionary3["rate"] = Kf(Find(item6, "AnimRateKFP"));
					dictionary2["animate"] = dictionary3;
					break;
				}
				case "Dampening":
					dictionary2["dampening"] = new Dictionary<string, object>
					{
						["min"] = Kf(Find(item6, "XYZMinKFP")),
						["max"] = Kf(Find(item6, "XYZMaxKFP"))
					};
					break;
				case "MatrixWeight":
					dictionary2["matrixWeight"] = Kf(Find(item6, "mtxWeightKFP"));
					break;
				case "Velocity":
					dictionary2["velocity"] = true;
					break;
				}
			}
			string text4 = null;
			foreach (XElement item7 in FindAll(xElement2, "ShaderVars/Item"))
			{
				string text5 = FindText(item7, "TextureName");
				if (!string.IsNullOrEmpty(text5))
				{
					text4 = text5;
				}
			}
			if (text4 != null)
			{
				usedTextures.Add(text4.ToLowerInvariant());
			}
			grids.TryGetValue((text4 ?? "").ToLowerInvariant(), out TracerClipRegions.Grid value4);
			list.Add(new Dictionary<string, object>
			{
				["emitter"] = text,
				["particle"] = text2,
				["target"] = Domain(Find(e, "TargetDomainObj")),
				["props"] = dictionary,
				["evolved"] = list3,
				["zoomMin"] = Val(item2, "ZoomScalarMin"),
				["zoomMax"] = Val(item2, "ZoomScalarMax"),
				["tintMin"] = Val(item2, "ColourTintMin", asInt: true),
				["tintMax"] = Val(item2, "ColourTintMax", asInt: true),
				["playbackMin"] = Val(item2, "PlaybackRateScalarMin"),
				["playbackMax"] = Val(item2, "PlaybackRateScalarMax"),
				["shader"] = FindText(xElement2, "ShaderTechnique"),
				["blendSet"] = Val(xElement2, "BlendSet", asInt: true),
				["texture"] = text4,
				["grid"] = ((value4 != null) ? new List<object> { value4.N, value4.M } : new List<object> { 1L, 1L }),
				["clipRegions"] = ((value4 != null) ? value4.Regions : new List<object>()),
				["shaderVars"] = ShaderVars(xElement2),
				["frameMin"] = Val(xElement2, "TexFrameIDMin", asInt: true),
				["frameMax"] = Val(xElement2, "TexFrameIDMax", asInt: true),
				["behaviours"] = dictionary2
			});
		}
		return result;
		List<object?> KpOr(string k)
		{
			if (!effKp.TryGetValue(k, out List<object> value5))
			{
				return new List<object>();
			}
			return value5;
		}
	}
}
