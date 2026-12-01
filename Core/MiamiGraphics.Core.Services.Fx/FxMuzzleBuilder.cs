using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxMuzzleBuilder
{
	public const string Prefix = "mg_muz_";

	public const string GreyPrefix = "mg_muz_g_";

	public const string CodeVersion = "fxmuz-1";

	public const int CacheLimit = 8;

	public static bool IsMuzzleEntry(string name)
	{
		return FxMuzzleDesire.IsMuzzleEntry(name);
	}

	public static string OrdersHash(IReadOnlyList<FxMuzzleOrder> orders)
	{
		StringBuilder stringBuilder = new StringBuilder("fxmuz-1");
		foreach (FxMuzzleOrder item in orders.OrderBy((FxMuzzleOrder o) => o.Name, StringComparer.Ordinal))
		{
			stringBuilder.Append('|').Append(item.Name).Append('=')
				.Append(item.Donor)
				.Append(':')
				.Append(item.Key);
		}
		return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString()))).ToLowerInvariant().Substring(0, 16);
	}

	public static byte[] Build(byte[] baseCore, IReadOnlyList<FxMuzzleOrder> orders, string? cacheDir, string where, out FxMuzzleReport report)
	{
		report = new FxMuzzleReport();
		if (FxYptXml.ResourceVersion(baseCore) != 68)
		{
			throw new FxException("needLegacy");
		}
		if (orders.Count == 0 && !FxYptXml.EffectNames(baseCore).Any(IsMuzzleEntry))
		{
			report.Unchanged = true;
			return baseCore;
		}
		string text = null;
		if (cacheDir != null)
		{
			text = Path.Combine(cacheDir, "muz_" + FxSlotBuilder.Sha(baseCore).Substring(0, 16).ToLowerInvariant() + "_" + OrdersHash(orders) + ".ypt");
			if (File.Exists(text) && File.Exists(text + ".txt"))
			{
				try
				{
					byte[] array = File.ReadAllBytes(text);
					if (FxYptXml.ResourceVersion(array) == 68)
					{
						File.SetLastWriteTimeUtc(text, DateTime.UtcNow);
						report.FromCache = true;
						string[] array2 = File.ReadAllLines(text + ".txt");
						for (int i = 0; i < array2.Length; i++)
						{
							string[] array3 = array2[i].Split('\t');
							if (array3.Length >= 2 && array3[0] == "b")
							{
								report.Built.Add(array3[1]);
							}
							else if (array3.Length >= 2 && array3[0] == "m")
							{
								report.Missing.Add(array3[1]);
							}
							else if (array3.Length >= 3 && array3[0] == "g")
							{
								report.Greys[array3[1]] = array3[2];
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
		string text2 = Path.Combine(Path.GetTempPath(), "mg_fxmuz_" + Guid.NewGuid().ToString("N"));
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
			XmlElement root = xmlDocument.DocumentElement;
			report.Stripped = Strip(xmlDocument, where);
			int num = FxYptXml.Dicts.Sum((string d) => FxYptXml.Items(root, d).Count);
			int count = FxYptXml.Items(root, "EffectRuleDictionary").Count;
			foreach (FxMuzzleOrder order in orders)
			{
				if (TuneXml(xmlDocument, order, text3, report.Greys))
				{
					report.Built.Add(order.Name);
				}
				else
				{
					report.Missing.Add(order.Donor);
				}
			}
			report.Records = FxYptXml.Dicts.Sum((string d) => FxYptXml.Items(root, d).Count) - num;
			byte[] array4;
			try
			{
				array4 = FxYptXml.Build(xmlDocument, text3);
			}
			catch (Exception ex2)
			{
				throw new FxException("slotCheck", ("what", "mg_muz: " + ex2.Message));
			}
			if (FxYptXml.ResourceVersion(array4) != 68)
			{
				throw new FxException("slotCheck", ("what", "mg_muz: версия ресурса не 68"));
			}
			XmlDocument xmlDocument2;
			try
			{
				xmlDocument2 = FxYptXml.Export(array4, dir, "итог", new TracerGraftService.Report());
			}
			catch (Exception ex3)
			{
				throw new FxException("slotCheck", ("what", "mg_muz: CodeWalker не перечитал итог: " + ex3.Message));
			}
			XmlElement documentElement = xmlDocument2.DocumentElement;
			int count2 = FxYptXml.Items(documentElement, "EffectRuleDictionary").Count;
			if (count2 != count + report.Built.Count)
			{
				throw new FxException("slotCheck", ("what", $"mg_muz: правил эффектов {count2}, ждали {count + report.Built.Count}"));
			}
			foreach (string item in report.Built)
			{
				if (FxYptXml.Find(documentElement, "EffectRuleDictionary", item) == null)
				{
					throw new FxException("slotCheck", ("what", item + " нет в итоге"));
				}
			}
			foreach (string key in report.Greys.Keys)
			{
				if (FxYptXml.Find(documentElement, "TextureDictionary", key) == null)
				{
					throw new FxException("slotCheck", ("what", "лист " + key + " нет в итоге"));
				}
			}
			if (text != null)
			{
				SaveCache(text, array4, cacheDir, report);
			}
			Console.WriteLine($"[FxMuzzle] {where}: копий {report.Built.Count}, записей {report.Records}, серых листов {report.Greys.Count}, снято прошлых {report.Stripped}" + ((report.Missing.Count > 0) ? (", нет в ядре: " + string.Join(", ", report.Missing.Distinct())) : ""));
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
			where !IsMuzzleEntry(FxYptXml.NameOf(i))
			select i)
		{
			foreach (XmlNode item2 in item.SelectNodes("EventEmitters/Item/EmitterRule | EventEmitters/Item/ParticleRule"))
			{
				if (IsMuzzleEntry(item2.InnerText))
				{
					throw new FxException("foreignSlot", ("name", FxYptXml.NameOf(item)), ("where", where));
				}
			}
		}
		foreach (XmlElement item3 in from i in FxYptXml.Items(documentElement, "ParticleRuleDictionary")
			where !IsMuzzleEntry(FxYptXml.NameOf(i))
			select i)
		{
			foreach (XmlNode item4 in item3.SelectNodes("EffectSpawnerAtRatio/EffectRule | EffectSpawnerOnCollision/EffectRule"))
			{
				if (IsMuzzleEntry(item4.InnerText))
				{
					throw new FxException("foreignSlot", ("name", FxYptXml.NameOf(item3)), ("where", where));
				}
			}
			foreach (XmlNode item5 in item3.SelectNodes(".//TextureName"))
			{
				if (IsMuzzleEntry(item5.InnerText))
				{
					throw new FxException("foreignSlot", ("name", FxYptXml.NameOf(item3)), ("where", where));
				}
			}
		}
		int num = 0;
		string[] dicts = FxYptXml.Dicts;
		foreach (string dict in dicts)
		{
			foreach (XmlElement item6 in FxYptXml.Items(documentElement, dict))
			{
				if (IsMuzzleEntry(FxYptXml.NameOf(item6)))
				{
					item6.ParentNode.RemoveChild(item6);
					num++;
				}
			}
		}
		return num;
	}

	internal static bool TuneXml(XmlDocument doc, FxMuzzleOrder o, string? texDir, IDictionary<string, string> greys)
	{
		XmlElement documentElement = doc.DocumentElement;
		XmlElement xmlElement = FindCi(documentElement, "EffectRuleDictionary", o.Donor);
		if (xmlElement == null)
		{
			return false;
		}
		XmlElement xmlElement2 = (XmlElement)xmlElement.CloneNode(deep: true);
		xmlElement2.SelectSingleNode("Name").InnerText = o.Name;
		bool flag = o.Kind == "smoke";
		int num = 0;
		foreach (XmlElement item in xmlElement2.SelectNodes("EventEmitters/Item").OfType<XmlElement>())
		{
			int num2 = num++;
			XmlNode xmlNode = item.SelectSingleNode("EmitterRule");
			XmlNode xmlNode2 = item.SelectSingleNode("ParticleRule");
			string text = xmlNode?.InnerText ?? "";
			string text2 = xmlNode2?.InnerText ?? "";
			if (text.Length > 0)
			{
				XmlElement xmlElement3 = FindCi(documentElement, "EmitterRuleDictionary", text);
				if (xmlElement3 != null)
				{
					XmlElement xmlElement4 = (XmlElement)xmlElement3.CloneNode(deep: true);
					string innerText = o.Name + "_e" + num2.ToString(CultureInfo.InvariantCulture);
					xmlElement4.SelectSingleNode("Name").InnerText = innerText;
					TuneEmitter(xmlElement4, o);
					FxYptXml.DictNode(doc, "EmitterRuleDictionary").AppendChild(xmlElement4);
					xmlNode.InnerText = innerText;
				}
			}
			if (text2.Length > 0)
			{
				XmlElement xmlElement5 = FindCi(documentElement, "ParticleRuleDictionary", text2);
				if (xmlElement5 != null)
				{
					XmlElement xmlElement6 = (XmlElement)xmlElement5.CloneNode(deep: true);
					string innerText2 = o.Name + "_p" + num2.ToString(CultureInfo.InvariantCulture);
					xmlElement6.SelectSingleNode("Name").InnerText = innerText2;
					if (o.Colour != null)
					{
						if (flag)
						{
							SmokeColour(xmlElement6, o.Colour);
						}
						else
						{
							FlashColour(xmlElement6, o.Colour);
							if (texDir != null)
							{
								string text3 = FxFireClassify.DiffuseOf(xmlElement6);
								if (text3 != null && FxFireClassify.IsColouredSheet(text3))
								{
									string text4 = GreyCopy(doc, texDir, text3, greys);
									if (text4 != null)
									{
										foreach (XmlNode item2 in xmlElement6.SelectNodes(".//TextureName"))
										{
											if (string.Equals(item2.InnerText, text3, StringComparison.OrdinalIgnoreCase))
											{
												item2.InnerText = text4;
											}
										}
									}
								}
							}
						}
					}
					FxYptXml.DictNode(doc, "ParticleRuleDictionary").AppendChild(xmlElement6);
					xmlNode2.InnerText = innerText2;
				}
			}
			TuneEventEvolutions(item, o);
			if (o.Colour == null)
			{
				continue;
			}
			string[] array = new string[2] { "ColourTintMin", "ColourTintMax" };
			foreach (string xpath in array)
			{
				if (item.SelectSingleNode(xpath) is XmlElement xmlElement7)
				{
					xmlElement7.SetAttribute("value", FxHitTuneBuilder.GreyArgb(xmlElement7.GetAttribute("value")));
				}
			}
		}
		FxYptXml.DictNode(doc, "EffectRuleDictionary").AppendChild(xmlElement2);
		return true;
	}

	private static void TuneEmitter(XmlElement em, FxMuzzleOrder o)
	{
		Kfp("sizeScalar", o.Size, x: true, y: true, z: true);
		Kfp("spawnRateOverTime", o.Count, x: true, y: true, z: false);
		Kfp("spawnRateOverDist", o.Count, x: true, y: true, z: false);
		Kfp("speedScalar", o.Speed, x: true, y: true, z: false);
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

	private static void TuneEventEvolutions(XmlElement ev, FxMuzzleOrder o)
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
					Scale(item2, o.Size, x: true, y: true, z: true);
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
					Scale(item3, o.Count, x: true, y: true, z: false);
				}
			}
			else if (text.Equals("ptxEmitterRule:m_speedScalarKFP", StringComparison.OrdinalIgnoreCase))
			{
				if (!flag)
				{
					continue;
				}
				foreach (XmlElement item4 in list)
				{
					Scale(item4, o.Speed, x: true, y: true, z: false);
				}
			}
			else
			{
				if (o.Colour == null || (text.IndexOf("rgbaMin", StringComparison.OrdinalIgnoreCase) < 0 && text.IndexOf("rgbaMax", StringComparison.OrdinalIgnoreCase) < 0))
				{
					continue;
				}
				var (r, g, b) = FxDoc.Rgb(o.Colour);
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

	private static void FlashColour(XmlElement particle, string colour)
	{
		(double R, double G, double B) tuple = FxDoc.Rgb(colour);
		double item = tuple.R;
		double item2 = tuple.G;
		double item3 = tuple.B;
		XmlNode xmlNode = FxControls.Behaviour(particle, "Colour");
		if (xmlNode != null)
		{
			foreach (XmlElement item4 in FxControls.Keys(xmlNode, "RGBAMinKFP").Concat(FxControls.Keys(xmlNode, "RGBAMaxKFP")))
			{
				FxHitTuneBuilder.Tint(item4, item, item2, item3);
			}
		}
		XmlNode xmlNode2 = FxControls.Behaviour(particle, "Light");
		if (xmlNode2 == null)
		{
			return;
		}
		foreach (XmlElement item5 in FxControls.Keys(xmlNode2, "RGBMinKFP").Concat(FxControls.Keys(xmlNode2, "RGBMaxKFP")))
		{
			FxHitTuneBuilder.Tint(item5, item, item2, item3);
		}
	}

	private static void SmokeColour(XmlElement particle, string colour)
	{
		XmlNode xmlNode = FxControls.Behaviour(particle, "Colour");
		if (xmlNode == null)
		{
			return;
		}
		(double R, double G, double B) tuple = FxDoc.Rgb(colour);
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

	private static string? GreyCopy(XmlDocument doc, string dir, string tex, IDictionary<string, string> greys)
	{
		string text = "mg_muz_g_" + tex.ToLowerInvariant();
		if (greys.ContainsKey(text))
		{
			return text;
		}
		XmlElement xmlElement = FindCi(doc.DocumentElement, "TextureDictionary", tex);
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

	private static void SaveCache(string file, byte[] data, string dir, FxMuzzleReport rep)
	{
		try
		{
			Directory.CreateDirectory(dir);
			File.WriteAllBytes(file + ".tmp", data);
			File.Move(file + ".tmp", file, overwrite: true);
			File.WriteAllLines(file + ".txt", rep.Built.Select((string b) => "b\t" + b).Concat(rep.Missing.Select((string m) => "m\t" + m)).Concat(rep.Greys.Select((KeyValuePair<string, string> g) => "g\t" + g.Key + "\t" + g.Value)));
			foreach (FileInfo item in (from f in new DirectoryInfo(dir).EnumerateFiles("muz_*.ypt")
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
			Console.WriteLine("[FxMuzzle] кеш не записан: " + ex.Message);
		}
	}
}
