using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxHitTuneBuilder
{
	public const string Prefix = "mg_hit_";

	public const string GreyPrefix = "mg_hit_g_";

	public const string CodeVersion = "fxhit-2";

	public const int CacheLimit = 12;

	public const string NoForm = "none";

	public const string CompositeVersion = "layers-1";

	public const int MaxEvolutions = 5;

	private const int FxBudgetEvents = 7;

	public static bool IsHitEntry(string name)
	{
		return name.StartsWith("mg_hit_", StringComparison.OrdinalIgnoreCase);
	}

	public static string CloneName(string tag, string source)
	{
		return "mg_hit_" + tag + "_" + source;
	}

	public static string CompositeName(string tag, char side, int index, string? source)
	{
		return "mg_hit_" + tag + side + index.ToString(CultureInfo.InvariantCulture) + "_" + (source ?? "none");
	}

	public static string? SourceOf(string name)
	{
		if (!IsHitEntry(name))
		{
			return name;
		}
		int num = name.IndexOf('_', "mg_hit_".Length);
		if (num < 0 || num == name.Length - 1)
		{
			return name;
		}
		string text = name.Substring("mg_hit_".Length, num - "mg_hit_".Length);
		string text2 = name.Substring(num + 1);
		if (text.Length <= 1 || !(text2 == "none"))
		{
			return text2;
		}
		return null;
	}

	public static string ClonesHash(IReadOnlyList<FxHitClone> clones)
	{
		StringBuilder stringBuilder = new StringBuilder("fxhit-2");
		foreach (FxHitClone item in clones.OrderBy((FxHitClone c) => c.Name, StringComparer.Ordinal))
		{
			stringBuilder.Append('|').Append(item.Name).Append('=')
				.Append(FxDoc.HitLayerJson(item.Layer));
			foreach (FxHitExtra extra in item.Extras)
			{
				stringBuilder.Append("+").Append("layers-1").Append(':')
					.Append(FxDoc.HitExtraJson(extra));
			}
		}
		return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString()))).ToLowerInvariant().Substring(0, 16);
	}

	public static byte[] Build(byte[] baseCore, IReadOnlyList<FxHitClone> clones, string? cacheDir, string where, out FxHitTuneReport report)
	{
		report = new FxHitTuneReport();
		if (FxYptXml.ResourceVersion(baseCore) != 68)
		{
			throw new FxException("needLegacy");
		}
		if (clones.Count == 0 && !FxYptXml.EffectNames(baseCore).Any(IsHitEntry))
		{
			report.Unchanged = true;
			return baseCore;
		}
		string text = null;
		if (cacheDir != null)
		{
			text = Path.Combine(cacheDir, "hit_" + FxSlotBuilder.Sha(baseCore).Substring(0, 16).ToLowerInvariant() + "_" + ClonesHash(clones) + ".ypt");
			if (File.Exists(text))
			{
				try
				{
					byte[] array = File.ReadAllBytes(text);
					if (FxYptXml.ResourceVersion(array) == 68)
					{
						File.SetLastWriteTimeUtc(text, DateTime.UtcNow);
						report.FromCache = true;
						HashSet<string> names = FxYptXml.EffectNames(array);
						report.Built.AddRange(from c in clones
							where names.Contains(c.Name)
							select c.Name);
						report.Missing.AddRange(from c in clones
							where !names.Contains(c.Name)
							select c.Source);
						if (File.Exists(text + ".txt"))
						{
							string[] array2 = File.ReadAllLines(text + ".txt");
							for (int num = 0; num < array2.Length; num++)
							{
								string[] array3 = array2[num].Split('\t');
								if (array3 != null && array3.Length == 3 && array3[0] == "g")
								{
									report.Greys[array3[1]] = array3[2];
								}
							}
						}
						return array;
					}
				}
				catch
				{
				}
			}
		}
		string text2 = Path.Combine(Path.GetTempPath(), "mg_fxhit_" + Guid.NewGuid().ToString("N"));
		string text3 = Path.Combine(text2, "base");
		string dir = Path.Combine(text2, "check");
		try
		{
			XmlDocument xmlDocument;
			try
			{
				xmlDocument = FxYptXml.Export(baseCore, text3, "база", new TracerGraftService.Report());
			}
			catch (Exception ex)
			{
				throw new FxException("coreUnreadable", ("where", where), ("message", ex.Message));
			}
			XmlElement? documentElement = xmlDocument.DocumentElement;
			report.Stripped = Strip(xmlDocument, where);
			int count = FxYptXml.Items(documentElement, "EffectRuleDictionary").Count;
			foreach (FxHitClone clone in clones)
			{
				if (TuneXml(xmlDocument, clone, text3, report.Greys))
				{
					report.Built.Add(clone.Name);
				}
				else
				{
					report.Missing.Add(clone.Source);
				}
			}
			byte[] array4;
			try
			{
				array4 = FxYptXml.Build(xmlDocument, text3);
			}
			catch (Exception ex2)
			{
				throw new FxException("slotCheck", ("what", "mg_hit: " + ex2.Message));
			}
			if (FxYptXml.ResourceVersion(array4) != 68)
			{
				throw new FxException("slotCheck", ("what", "mg_hit: версия ресурса не 68"));
			}
			XmlDocument xmlDocument2;
			try
			{
				xmlDocument2 = FxYptXml.Export(array4, dir, "итог", new TracerGraftService.Report());
			}
			catch (Exception ex3)
			{
				throw new FxException("slotCheck", ("what", "mg_hit: CodeWalker не перечитал итог: " + ex3.Message));
			}
			int count2 = FxYptXml.Items(xmlDocument2.DocumentElement, "EffectRuleDictionary").Count;
			if (count2 != count + report.Built.Count)
			{
				throw new FxException("slotCheck", ("what", $"mg_hit: правил эффектов {count2}, ждали {count + report.Built.Count}"));
			}
			foreach (string item in report.Built)
			{
				if (FxYptXml.Find(xmlDocument2.DocumentElement, "EffectRuleDictionary", item) == null)
				{
					throw new FxException("slotCheck", ("what", item + " нет в итоге"));
				}
			}
			foreach (string key in report.Greys.Keys)
			{
				if (FxYptXml.Find(xmlDocument2.DocumentElement, "TextureDictionary", key) == null)
				{
					throw new FxException("slotCheck", ("what", "лист " + key + " нет в итоге"));
				}
			}
			if (text != null)
			{
				SaveCache(text, array4, cacheDir, report);
			}
			Console.WriteLine($"[FxHit] {where}: копий {report.Built.Count}, серых листов {report.Greys.Count}, снято прошлых {report.Stripped}" + ((report.Missing.Count > 0) ? (", нет в ядре: " + string.Join(", ", report.Missing.Distinct())) : ""));
			return array4;
		}
		finally
		{
			try
			{
				Directory.Delete(text2, recursive: true);
			}
			catch
			{
			}
		}
	}

	internal static int Strip(XmlDocument doc, string where)
	{
		XmlElement documentElement = doc.DocumentElement;
		foreach (XmlElement item in from i in FxYptXml.Items(documentElement, "EffectRuleDictionary")
			where !IsHitEntry(FxYptXml.NameOf(i))
			select i)
		{
			foreach (XmlNode item2 in item.SelectNodes("EventEmitters/Item/EmitterRule | EventEmitters/Item/ParticleRule"))
			{
				if (IsHitEntry(item2.InnerText))
				{
					throw new FxException("foreignSlot", ("name", FxYptXml.NameOf(item)), ("where", where));
				}
			}
		}
		foreach (XmlElement item3 in from i in FxYptXml.Items(documentElement, "ParticleRuleDictionary")
			where !IsHitEntry(FxYptXml.NameOf(i))
			select i)
		{
			foreach (XmlNode item4 in item3.SelectNodes("EffectSpawnerAtRatio/EffectRule | EffectSpawnerOnCollision/EffectRule"))
			{
				if (IsHitEntry(item4.InnerText))
				{
					throw new FxException("foreignSlot", ("name", FxYptXml.NameOf(item3)), ("where", where));
				}
			}
		}
		int num = 0;
		string[] dicts = FxYptXml.Dicts;
		foreach (string dict in dicts)
		{
			foreach (XmlElement item5 in FxYptXml.Items(documentElement, dict))
			{
				if (IsHitEntry(FxYptXml.NameOf(item5)))
				{
					item5.ParentNode.RemoveChild(item5);
					num++;
				}
			}
		}
		return num;
	}

	internal static bool TuneXml(XmlDocument doc, FxHitClone clone, string? texDir = null, IDictionary<string, string>? greys = null)
	{
		XmlElement root = doc.DocumentElement;
		List<(XmlElement, FxHitLayer)> list = new List<(XmlElement, FxHitLayer)>();
		if (clone.Source.Length > 0)
		{
			XmlElement xmlElement = FindEffect(clone.Source);
			if (xmlElement == null)
			{
				return false;
			}
			list.Add((xmlElement, clone.Layer));
		}
		foreach (FxHitExtra extra in clone.Extras)
		{
			list.Add((FindEffect(extra.Effect) ?? throw new FxException("hitLayerMissing", ("effect", extra.Effect)), extra.Layer));
		}
		if (list.Count == 0)
		{
			return false;
		}
		XmlElement xmlElement2 = (XmlElement)list[0].Item1.CloneNode(deep: true);
		xmlElement2.SelectSingleNode("Name").InnerText = clone.Name;
		double num = Num(xmlElement2.SelectSingleNode("ZoomLevel"), "value", 100.0) / 100.0;
		List<FxHitLayer> list2 = new List<FxHitLayer>();
		foreach (XmlElement item in xmlElement2.SelectNodes("EventEmitters/Item"))
		{
			_ = item;
			list2.Add(list[0].Item2);
		}
		if (clone.Extras.Count > 0)
		{
			Compose(xmlElement2, list, list2, clone.Name);
		}
		double? num2 = clone.Layer.Reach;
		if (!num2.HasValue && list.Count > 1)
		{
			double num3 = list.Max(((XmlElement Src, FxHitLayer Layer) p) => Num(p.Src.SelectSingleNode("DistanceCullingCullDist"), "value", 0.0));
			num2 = ((num3 > 0.0) ? new double?(num3) : ((double?)null));
		}
		if (num2.HasValue)
		{
			double valueOrDefault = num2.GetValueOrDefault();
			SetValue(xmlElement2, "DistanceCullingCullDist", valueOrDefault);
			SetValue(xmlElement2, "DistanceCullingFadeDist", valueOrDefault * 0.85);
		}
		int num4 = 0;
		foreach (XmlElement item2 in xmlElement2.SelectNodes("EventEmitters/Item").OfType<XmlElement>())
		{
			int index = num4++;
			FxHitLayer fxHitLayer = list2[index];
			XmlNode xmlNode = item2.SelectSingleNode("EmitterRule");
			XmlNode xmlNode2 = item2.SelectSingleNode("ParticleRule");
			string text = xmlNode?.InnerText ?? "";
			string text2 = xmlNode2?.InnerText ?? "";
			double num5 = (Num(item2.SelectSingleNode("ZoomScalarMin"), "value", 1.0) + Num(item2.SelectSingleNode("ZoomScalarMax"), "value", 1.0)) / 2.0;
			double zoom = num * num5;
			if (text.Length > 0)
			{
				XmlElement xmlElement3 = FxYptXml.Find(root, "EmitterRuleDictionary", text);
				if (xmlElement3 != null)
				{
					XmlElement xmlElement4 = (XmlElement)xmlElement3.CloneNode(deep: true);
					string innerText = clone.Name + "_e" + index.ToString(CultureInfo.InvariantCulture);
					xmlElement4.SelectSingleNode("Name").InnerText = innerText;
					TuneEmitter(xmlElement4, fxHitLayer, zoom);
					FxYptXml.DictNode(doc, "EmitterRuleDictionary").AppendChild(xmlElement4);
					xmlNode.InnerText = innerText;
				}
			}
			if (text2.Length > 0)
			{
				XmlElement xmlElement5 = FxYptXml.Find(root, "ParticleRuleDictionary", text2);
				if (xmlElement5 != null)
				{
					XmlElement xmlElement6 = (XmlElement)xmlElement5.CloneNode(deep: true);
					string innerText2 = clone.Name + "_p" + index.ToString(CultureInfo.InvariantCulture);
					xmlElement6.SelectSingleNode("Name").InnerText = innerText2;
					if (fxHitLayer.Colour != null)
					{
						TuneParticleColour(xmlElement6, fxHitLayer.Colour);
						if (texDir != null && greys != null)
						{
							string text3 = FxFireClassify.DiffuseOf(xmlElement6);
							if (text3 != null)
							{
								string text4 = GreyCopy(doc, texDir, text3, greys);
								if (text4 != null)
								{
									foreach (XmlNode item3 in xmlElement6.SelectNodes(".//TextureName"))
									{
										if (string.Equals(item3.InnerText, text3, StringComparison.OrdinalIgnoreCase))
										{
											item3.InnerText = text4;
										}
									}
								}
							}
						}
					}
					if (Math.Abs(fxHitLayer.Opacity - 1.0) > 1E-09)
					{
						ParticleAlpha(xmlElement6, fxHitLayer.Opacity);
					}
					FxYptXml.DictNode(doc, "ParticleRuleDictionary").AppendChild(xmlElement6);
					xmlNode2.InnerText = innerText2;
				}
			}
			TuneEventEvolutions(item2, fxHitLayer, zoom);
			string[] array;
			if (fxHitLayer.Colour != null)
			{
				array = new string[2] { "ColourTintMin", "ColourTintMax" };
				foreach (string xpath in array)
				{
					if (item2.SelectSingleNode(xpath) is XmlElement xmlElement7)
					{
						xmlElement7.SetAttribute("value", GreyArgb(xmlElement7.GetAttribute("value")));
					}
				}
			}
			if (!(Math.Abs(fxHitLayer.Opacity - 1.0) > 1E-09))
			{
				continue;
			}
			array = new string[2] { "ColourTintMin", "ColourTintMax" };
			foreach (string xpath2 in array)
			{
				if (item2.SelectSingleNode(xpath2) is XmlElement xmlElement8)
				{
					xmlElement8.SetAttribute("value", AlphaArgb(xmlElement8.GetAttribute("value"), fxHitLayer.Opacity));
				}
			}
		}
		FxYptXml.DictNode(doc, "EffectRuleDictionary").AppendChild(xmlElement2);
		return true;
		XmlElement? FindEffect(string name)
		{
			return FxYptXml.Find(root, "EffectRuleDictionary", name) ?? FxYptXml.Items(root, "EffectRuleDictionary").FirstOrDefault((XmlElement i) => string.Equals(FxYptXml.NameOf(i), name, StringComparison.OrdinalIgnoreCase));
		}
	}

	private static void Compose(XmlElement eff, List<(XmlElement Src, FxHitLayer Layer)> parts, List<FxHitLayer> evLayers, string name)
	{
		XmlElement xmlElement = (XmlElement)eff.SelectSingleNode("EventEmitters");
		double num = Num(eff.SelectSingleNode("ZoomLevel"), "value", 100.0);
		double num2 = Math.Min(parts.Max(((XmlElement Src, FxHitLayer Layer) p) => Dur(p.Src)), 2.0);
		Retime(xmlElement.SelectNodes("Item").OfType<XmlElement>().ToList(), Dur(parts[0].Src) / num2);
		for (int num3 = 1; num3 < parts.Count; num3++)
		{
			(XmlElement Src, FxHitLayer Layer) tuple = parts[num3];
			XmlElement item = tuple.Src;
			FxHitLayer item2 = tuple.Layer;
			double num4 = ((num > 1E-06) ? (Num(item.SelectSingleNode("ZoomLevel"), "value", 100.0) / num) : 1.0);
			List<XmlElement> list = (from e in item.SelectNodes("EventEmitters/Item").OfType<XmlElement>()
				select (XmlElement)eff.OwnerDocument.ImportNode(e, deep: true)).ToList();
			foreach (XmlElement item3 in list)
			{
				if (Math.Abs(num4 - 1.0) > 1E-09)
				{
					string[] array = new string[2] { "ZoomScalarMin", "ZoomScalarMax" };
					foreach (string xpath in array)
					{
						if (item3.SelectSingleNode(xpath) is XmlElement xmlElement2)
						{
							xmlElement2.SetAttribute("value", FxControls.F(Num(xmlElement2, "value", 1.0) * num4));
						}
					}
				}
				xmlElement.AppendChild(item3);
				evLayers.Add(item2);
			}
			Retime(list, Dur(item) / num2);
			MergeEvolutions(eff, item, name);
		}
		int count = evLayers.Count;
		if (count > 7)
		{
			throw new FxException("hitEvents", ("name", name), ("count", count), ("max", 7));
		}
		SetValue(eff, "DurationMin", num2);
		SetValue(eff, "DurationMax", num2);
		static double Dur(XmlElement e)
		{
			return Math.Max(Num(e.SelectSingleNode("DurationMax"), "value", 1.0), 0.01);
		}
	}

	private static void Retime(IEnumerable<XmlElement> events, double k)
	{
		if (Math.Abs(k - 1.0) < 1E-09)
		{
			return;
		}
		foreach (XmlElement @event in events)
		{
			string[] array = new string[2] { "StartRatio", "EndRatio" };
			foreach (string xpath in array)
			{
				if (@event.SelectSingleNode(xpath) is XmlElement xmlElement)
				{
					xmlElement.SetAttribute("value", FxControls.F(Math.Min(1.0, Num(xmlElement, "value", 0.0) * k)));
				}
			}
		}
	}

	private static void MergeEvolutions(XmlElement eff, XmlElement src, string name)
	{
		List<string> list = (from e in src.SelectNodes("EvolutionList/Evolutions/Item").OfType<XmlElement>()
			select e.InnerText).ToList();
		if (list.Count == 0)
		{
			return;
		}
		XmlDocument ownerDocument = eff.OwnerDocument;
		XmlElement xmlElement = eff.SelectSingleNode("EvolutionList") as XmlElement;
		if (xmlElement == null)
		{
			xmlElement = ownerDocument.CreateElement("EvolutionList");
			xmlElement.AppendChild(ownerDocument.CreateElement("Evolutions"));
			xmlElement.AppendChild(ownerDocument.CreateElement("EvolvedKeyframeProps"));
			eff.AppendChild(xmlElement);
		}
		XmlElement xmlElement2 = (XmlElement)(xmlElement.SelectSingleNode("Evolutions") ?? xmlElement.PrependChild(ownerDocument.CreateElement("Evolutions")));
		HashSet<string> hashSet = (from e in xmlElement2.SelectNodes("Item").OfType<XmlElement>()
			select e.InnerText).ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (string item in list)
		{
			if (hashSet.Add(item))
			{
				XmlElement xmlElement3 = ownerDocument.CreateElement("Item");
				xmlElement3.InnerText = item;
				xmlElement2.AppendChild(xmlElement3);
			}
		}
		if (hashSet.Count <= 5)
		{
			return;
		}
		throw new FxException("hitEvolutions", ("name", name), ("count", hashSet.Count), ("max", 5));
	}

	private static void SetValue(XmlElement e, string tag, double v)
	{
		if (e.SelectSingleNode(tag) is XmlElement xmlElement)
		{
			xmlElement.SetAttribute("value", FxControls.F(v));
		}
	}

	private static void ParticleAlpha(XmlElement particle, double k)
	{
		XmlNode xmlNode = FxControls.Behaviour(particle, "Colour");
		if (xmlNode == null)
		{
			return;
		}
		foreach (XmlElement item in FxControls.Keys(xmlNode, "RGBAMinKFP").Concat(FxControls.Keys(xmlNode, "RGBAMaxKFP")))
		{
			item.SetAttribute("w", FxControls.F(Num(item, "w", 1.0) * k));
		}
	}

	internal static string AlphaArgb(string value, double k)
	{
		string text = value.Trim();
		if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring(2);
		}
		if (!uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
		{
			return value;
		}
		uint num = (uint)Math.Clamp(Math.Round((double)(result >> 24) * k), 0.0, 255.0);
		return "0x" + ((num << 24) | (result & 0xFFFFFF)).ToString("X8", CultureInfo.InvariantCulture);
	}

	private static void TuneEmitter(XmlElement em, FxHitLayer l, double zoom)
	{
		Kfp("sizeScalar", l.Size, x: true, y: true, z: true);
		Kfp("spawnRateOverTime", l.Count, x: true, y: true, z: false);
		Kfp("spawnRateOverDist", l.Count, x: true, y: true, z: false);
		Kfp("particleLife", l.Life, x: true, y: true, z: false);
		Kfp("speedScalar", l.Spread, x: true, y: true, z: false);
		if (!(Math.Abs(l.Lift) > 1E-09) || !(zoom > 1E-06) || !(em.SelectSingleNode("CreationDomainObj") is XmlElement xmlElement) || Num(xmlElement.SelectSingleNode("IsWorldSpace"), "value", 0.0) != 0.0)
		{
			return;
		}
		foreach (XmlElement item in xmlElement.SelectNodes("PositionKFP/Keyframes/Item/KeyframeValue"))
		{
			item.SetAttribute("z", FxControls.F(Num(item, "z", 0.0) + l.Lift / zoom));
		}
		void Kfp(string prop, double k, bool x, bool y, bool z)
		{
			if (Math.Abs(k - 1.0) < 1E-09)
			{
				return;
			}
			foreach (XmlElement item2 in em.SelectNodes("KeyframeProps/Item[Name='ptxEmitterRule:m_" + prop + "KFP']/Keyframes/Item/KeyframeValue"))
			{
				Scale(item2, k, x, y, z);
			}
		}
	}

	private static void TuneEventEvolutions(XmlElement ev, FxHitLayer l, double zoom)
	{
		foreach (XmlElement item in ev.SelectNodes("EvolutionList/EvolvedKeyframeProps/Item"))
		{
			string text = item.SelectSingleNode("Name")?.InnerText ?? "";
			bool flag = (item.SelectSingleNode("BlendMode") as XmlElement)?.GetAttribute("value") == "1";
			List<XmlElement> list = item.SelectNodes("Items/Item/Keyframes/Item/KeyframeValue").OfType<XmlElement>().ToList();
			if (text.Equals("ptxEmitterRule:m_sizeScalarKFP", StringComparison.OrdinalIgnoreCase))
			{
				if (!flag)
				{
					continue;
				}
				foreach (XmlElement item2 in list)
				{
					Scale(item2, l.Size, x: true, y: true, z: true);
				}
			}
			else if (text.Equals("ptxEmitterRule:m_spawnRateOverTimeKFP", StringComparison.OrdinalIgnoreCase) || text.Equals("ptxEmitterRule:m_spawnRateOverDistKFP", StringComparison.OrdinalIgnoreCase))
			{
				if (!flag)
				{
					continue;
				}
				foreach (XmlElement item3 in list)
				{
					Scale(item3, l.Count, x: true, y: true, z: false);
				}
			}
			else if (text.Equals("ptxEmitterRule:m_particleLifeKFP", StringComparison.OrdinalIgnoreCase))
			{
				if (!flag)
				{
					continue;
				}
				foreach (XmlElement item4 in list)
				{
					Scale(item4, l.Life, x: true, y: true, z: false);
				}
			}
			else if (text.Equals("ptxEmitterRule:m_speedScalarKFP", StringComparison.OrdinalIgnoreCase))
			{
				if (!flag)
				{
					continue;
				}
				foreach (XmlElement item5 in list)
				{
					Scale(item5, l.Spread, x: true, y: true, z: false);
				}
			}
			else if (text.Equals("ptxCreationDomain:m_positionKFP", StringComparison.OrdinalIgnoreCase))
			{
				if (!flag || !(Math.Abs(l.Lift) > 1E-09) || !(zoom > 1E-06))
				{
					continue;
				}
				foreach (XmlElement item6 in list)
				{
					item6.SetAttribute("z", FxControls.F(Num(item6, "z", 0.0) + l.Lift / zoom));
				}
			}
			else
			{
				if (l.Colour == null || (text.IndexOf("rgbaMin", StringComparison.OrdinalIgnoreCase) < 0 && text.IndexOf("rgbaMax", StringComparison.OrdinalIgnoreCase) < 0))
				{
					continue;
				}
				var (r, g, b) = FxDoc.Rgb(l.Colour);
				foreach (XmlElement item7 in list)
				{
					if (flag)
					{
						Tint(item7, r, g, b);
					}
					else
					{
						Grey(item7);
					}
				}
			}
		}
	}

	private static string? GreyCopy(XmlDocument doc, string dir, string tex, IDictionary<string, string> greys)
	{
		string text = "mg_hit_g_" + tex.ToLowerInvariant();
		if (greys.ContainsKey(text))
		{
			return text;
		}
		XmlElement documentElement = doc.DocumentElement;
		XmlElement xmlElement = FxYptXml.Find(documentElement, "TextureDictionary", tex) ?? FxYptXml.Items(documentElement, "TextureDictionary").FirstOrDefault((XmlElement i) => string.Equals(FxYptXml.NameOf(i), tex, StringComparison.OrdinalIgnoreCase));
		if (xmlElement == null)
		{
			return null;
		}
		string path = Path.Combine(dir, xmlElement.SelectSingleNode("FileName")?.InnerText ?? "");
		if (!File.Exists(path))
		{
			return null;
		}
		byte[] array = FxDdsGrey.Grey(File.ReadAllBytes(path), byValue: true);
		if (array == null)
		{
			return null;
		}
		File.WriteAllBytes(Path.Combine(dir, text + ".dds"), array);
		XmlElement xmlElement2 = (XmlElement)xmlElement.CloneNode(deep: true);
		xmlElement2.SelectSingleNode("Name").InnerText = text;
		xmlElement2.SelectSingleNode("FileName").InnerText = text + ".dds";
		FxYptXml.DictNode(doc, "TextureDictionary").AppendChild(xmlElement2);
		greys[text] = FxYptXml.NameOf(xmlElement);
		return text;
	}

	private static void TuneParticleColour(XmlElement particle, string colour)
	{
		XmlNode xmlNode = FxControls.Behaviour(particle, "Colour");
		if (xmlNode == null)
		{
			return;
		}
		var (r, g, b) = FxDoc.Rgb(colour);
		foreach (XmlElement item in FxControls.Keys(xmlNode, "RGBAMinKFP").Concat(FxControls.Keys(xmlNode, "RGBAMaxKFP")))
		{
			Tint(item, r, g, b);
		}
	}

	internal static void Tint(XmlElement kv, double r, double g, double b)
	{
		double num = Math.Max(Num(kv, "x", 0.0), Math.Max(Num(kv, "y", 0.0), Num(kv, "z", 0.0)));
		double num2 = Math.Max(r, Math.Max(g, b));
		if (num2 < 1E-06)
		{
			r = (g = (b = 0.0));
			num2 = 1.0;
		}
		kv.SetAttribute("x", FxControls.F(r / num2 * num));
		kv.SetAttribute("y", FxControls.F(g / num2 * num));
		kv.SetAttribute("z", FxControls.F(b / num2 * num));
	}

	private static void Grey(XmlElement kv)
	{
		double v = Math.Max(Num(kv, "x", 0.0), Math.Max(Num(kv, "y", 0.0), Num(kv, "z", 0.0)));
		kv.SetAttribute("x", FxControls.F(v));
		kv.SetAttribute("y", FxControls.F(v));
		kv.SetAttribute("z", FxControls.F(v));
	}

	internal static string GreyArgb(string value)
	{
		string text = value.Trim();
		if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring(2);
		}
		if (!uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
		{
			return value;
		}
		uint num = result >> 24;
		uint val = (result >> 16) & 0xFF;
		uint val2 = (result >> 8) & 0xFF;
		uint val3 = result & 0xFF;
		uint num2 = Math.Max(val, Math.Max(val2, val3));
		return "0x" + ((num << 24) | (num2 << 16) | (num2 << 8) | num2).ToString("X8", CultureInfo.InvariantCulture);
	}

	private static void Scale(XmlElement kv, double k, bool x, bool y, bool z)
	{
		if (x)
		{
			kv.SetAttribute("x", FxControls.F(Num(kv, "x", 0.0) * k));
		}
		if (y)
		{
			kv.SetAttribute("y", FxControls.F(Num(kv, "y", 0.0) * k));
		}
		if (z)
		{
			kv.SetAttribute("z", FxControls.F(Num(kv, "z", 0.0) * k));
		}
	}

	private static double Num(XmlNode? n, string attr, double def)
	{
		if (!(n is XmlElement xmlElement) || !double.TryParse(xmlElement.GetAttribute(attr), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return def;
		}
		return result;
	}

	private static void SaveCache(string file, byte[] data, string dir, FxHitTuneReport rep)
	{
		try
		{
			Directory.CreateDirectory(dir);
			File.WriteAllBytes(file + ".tmp", data);
			File.Move(file + ".tmp", file, overwrite: true);
			File.WriteAllLines(file + ".txt", rep.Greys.Select((KeyValuePair<string, string> g) => "g\t" + g.Key + "\t" + g.Value));
			foreach (FileInfo item in (from f in new DirectoryInfo(dir).EnumerateFiles("hit_*.ypt")
				orderby f.LastWriteTimeUtc descending
				select f).Skip(12))
			{
				try
				{
					item.Delete();
					File.Delete(item.FullName + ".txt");
				}
				catch
				{
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[FxHit] кеш не записан: " + ex.Message);
		}
	}
}
