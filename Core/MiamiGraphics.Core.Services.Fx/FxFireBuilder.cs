using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxFireBuilder
{
	private sealed class BuildCtx
	{
		public int SpawnedCopies;

		public XmlDocument Doc { get; }

		public XmlElement Root => Doc.DocumentElement;

		public string Dir { get; }

		public FxFireReport Report { get; }

		public Dictionary<string, string> DonorNames { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		public BuildCtx(XmlDocument doc, string dir, FxFireReport report)
		{
			Doc = doc;
			Dir = dir;
			Report = report;
		}
	}

	public const string Prefix = "mg_fire_";

	public const string KeepPrefix = "mg_fire_k_";

	public const string GreyPrefix = "mg_fire_g_";

	public const string CodeVersion = "fxfire-1";

	public const int CacheLimit = 8;

	private const int SpawnDepth = 3;

	public static bool IsFireEntry(string name)
	{
		return name.StartsWith("mg_fire_", StringComparison.OrdinalIgnoreCase);
	}

	public static string DonorKey(FxBloodDonor d)
	{
		return (d.ReduxId + "@" + d.VersionId).ToLowerInvariant();
	}

	public static string? DonorCorePath(string donorRoot)
	{
		return TracerBuilderService.ResolveDonorCoreYpt(donorRoot) ?? TracerBuilderService.TryExtractDonorCoreFromNested(donorRoot);
	}

	public static string OrdersHash(IReadOnlyList<FxFireOrder> orders, IReadOnlyDictionary<string, byte[]>? donors)
	{
		StringBuilder stringBuilder = new StringBuilder("fxfire-1");
		foreach (FxFireOrder item in orders.OrderBy((FxFireOrder o) => o.Effect, StringComparer.OrdinalIgnoreCase))
		{
			stringBuilder.Append('|').Append(item.Effect.ToLowerInvariant()).Append('=')
				.Append(FxDoc.FireLookJson(item.Look));
		}
		if (donors != null)
		{
			foreach (var (value, b) in donors.OrderBy((KeyValuePair<string, byte[]> kv) => kv.Key, StringComparer.Ordinal))
			{
				stringBuilder.Append("|d:").Append(value).Append('=')
					.Append(FxSlotBuilder.Sha(b).Substring(0, 16));
			}
		}
		return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString()))).ToLowerInvariant().Substring(0, 16);
	}

	public static List<FxFireOrder> Orders(FxFirePart? part, string? explosionFx)
	{
		List<FxFireOrder> list = new List<FxFireOrder>();
		if (part == null || part.Targets.Count == 0)
		{
			return list;
		}
		foreach (var (effect, text3) in FxFireTargets.Resolve(explosionFx))
		{
			if (part.Targets.TryGetValue(text3, out FxFireLook value) && !value.Neutral)
			{
				list.Add(new FxFireOrder
				{
					Effect = effect,
					Target = text3,
					Look = value,
					DonorKey = ((value.Donor != null) ? DonorKey(value.Donor) : null)
				});
			}
		}
		return list.OrderBy((FxFireOrder o) => o.Effect, StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static byte[] Build(byte[] baseCore, IReadOnlyList<FxFireOrder> orders, IReadOnlyDictionary<string, byte[]>? donors, string? cacheDir, string where, out FxFireReport report)
	{
		report = new FxFireReport();
		if (FxYptXml.ResourceVersion(baseCore) != 68)
		{
			throw new FxException("needLegacy");
		}
		if (orders.Count == 0 && !FxYptXml.EffectNames(baseCore).Any(IsFireEntry))
		{
			report.Unchanged = true;
			return baseCore;
		}
		string text = null;
		if (cacheDir != null)
		{
			text = Path.Combine(cacheDir, "fire_" + FxSlotBuilder.Sha(baseCore).Substring(0, 16).ToLowerInvariant() + "_" + OrdersHash(orders, donors) + ".ypt");
			if (File.Exists(text) && File.Exists(text + ".txt"))
			{
				try
				{
					byte[] array = File.ReadAllBytes(text);
					if (FxYptXml.ResourceVersion(array) == 68)
					{
						File.SetLastWriteTimeUtc(text, DateTime.UtcNow);
						report.FromCache = true;
						ReadReport(File.ReadAllLines(text + ".txt"), report);
						return array;
					}
				}
				catch
				{
				}
			}
		}
		string text2 = Path.Combine(Path.GetTempPath(), "mg_fxfire_" + Guid.NewGuid().ToString("N"));
		string dir = Path.Combine(text2, "base");
		string dir2 = Path.Combine(text2, "check");
		try
		{
			XmlDocument xmlDocument;
			try
			{
				xmlDocument = FxYptXml.Export(baseCore, dir, "база", new TracerGraftService.Report());
			}
			catch (Exception ex)
			{
				throw new FxException("coreUnreadable", ("where", where), ("message", ex.Message));
			}
			XmlElement? documentElement = xmlDocument.DocumentElement;
			report.Restored = Strip(xmlDocument, where);
			int count = FxYptXml.Items(documentElement, "EffectRuleDictionary").Count;
			Dictionary<string, (XmlDocument, string, int)> dictionary = new Dictionary<string, (XmlDocument, string, int)>(StringComparer.Ordinal);
			if (donors != null)
			{
				int num = 0;
				foreach (string item in (from o in orders
					select o.DonorKey into k
					where k != null
					select k).Distinct(StringComparer.Ordinal))
				{
					if (donors.TryGetValue(item, out byte[] value))
					{
						string text3 = Path.Combine(text2, "donor" + num);
						try
						{
							dictionary[item] = (FxYptXml.Export(value, text3, "донор", new TracerGraftService.Report()), text3, num);
						}
						catch (Exception ex2)
						{
							throw new FxException("fireDonorCore", ("message", ex2.Message));
						}
						num++;
					}
				}
			}
			BuildCtx buildCtx = new BuildCtx(xmlDocument, dir, report);
			foreach (FxFireOrder order in orders)
			{
				(XmlDocument, string, int)? donor = ((order.DonorKey != null && dictionary.TryGetValue(order.DonorKey, out var value2)) ? new (XmlDocument, string, int)?(value2) : (((XmlDocument, string, int)?)null));
				if (TuneEffect(buildCtx, order, donor))
				{
					report.Built.Add(order.Effect);
				}
				else
				{
					report.Missing.Add(order.Effect);
				}
			}
			byte[] array2;
			try
			{
				array2 = FxYptXml.Build(xmlDocument, dir);
			}
			catch (Exception ex3)
			{
				throw new FxException("slotCheck", ("what", "mg_fire: " + ex3.Message));
			}
			if (FxYptXml.ResourceVersion(array2) != 68)
			{
				throw new FxException("slotCheck", ("what", "mg_fire: версия ресурса не 68"));
			}
			XmlDocument xmlDocument2;
			try
			{
				xmlDocument2 = FxYptXml.Export(array2, dir2, "итог", new TracerGraftService.Report());
			}
			catch (Exception ex4)
			{
				throw new FxException("slotCheck", ("what", "mg_fire: CodeWalker не перечитал итог: " + ex4.Message));
			}
			XmlElement documentElement2 = xmlDocument2.DocumentElement;
			int count2 = FxYptXml.Items(documentElement2, "EffectRuleDictionary").Count;
			int num2 = count + report.Built.Count + buildCtx.SpawnedCopies;
			if (count2 != num2)
			{
				throw new FxException("slotCheck", ("what", $"mg_fire: правил эффектов {count2}, ждали {num2}"));
			}
			foreach (string item2 in report.Built)
			{
				if (FxYptXml.Find(documentElement2, "EffectRuleDictionary", "mg_fire_k_" + item2) == null)
				{
					throw new FxException("slotCheck", ("what", "mg_fire_k_" + item2 + " нет в итоге"));
				}
				if (FxYptXml.Find(documentElement2, "EffectRuleDictionary", item2) == null)
				{
					throw new FxException("slotCheck", ("what", item2 + " нет в итоге"));
				}
			}
			foreach (string item3 in report.Greys.Keys.Concat(report.DonorTextures.Keys))
			{
				if (FxYptXml.Find(documentElement2, "TextureDictionary", item3) == null)
				{
					throw new FxException("slotCheck", ("what", "лист " + item3 + " нет в итоге"));
				}
			}
			if (text != null)
			{
				SaveCache(text, array2, report, cacheDir);
			}
			Console.WriteLine($"[FxFire] {where}: эффектов {report.Built.Count}, серых листов {report.Greys.Count}, листов донора {report.DonorTextures.Count}, возвращено прошлых {report.Restored}" + ((report.Missing.Count > 0) ? (", нет в ядре: " + string.Join(", ", report.Missing.Take(8))) : ""));
			return array2;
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
		int num = 0;
		List<XmlElement> list = (from i in FxYptXml.Items(documentElement, "EffectRuleDictionary")
			where FxYptXml.NameOf(i).StartsWith("mg_fire_k_", StringComparison.OrdinalIgnoreCase)
			select i).ToList();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (XmlElement item in list)
		{
			string name = FxYptXml.NameOf(item).Substring("mg_fire_k_".Length);
			hashSet.Add(name);
			XmlElement xmlElement = FxYptXml.Find(documentElement, "EffectRuleDictionary", name) ?? FxYptXml.Items(documentElement, "EffectRuleDictionary").FirstOrDefault((XmlElement i) => string.Equals(FxYptXml.NameOf(i), name, StringComparison.OrdinalIgnoreCase));
			if (xmlElement != null)
			{
				XmlElement xmlElement2 = (XmlElement)item.CloneNode(deep: true);
				xmlElement2.SelectSingleNode("Name").InnerText = FxYptXml.NameOf(xmlElement);
				xmlElement.ParentNode.ReplaceChild(xmlElement2, xmlElement);
				num++;
			}
		}
		foreach (XmlElement item2 in from i in FxYptXml.Items(documentElement, "EffectRuleDictionary")
			where !IsFireEntry(FxYptXml.NameOf(i))
			select i)
		{
			foreach (XmlNode item3 in item2.SelectNodes("EventEmitters/Item/EmitterRule | EventEmitters/Item/ParticleRule"))
			{
				if (IsFireEntry(item3.InnerText))
				{
					throw new FxException("foreignSlot", ("name", FxYptXml.NameOf(item2)), ("where", where));
				}
			}
		}
		foreach (XmlElement item4 in from i in FxYptXml.Items(documentElement, "ParticleRuleDictionary")
			where !IsFireEntry(FxYptXml.NameOf(i))
			select i)
		{
			foreach (XmlNode item5 in item4.SelectNodes("EffectSpawnerAtRatio/EffectRule | EffectSpawnerOnCollision/EffectRule"))
			{
				if (IsFireEntry(item5.InnerText))
				{
					throw new FxException("foreignSlot", ("name", FxYptXml.NameOf(item4)), ("where", where));
				}
			}
			foreach (XmlNode item6 in item4.SelectNodes(".//TextureName"))
			{
				if (IsFireEntry(item6.InnerText))
				{
					throw new FxException("foreignSlot", ("name", FxYptXml.NameOf(item4)), ("where", where));
				}
			}
		}
		string[] dicts = FxYptXml.Dicts;
		foreach (string dict in dicts)
		{
			foreach (XmlElement item7 in FxYptXml.Items(documentElement, dict))
			{
				if (IsFireEntry(FxYptXml.NameOf(item7)))
				{
					item7.ParentNode.RemoveChild(item7);
				}
			}
		}
		return num;
	}

	private static bool TuneEffect(BuildCtx c, FxFireOrder o, (XmlDocument Doc, string Dir, int Index)? donor)
	{
		XmlElement root = c.Root;
		XmlElement xmlElement = FindCi(root, "EffectRuleDictionary", o.Effect);
		if (xmlElement == null)
		{
			return false;
		}
		string text = FxYptXml.NameOf(xmlElement);
		XmlElement xmlElement2 = (XmlElement)xmlElement.CloneNode(deep: true);
		xmlElement2.SelectSingleNode("Name").InnerText = "mg_fire_k_" + text;
		FxYptXml.DictNode(c.Doc, "EffectRuleDictionary").AppendChild(xmlElement2);
		XmlElement xmlElement3 = xmlElement;
		if (donor.HasValue)
		{
			(XmlDocument, string, int) valueOrDefault = donor.GetValueOrDefault();
			XmlElement xmlElement4 = FindCi(valueOrDefault.Item1.DocumentElement, "EffectRuleDictionary", o.Effect);
			if (xmlElement4 != null)
			{
				XmlElement xmlElement5 = (XmlElement)c.Doc.ImportNode(xmlElement4, deep: true);
				xmlElement5.SelectSingleNode("Name").InnerText = text;
				RewriteDonorRefs(c, xmlElement5, valueOrDefault, 0);
				xmlElement.ParentNode.ReplaceChild(xmlElement5, xmlElement);
				xmlElement3 = xmlElement5;
			}
		}
		FxFireLook look = o.Look;
		if (Math.Abs(look.Scale - 1.0) > 1E-09)
		{
			if (xmlElement3.SelectSingleNode("ZoomLevel") is XmlElement xmlElement6)
			{
				xmlElement6.SetAttribute("value", FxControls.F(Num(xmlElement6, "value", 100.0) * look.Scale));
			}
			foreach (XmlElement item in xmlElement3.SelectNodes("KeyframeProps/Item[Name='ptxEffectRule:m_zoomScalarKFP']/Keyframes/Item/KeyframeValue"))
			{
				Scale(item, look.Scale, x: true, y: true, z: false);
			}
		}
		if (look.Layers.Count == 0)
		{
			return true;
		}
		int num = 0;
		foreach (XmlElement item2 in xmlElement3.SelectNodes("EventEmitters/Item").OfType<XmlElement>())
		{
			int num2 = num++;
			XmlNode xmlNode = item2.SelectSingleNode("EmitterRule");
			XmlNode xmlNode2 = item2.SelectSingleNode("ParticleRule");
			string text2 = xmlNode?.InnerText ?? "";
			string text3 = xmlNode2?.InnerText ?? "";
			XmlElement xmlElement7 = ((text3.Length > 0) ? FxYptXml.Find(root, "ParticleRuleDictionary", text3) : null);
			if (xmlElement7 == null)
			{
				continue;
			}
			string text4 = FxFireClassify.DiffuseOf(xmlElement7);
			string text5 = FxFireClassify.Of(text4, FxFireClassify.HasLight(xmlElement7), FxFireClassify.HasModel(xmlElement7));
			if (!look.Layers.TryGetValue(text5, out FxFireLayer value) || value.Neutral)
			{
				continue;
			}
			string text6 = "mg_fire_" + text;
			if (text2.Length > 0)
			{
				XmlElement xmlElement8 = FxYptXml.Find(root, "EmitterRuleDictionary", text2);
				if (xmlElement8 != null)
				{
					XmlElement xmlElement9 = (XmlElement)xmlElement8.CloneNode(deep: true);
					string innerText = text6 + "_e" + num2.ToString(CultureInfo.InvariantCulture);
					xmlElement9.SelectSingleNode("Name").InnerText = innerText;
					TuneEmitter(xmlElement9, value);
					FxYptXml.DictNode(c.Doc, "EmitterRuleDictionary").AppendChild(xmlElement9);
					xmlNode.InnerText = innerText;
				}
			}
			XmlElement xmlElement10 = (XmlElement)xmlElement7.CloneNode(deep: true);
			string innerText2 = text6 + "_p" + num2.ToString(CultureInfo.InvariantCulture);
			xmlElement10.SelectSingleNode("Name").InnerText = innerText2;
			TuneParticle(c, xmlElement10, text4, text5, value);
			FxYptXml.DictNode(c.Doc, "ParticleRuleDictionary").AppendChild(xmlElement10);
			xmlNode2.InnerText = innerText2;
			TuneEventEvolutions(item2, value);
			if (value.Colour == null)
			{
				continue;
			}
			string[] array = new string[2] { "ColourTintMin", "ColourTintMax" };
			foreach (string xpath in array)
			{
				if (item2.SelectSingleNode(xpath) is XmlElement xmlElement11)
				{
					xmlElement11.SetAttribute("value", FxHitTuneBuilder.GreyArgb(xmlElement11.GetAttribute("value")));
				}
			}
		}
		return true;
	}

	private static void RewriteDonorRefs(BuildCtx c, XmlElement eff, (XmlDocument Doc, string Dir, int Index) d, int depth)
	{
		foreach (XmlElement item in eff.SelectNodes("EventEmitters/Item").OfType<XmlElement>())
		{
			if (item.SelectSingleNode("EmitterRule") is XmlElement xmlElement && xmlElement.InnerText.Length > 0)
			{
				xmlElement.InnerText = CopyDonorEntry(c, d, "EmitterRuleDictionary", xmlElement.InnerText, depth) ?? xmlElement.InnerText;
			}
			if (item.SelectSingleNode("ParticleRule") is XmlElement xmlElement2 && xmlElement2.InnerText.Length > 0)
			{
				xmlElement2.InnerText = CopyDonorEntry(c, d, "ParticleRuleDictionary", xmlElement2.InnerText, depth) ?? xmlElement2.InnerText;
			}
		}
	}

	private static string? CopyDonorEntry(BuildCtx c, (XmlDocument Doc, string Dir, int Index) d, string dict, string name, int depth)
	{
		string key = d.Index + ":" + dict + ":" + name;
		if (c.DonorNames.TryGetValue(key, out string value))
		{
			return value;
		}
		XmlElement xmlElement = FindCi(d.Doc.DocumentElement, dict, name);
		if (xmlElement == null)
		{
			return null;
		}
		string text = dict switch
		{
			"EffectRuleDictionary" => "x", 
			"ParticleRuleDictionary" => "p", 
			"EmitterRuleDictionary" => "e", 
			_ => "t", 
		};
		string text2 = "mg_fire_d" + d.Index.ToString(CultureInfo.InvariantCulture) + text + "_" + name;
		c.DonorNames[key] = text2;
		XmlElement xmlElement2 = (XmlElement)c.Doc.ImportNode(xmlElement, deep: true);
		xmlElement2.SelectSingleNode("Name").InnerText = text2;
		if (dict == "ParticleRuleDictionary")
		{
			foreach (XmlNode item in xmlElement2.SelectNodes(".//TextureName"))
			{
				if (item.InnerText.Length > 0)
				{
					item.InnerText = CopyDonorTexture(c, d, item.InnerText) ?? item.InnerText;
				}
			}
			foreach (XmlNode item2 in xmlElement2.SelectNodes("EffectSpawnerAtRatio/EffectRule | EffectSpawnerOnCollision/EffectRule"))
			{
				if (item2.InnerText.Length > 0 && depth + 1 < 3)
				{
					string text3 = CopyDonorEntry(c, d, "EffectRuleDictionary", item2.InnerText, depth + 1);
					if (text3 != null)
					{
						item2.InnerText = text3;
					}
				}
			}
		}
		if (dict == "EffectRuleDictionary")
		{
			RewriteDonorRefs(c, xmlElement2, d, depth);
			c.SpawnedCopies++;
		}
		FxYptXml.DictNode(c.Doc, dict).AppendChild(xmlElement2);
		return text2;
	}

	private static string? CopyDonorTexture(BuildCtx c, (XmlDocument Doc, string Dir, int Index) d, string name)
	{
		string key = d.Index + ":tex:" + name;
		if (c.DonorNames.TryGetValue(key, out string value))
		{
			return value;
		}
		XmlElement xmlElement = FindCi(d.Doc.DocumentElement, "TextureDictionary", name);
		if (xmlElement == null)
		{
			return null;
		}
		string text = Path.Combine(d.Dir, xmlElement.SelectSingleNode("FileName")?.InnerText ?? "");
		if (!File.Exists(text))
		{
			return null;
		}
		XmlElement xmlElement2 = FindCi(c.Root, "TextureDictionary", name);
		if (xmlElement2 != null)
		{
			string path = Path.Combine(c.Dir, xmlElement2.SelectSingleNode("FileName")?.InnerText ?? "");
			if (File.Exists(path) && FxSlotBuilder.Sha(File.ReadAllBytes(path)) == FxSlotBuilder.Sha(File.ReadAllBytes(text)))
			{
				c.DonorNames[key] = FxYptXml.NameOf(xmlElement2);
				return FxYptXml.NameOf(xmlElement2);
			}
		}
		string text2 = "mg_fire_d" + d.Index.ToString(CultureInfo.InvariantCulture) + "t_" + name;
		XmlElement xmlElement3 = (XmlElement)c.Doc.ImportNode(xmlElement, deep: true);
		xmlElement3.SelectSingleNode("Name").InnerText = text2;
		File.Copy(text, Path.Combine(c.Dir, text2 + ".dds"), overwrite: true);
		xmlElement3.SelectSingleNode("FileName").InnerText = text2 + ".dds";
		FxYptXml.DictNode(c.Doc, "TextureDictionary").AppendChild(xmlElement3);
		c.DonorNames[key] = text2;
		c.Report.DonorTextures[text2] = name;
		return text2;
	}

	private static void TuneEmitter(XmlElement em, FxFireLayer l)
	{
		Kfp("sizeScalar", l.Size, x: true, y: true, z: true);
		Kfp("spawnRateOverTime", l.Count, x: true, y: true, z: false);
		Kfp("spawnRateOverDist", l.Count, x: true, y: true, z: false);
		Kfp("particleLife", l.Life, x: true, y: true, z: false);
		void Kfp(string prop, double k, bool x, bool y, bool z)
		{
			if (Math.Abs(k - 1.0) < 1E-09)
			{
				return;
			}
			foreach (XmlElement item in em.SelectNodes("KeyframeProps/Item[Name='ptxEmitterRule:m_" + prop + "KFP']/Keyframes/Item/KeyframeValue"))
			{
				Scale(item, k, x, y, z);
			}
		}
	}

	private static void TuneEventEvolutions(XmlElement ev, FxFireLayer l)
	{
		foreach (XmlElement item in ev.SelectNodes("EvolutionList/EvolvedKeyframeProps/Item"))
		{
			string text = item.SelectSingleNode("Name")?.InnerText ?? "";
			bool flag = (item.SelectSingleNode("BlendMode") as XmlElement)?.GetAttribute("value") == "1";
			List<XmlElement> list = item.SelectNodes("Items/Item/Keyframes/Item/KeyframeValue").OfType<XmlElement>().ToList();
			if (!flag && (l.Colour == null || !IsColourKey(text)))
			{
				continue;
			}
			if (text.Equals("ptxEmitterRule:m_sizeScalarKFP", StringComparison.OrdinalIgnoreCase))
			{
				foreach (XmlElement item2 in list)
				{
					Scale(item2, l.Size, x: true, y: true, z: true);
				}
			}
			else if (text.Equals("ptxEmitterRule:m_spawnRateOverTimeKFP", StringComparison.OrdinalIgnoreCase) || text.Equals("ptxEmitterRule:m_spawnRateOverDistKFP", StringComparison.OrdinalIgnoreCase))
			{
				foreach (XmlElement item3 in list)
				{
					Scale(item3, l.Count, x: true, y: true, z: false);
				}
			}
			else if (text.Equals("ptxEmitterRule:m_particleLifeKFP", StringComparison.OrdinalIgnoreCase))
			{
				foreach (XmlElement item4 in list)
				{
					Scale(item4, l.Life, x: true, y: true, z: false);
				}
			}
			else
			{
				if (l.Colour == null || !IsColourKey(text))
				{
					continue;
				}
				var (r, g, b) = FxDoc.Rgb(l.Colour);
				foreach (XmlElement item5 in list)
				{
					if (flag)
					{
						FxHitTuneBuilder.Tint(item5, r, g, b);
					}
					else
					{
						Grey(item5);
					}
				}
			}
		}
	}

	private static bool IsColourKey(string name)
	{
		if (name.IndexOf("rgbaMin", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return name.IndexOf("rgbaMax", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		return true;
	}

	private static void TuneParticle(BuildCtx c, XmlElement particle, string? tex, string layerId, FxFireLayer l)
	{
		XmlNode xmlNode = FxControls.Behaviour(particle, "Colour");
		bool flag = l.Colour != null && xmlNode != null;
		if (flag)
		{
			bool flag2 = ((layerId == "smoke" || layerId == "debris") ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			(double R, double G, double B) tuple = FxDoc.Rgb(l.Colour);
			double item = tuple.R;
			double item2 = tuple.G;
			double item3 = tuple.B;
			List<XmlElement> list = FxControls.Keys(xmlNode, "RGBAMinKFP").Concat(FxControls.Keys(xmlNode, "RGBAMaxKFP")).ToList();
			double num = list.Select((XmlElement kv) => Math.Max(Num(kv, "x", 0.0), Math.Max(Num(kv, "y", 0.0), Num(kv, "z", 0.0)))).DefaultIfEmpty(0.0).Max();
			if (num < 1E-06)
			{
				num = 1.0;
			}
			foreach (XmlElement item4 in list)
			{
				double num2 = Math.Max(Num(item4, "x", 0.0), Math.Max(Num(item4, "y", 0.0), Num(item4, "z", 0.0))) / num;
				item4.SetAttribute("x", FxControls.F(item * num2));
				item4.SetAttribute("y", FxControls.F(item2 * num2));
				item4.SetAttribute("z", FxControls.F(item3 * num2));
			}
		}
		else if (l.Colour != null)
		{
			if (tex != null && FxFireClassify.IsColouredSheet(tex))
			{
				string text = GreyCopy(c, tex);
				if (text != null)
				{
					foreach (XmlNode item5 in particle.SelectNodes(".//TextureName"))
					{
						if (string.Equals(item5.InnerText, tex, StringComparison.OrdinalIgnoreCase))
						{
							item5.InnerText = text;
						}
					}
				}
			}
			if (xmlNode != null)
			{
				var (r, g, b) = FxDoc.Rgb(l.Colour);
				foreach (XmlElement item6 in FxControls.Keys(xmlNode, "RGBAMinKFP").Concat(FxControls.Keys(xmlNode, "RGBAMaxKFP")))
				{
					FxHitTuneBuilder.Tint(item6, r, g, b);
				}
			}
		}
		if (Math.Abs(l.Brightness - 1.0) > 1E-09 && xmlNode != null)
		{
			List<XmlElement> list2 = FxControls.Keys(xmlNode, "EmissiveIntensityKFP").ToList();
			if (list2.Any((XmlElement kv) => Math.Max(Num(kv, "x", 0.0), Num(kv, "y", 0.0)) > 1E-06))
			{
				foreach (XmlElement item7 in list2)
				{
					Scale(item7, l.Brightness, x: true, y: true, z: false);
				}
			}
			else
			{
				foreach (XmlElement item8 in FxControls.Keys(xmlNode, "RGBAMinKFP").Concat(FxControls.Keys(xmlNode, "RGBAMaxKFP")))
				{
					string[] array = new string[3] { "x", "y", "z" };
					foreach (string text2 in array)
					{
						item8.SetAttribute(text2, FxControls.F(Math.Min(1.0, Num(item8, text2, 0.0) * l.Brightness)));
					}
				}
			}
		}
		XmlNode xmlNode3 = FxControls.Behaviour(particle, "Light");
		if (xmlNode3 == null)
		{
			return;
		}
		if (l.Colour != null)
		{
			var (r2, g2, b2) = FxDoc.Rgb(l.Colour);
			foreach (XmlElement item9 in FxControls.Keys(xmlNode3, "RGBMinKFP").Concat(FxControls.Keys(xmlNode3, "RGBMaxKFP")))
			{
				FxHitTuneBuilder.Tint(item9, r2, g2, b2);
			}
		}
		if (Math.Abs(l.Brightness - 1.0) > 1E-09)
		{
			foreach (XmlElement item10 in FxControls.Keys(xmlNode3, "IntensityKFP"))
			{
				Scale(item10, l.Brightness, x: true, y: true, z: false);
			}
		}
		if (!(Math.Abs(l.Size - 1.0) > 1E-09))
		{
			return;
		}
		foreach (XmlElement item11 in FxControls.Keys(xmlNode3, "RangeKFP"))
		{
			Scale(item11, l.Size, x: true, y: true, z: false);
		}
	}

	private static string? GreyCopy(BuildCtx c, string tex)
	{
		string text = "mg_fire_g_" + tex.ToLowerInvariant();
		if (c.Report.Greys.ContainsKey(text))
		{
			return text;
		}
		XmlElement xmlElement = FindCi(c.Root, "TextureDictionary", tex);
		if (xmlElement == null)
		{
			return null;
		}
		string path = Path.Combine(c.Dir, xmlElement.SelectSingleNode("FileName")?.InnerText ?? "");
		if (!File.Exists(path))
		{
			return null;
		}
		byte[] array = FxDdsGrey.Grey(File.ReadAllBytes(path));
		if (array == null)
		{
			return null;
		}
		File.WriteAllBytes(Path.Combine(c.Dir, text + ".dds"), array);
		XmlElement xmlElement2 = (XmlElement)xmlElement.CloneNode(deep: true);
		xmlElement2.SelectSingleNode("Name").InnerText = text;
		xmlElement2.SelectSingleNode("FileName").InnerText = text + ".dds";
		FxYptXml.DictNode(c.Doc, "TextureDictionary").AppendChild(xmlElement2);
		c.Report.Greys[text] = FxYptXml.NameOf(xmlElement);
		return text;
	}

	private static XmlElement? FindCi(XmlElement root, string dict, string name)
	{
		return FxYptXml.Find(root, dict, name) ?? FxYptXml.Items(root, dict).FirstOrDefault((XmlElement i) => string.Equals(FxYptXml.NameOf(i), name, StringComparison.OrdinalIgnoreCase));
	}

	private static void Grey(XmlElement kv)
	{
		double v = Math.Max(Num(kv, "x", 0.0), Math.Max(Num(kv, "y", 0.0), Num(kv, "z", 0.0)));
		kv.SetAttribute("x", FxControls.F(v));
		kv.SetAttribute("y", FxControls.F(v));
		kv.SetAttribute("z", FxControls.F(v));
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

	private static void SaveCache(string file, byte[] data, FxFireReport rep, string dir)
	{
		try
		{
			Directory.CreateDirectory(dir);
			IEnumerable<string> contents = rep.Built.Select((string b) => "b\t" + b).Concat(rep.Missing.Select((string m) => "m\t" + m)).Concat(rep.Greys.Select((KeyValuePair<string, string> g) => "g\t" + g.Key + "\t" + g.Value))
				.Concat(rep.DonorTextures.Select((KeyValuePair<string, string> g) => "d\t" + g.Key + "\t" + g.Value));
			File.WriteAllBytes(file + ".tmp", data);
			File.Move(file + ".tmp", file, overwrite: true);
			File.WriteAllLines(file + ".txt", contents);
			foreach (FileInfo item in (from f in new DirectoryInfo(dir).EnumerateFiles("fire_*.ypt")
				orderby f.LastWriteTimeUtc descending
				select f).Skip(8))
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
			Console.WriteLine("[FxFire] кеш не записан: " + ex.Message);
		}
	}

	private static void ReadReport(IEnumerable<string> lines, FxFireReport rep)
	{
		foreach (string line in lines)
		{
			string[] array = line.Split('\t');
			if (array.Length < 2)
			{
				continue;
			}
			switch (array[0])
			{
			case "b":
				rep.Built.Add(array[1]);
				break;
			case "m":
				rep.Missing.Add(array[1]);
				break;
			case "g":
				if (array.Length > 2)
				{
					rep.Greys[array[1]] = array[2];
				}
				break;
			case "d":
				if (array.Length > 2)
				{
					rep.DonorTextures[array[1]] = array[2];
				}
				break;
			}
		}
	}
}
