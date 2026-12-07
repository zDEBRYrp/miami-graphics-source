using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxSlotBuilder
{
	public const string CodeVersion = "fxslot-4";

	public const int CacheLimit = 12;

	private const double Tolerance = 1E-05;

	public const bool OverrideVanillaTracers = false;

	public const bool BaseWeaponsViaVanilla = true;

	public static bool IsSlotEntry(string name)
	{
		return name.StartsWith("mg_tracer", StringComparison.OrdinalIgnoreCase);
	}

	public static string SlotsHash(IReadOnlyList<FxSlot> slots, FxSlotOptions opt)
	{
		StringBuilder stringBuilder = new StringBuilder("fxslot-4");
		stringBuilder.Append(opt.Lab ? "|lab" : "").Append(opt.OwnHiddenAllowed ? "|own" : "");
		foreach (FxSlot slot in slots)
		{
			FxLook look = slot.Look;
			FxLook item = new FxLook
			{
				Base = look.Base,
				Colour = look.Colour,
				Thickness = look.Thickness,
				Brightness = look.Brightness,
				Smoke = look.Smoke,
				OwnHidden = (opt.OwnHiddenAllowed ? look.OwnHidden : null),
				Length = look.Length,
				Gradient = look.Gradient,
				Alpha = look.Alpha,
				Flicker = look.Flicker
			};
			FxDoc d = new FxDoc
			{
				Tracers = new FxTracersPart
				{
					Looks = { item }
				}
			};
			stringBuilder.Append('|').Append(slot.Name).Append('=')
				.Append(FxDoc.CanonicalJson(d));
			if (slot.Overrides.Count > 0)
			{
				stringBuilder.Append("|ov=").Append(string.Join(",", slot.Overrides));
			}
		}
		return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString()))).ToLowerInvariant().Substring(0, 16);
	}

	public static byte[] Build(byte[] baseCore, byte[]? donorCore, IReadOnlyList<FxSlot> slots, FxSlotOptions opt, out FxSlotReport report)
	{
		report = new FxSlotReport
		{
			Slots = slots.Count
		};
		if (FxYptXml.ResourceVersion(baseCore) != 68)
		{
			throw new FxException("needLegacy");
		}
		string text = null;
		if (opt.CacheDir != null)
		{
			string text2 = Sha16(baseCore) + "_" + ((donorCore != null) ? Sha16(donorCore) : "base") + "_" + SlotsHash(slots, opt);
			text = Path.Combine(opt.CacheDir, text2 + ".ypt");
			if (File.Exists(text))
			{
				try
				{
					byte[] array = File.ReadAllBytes(text);
					if (FxYptXml.ResourceVersion(array) == 68)
					{
						File.SetLastWriteTimeUtc(text, DateTime.UtcNow);
						report.FromCache = true;
						report.ResultSha = Sha(array);
						return array;
					}
				}
				catch
				{
				}
			}
		}
		string text3 = Path.Combine(Path.GetTempPath(), "mg_fxslot_" + Guid.NewGuid().ToString("N"));
		string text4 = Path.Combine(text3, "base");
		string dirB = Path.Combine(text3, "donor");
		string text5 = Path.Combine(text3, "check");
		List<string> notes;
		XmlDocument cleanDoc;
		bool cleanTried;
		try
		{
			TracerGraftService.Report report2 = new TracerGraftService.Report();
			XmlDocument xmlDocument;
			try
			{
				xmlDocument = FxYptXml.Export(baseCore, text4, "база", report2);
			}
			catch (Exception ex)
			{
				throw new FxException("coreUnreadable", ("where", opt.Where), ("message", ex.Message));
			}
			report.Notes.AddRange(report2.TextureFixes);
			XmlElement documentElement = xmlDocument.DocumentElement;
			report.BaseTracerStubbed = IsStubbed(documentElement, "ptfx_bullet_tracer");
			notes = report.Notes;
			cleanDoc = null;
			cleanTried = false;
			report.Stripped = Strip(xmlDocument, opt.Where, Clean, out List<string> restored);
			if (restored.Count > 0)
			{
				report.Notes.Add("стандартные эффекты с прошлой установки вернули из чистого ядра: " + string.Join(", ", restored));
			}
			FxCoreDigest fxCoreDigest = FxCoreDigest.Compute(xmlDocument, text4);
			report.ForeignEntries = fxCoreDigest.Count;
			if (slots.Count == 0 && report.Stripped == 0 && restored.Count == 0)
			{
				report.Unchanged = true;
				report.ResultSha = Sha(baseCore);
				return baseCore;
			}
			XmlDocument xmlDocument2 = null;
			string path = dirB;
			if (slots.Count > 0)
			{
				XmlDocument xmlDocument3 = Clean();
				if (xmlDocument3 != null)
				{
					if (DonorUsable(xmlDocument3, dirB, slots, out string why))
					{
						xmlDocument2 = xmlDocument3;
					}
					else
					{
						report.Notes.Add("чистое ядро не годится в основу: " + why);
					}
				}
				if (xmlDocument2 == null)
				{
					if (!DonorUsable(xmlDocument, text4, slots, out string why2))
					{
						throw new FxException("noDonor", ("where", opt.Where), ("why", why2));
					}
					xmlDocument2 = xmlDocument;
					path = text4;
					report.DonorFromBase = true;
				}
			}
			IReadOnlyList<string> readOnlyList = FxControls.SlotSourceTextures(slots.Select((FxSlot s) => s.Look.Base));
			int count = FxYptXml.Items(documentElement, "EffectRuleDictionary").Count;
			int count2 = FxYptXml.Items(documentElement, "TextureDictionary").Count;
			List<(string, XmlElement)> list = new List<(string, XmlElement)>();
			HashSet<string> overridden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			if (slots.Count > 0)
			{
				XmlElement documentElement2 = xmlDocument2.DocumentElement;
				foreach (FxSlot slot in slots)
				{
					Clone(xmlDocument, documentElement2, slot, opt, list);
				}
				foreach (FxSlot slot2 in slots)
				{
					XmlElement xmlElement = FxYptXml.Find(documentElement, "EffectRuleDictionary", slot2.Name);
					if (xmlElement == null)
					{
						continue;
					}
					foreach (string @override in slot2.Overrides)
					{
						XmlElement xmlElement2 = FxYptXml.Find(documentElement, "EffectRuleDictionary", @override);
						if (xmlElement2 != null)
						{
							XmlElement xmlElement3 = (XmlElement)xmlElement.CloneNode(deep: true);
							xmlElement3.SelectSingleNode("Name").InnerText = @override;
							xmlElement2.ParentNode.ReplaceChild(xmlElement3, xmlElement2);
							overridden.Add(@override);
						}
					}
				}
				foreach (string item3 in readOnlyList)
				{
					string text6 = FxControls.SlotTextureOf(item3);
					XmlElement xmlElement4 = FxYptXml.Find(documentElement2, "TextureDictionary", item3);
					XmlElement xmlElement5 = (XmlElement)xmlDocument.ImportNode(xmlElement4, deep: true);
					xmlElement5.SelectSingleNode("Name").InnerText = text6;
					string sourceFileName = Path.Combine(path, xmlElement4.SelectSingleNode("FileName").InnerText);
					string text7 = text6 + ".dds";
					File.Copy(sourceFileName, Path.Combine(text4, text7), overwrite: true);
					xmlElement5.SelectSingleNode("FileName").InnerText = text7;
					FxYptXml.DictNode(xmlDocument, "TextureDictionary").AppendChild(xmlElement5);
					list.Add(("TextureDictionary", (XmlElement)xmlElement5.CloneNode(deep: true)));
				}
			}
			byte[] array2;
			try
			{
				array2 = FxYptXml.Build(xmlDocument, text4);
			}
			catch (Exception ex2)
			{
				throw new FxException("slotCheck", ("what", "сборка: " + ex2.Message));
			}
			if (FxYptXml.ResourceVersion(array2) != 68)
			{
				throw new FxException("slotCheck", ("what", "версия ресурса не 68"));
			}
			XmlDocument xmlDocument4;
			try
			{
				xmlDocument4 = FxYptXml.Export(array2, text5, "итог", new TracerGraftService.Report());
			}
			catch (Exception ex3)
			{
				throw new FxException("slotCheck", ("what", "CodeWalker не перечитал итог: " + ex3.Message));
			}
			XmlElement documentElement3 = xmlDocument4.DocumentElement;
			int count3 = FxYptXml.Items(documentElement3, "EffectRuleDictionary").Count;
			int count4 = FxYptXml.Items(documentElement3, "TextureDictionary").Count;
			if (count3 != count + slots.Count)
			{
				throw new FxException("slotCheck", ("what", $"правил эффектов {count3}, ждали {count + slots.Count}"));
			}
			int num = count2 + ((slots.Count > 0) ? readOnlyList.Count : 0);
			if (count4 != num)
			{
				throw new FxException("slotCheck", ("what", $"текстур {count4}, ждали {num}"));
			}
			foreach (var item4 in list)
			{
				string item = item4.Item1;
				XmlElement item2 = item4.Item2;
				string text8 = FxYptXml.NameOf(item2);
				XmlElement xmlElement6 = FxYptXml.Find(documentElement3, item, text8);
				if (xmlElement6 == null)
				{
					throw new FxException("slotCheck", ("what", text8 + " нет в итоге"));
				}
				string where;
				if (item == "TextureDictionary")
				{
					byte[] array3 = File.ReadAllBytes(Path.Combine(text4, item2.SelectSingleNode("FileName").InnerText));
					string path2 = Path.Combine(text5, xmlElement6.SelectSingleNode("FileName")?.InnerText ?? "");
					if (!File.Exists(path2) || !array3.AsSpan().SequenceEqual(File.ReadAllBytes(path2)))
					{
						throw new FxException("slotCheck", ("what", "текстура " + text8 + " не та"));
					}
				}
				else if (!Same(item2, xmlElement6, out where))
				{
					throw new FxException("slotCheck", ("what", text8 + ": " + where));
				}
			}
			FxCoreDigest actual = FxCoreDigest.Compute(xmlDocument4, text5);
			List<string> list2 = (from d in FxCoreDigest.Diff(fxCoreDigest, actual, int.MaxValue)
				where !overridden.Any((string n) => d.StartsWith(n + " ", StringComparison.OrdinalIgnoreCase) || d.Contains("/" + n + " ", StringComparison.OrdinalIgnoreCase) || d.Contains(":" + n + " ", StringComparison.OrdinalIgnoreCase))
				select d).Take(12).ToList();
			if (list2.Count > 0)
			{
				throw new FxException("slotCheck", ("what", "чужие записи изменились: " + string.Join(", ", list2)));
			}
			report.ResultSha = Sha(array2);
			if (text != null)
			{
				SaveCache(text, array2, opt.CacheDir);
			}
			Console.WriteLine($"[FxSlots] {opt.Where}: слотов {slots.Count}, снято прошлых {report.Stripped}, чужих записей {fxCoreDigest.Count} без изменений" + ((overridden.Count > 0) ? (", стандартные заменены: " + string.Join(", ", overridden)) : "") + (report.DonorFromBase ? ", основа из самой сборки" : ""));
			return array2;
		}
		finally
		{
			try
			{
				Directory.Delete(text3, recursive: true);
			}
			catch
			{
			}
		}
		XmlDocument? Clean()
		{
			if (cleanTried)
			{
				return cleanDoc;
			}
			cleanTried = true;
			if (donorCore == null)
			{
				return null;
			}
			try
			{
				cleanDoc = FxYptXml.Export(donorCore, dirB, "донор", new TracerGraftService.Report());
			}
			catch (Exception ex4)
			{
				notes.Add("чистое ядро не разобралось: " + ex4.Message);
			}
			return cleanDoc;
		}
	}

	private static int Strip(XmlDocument doc, string where, Func<XmlDocument?> clean, out List<string> restored)
	{
		restored = new List<string>();
		XmlElement documentElement = doc.DocumentElement;
		foreach (XmlElement item in (from i in FxYptXml.Items(documentElement, "EffectRuleDictionary")
			where !IsSlotEntry(FxYptXml.NameOf(i))
			select i).ToList())
		{
			bool flag = false;
			foreach (XmlNode item2 in item.SelectNodes("EventEmitters/Item/EmitterRule | EventEmitters/Item/ParticleRule"))
			{
				if (IsSlotEntry(item2.InnerText))
				{
					flag = true;
					break;
				}
			}
			if (flag)
			{
				string text = FxYptXml.NameOf(item);
				XmlElement xmlElement = RestorableFromClean(documentElement, clean(), text);
				if (xmlElement == null)
				{
					throw new FxException("foreignSlot", ("name", text), ("where", where));
				}
				item.ParentNode.ReplaceChild(doc.ImportNode(xmlElement, deep: true), item);
				restored.Add(text);
			}
		}
		foreach (XmlElement item3 in from i in FxYptXml.Items(documentElement, "ParticleRuleDictionary")
			where !IsSlotEntry(FxYptXml.NameOf(i))
			select i)
		{
			foreach (XmlNode item4 in item3.SelectNodes(".//TextureName | EffectSpawnerAtRatio/EffectRule | EffectSpawnerOnCollision/EffectRule"))
			{
				if (IsSlotEntry(item4.InnerText))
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
				if (IsSlotEntry(FxYptXml.NameOf(item5)))
				{
					item5.ParentNode.RemoveChild(item5);
					num++;
				}
			}
		}
		return num;
	}

	private static XmlElement? RestorableFromClean(XmlElement baseRoot, XmlDocument? clean, string name)
	{
		if (clean == null)
		{
			return null;
		}
		XmlElement xmlElement = FxYptXml.Find(clean.DocumentElement, "EffectRuleDictionary", name);
		if (xmlElement == null)
		{
			return null;
		}
		foreach (XmlNode item in xmlElement.SelectNodes("EventEmitters/Item"))
		{
			string text = item.SelectSingleNode("EmitterRule")?.InnerText ?? "";
			string text2 = item.SelectSingleNode("ParticleRule")?.InnerText ?? "";
			if (IsSlotEntry(text) || IsSlotEntry(text2))
			{
				return null;
			}
			if (text.Length > 0 && FxYptXml.Find(baseRoot, "EmitterRuleDictionary", text) == null)
			{
				return null;
			}
			if (text2.Length > 0 && FxYptXml.Find(baseRoot, "ParticleRuleDictionary", text2) == null)
			{
				return null;
			}
		}
		return xmlElement;
	}

	private static bool IsStubbed(XmlElement root, string texture)
	{
		XmlElement xmlElement = FxYptXml.Find(root, "TextureDictionary", texture);
		if (xmlElement == null)
		{
			return false;
		}
		int width = AttrInt(xmlElement, "Width");
		int height = AttrInt(xmlElement, "Height");
		return CoreYptTexturePatcher.IsStubSize(width, height);
	}

	private static int AttrInt(XmlNode n, string child)
	{
		if (!int.TryParse((n.SelectSingleNode(child) as XmlElement)?.GetAttribute("value"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return 0;
		}
		return result;
	}

	private static bool DonorUsable(XmlDocument d, string dir, IReadOnlyList<FxSlot> slots, out string why)
	{
		XmlElement documentElement = d.DocumentElement;
		foreach (string item in slots.Select((FxSlot s) => s.Donor).Distinct())
		{
			XmlElement xmlElement = FxYptXml.Find(documentElement, "EffectRuleDictionary", item);
			if (xmlElement == null)
			{
				why = "нет " + item;
				return false;
			}
			foreach (XmlNode item2 in xmlElement.SelectNodes("EventEmitters/Item"))
			{
				string text = item2.SelectSingleNode("EmitterRule")?.InnerText ?? "";
				string text2 = item2.SelectSingleNode("ParticleRule")?.InnerText ?? "";
				if (text.Length > 0 && FxYptXml.Find(documentElement, "EmitterRuleDictionary", text) == null)
				{
					why = "нет излучателя " + text;
					return false;
				}
				if (text2.Length > 0 && FxYptXml.Find(documentElement, "ParticleRuleDictionary", text2) == null)
				{
					why = "нет частицы " + text2;
					return false;
				}
			}
		}
		foreach (string item3 in FxControls.SlotSourceTextures(slots.Select((FxSlot s) => s.Look.Base)))
		{
			XmlElement xmlElement2 = FxYptXml.Find(documentElement, "TextureDictionary", item3);
			if (xmlElement2 == null)
			{
				why = "нет текстуры " + item3;
				return false;
			}
			if (IsStubbed(documentElement, item3))
			{
				why = item3 + " заглушена";
				return false;
			}
			string text3 = xmlElement2.SelectSingleNode("FileName")?.InnerText;
			if (string.IsNullOrEmpty(text3) || !File.Exists(Path.Combine(dir, text3)))
			{
				why = item3 + " не выгрузилась";
				return false;
			}
		}
		why = "";
		return true;
	}

	private static void Clone(XmlDocument doc, XmlElement droot, FxSlot slot, FxSlotOptions opt, List<(string, XmlElement)> expected)
	{
		XmlElement node = FxYptXml.Find(droot, "EffectRuleDictionary", slot.Donor);
		XmlElement xmlElement = (XmlElement)doc.ImportNode(node, deep: true);
		xmlElement.SelectSingleNode("Name").InnerText = slot.Name;
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.Ordinal);
		int extra = 0;
		int smokes = 0;
		bool body = false;
		foreach (XmlElement item in xmlElement.SelectNodes("EventEmitters/Item").OfType<XmlElement>().ToList())
		{
			XmlNode xmlNode = item.SelectSingleNode("EmitterRule");
			XmlNode xmlNode2 = item.SelectSingleNode("ParticleRule");
			string text = xmlNode?.InnerText ?? "";
			string text2 = xmlNode2?.InnerText ?? "";
			bool flag = FxControls.IsSmoke((text2.Length > 0) ? text2 : text);
			if (flag && slot.Look.Smoke.Mode == "off")
			{
				item.ParentNode.RemoveChild(item);
				continue;
			}
			bool num = text.Length == 0 || dictionary.ContainsKey(text);
			bool flag2 = text2.Length == 0 || dictionary2.ContainsKey(text2);
			string text3 = ((num & flag2) ? "" : NewName(flag));
			if (text.Length > 0)
			{
				if (!dictionary.ContainsKey(text))
				{
					dictionary[text] = text3;
					XmlElement node2 = FxYptXml.Find(droot, "EmitterRuleDictionary", text);
					XmlElement xmlElement2 = (XmlElement)doc.ImportNode(node2, deep: true);
					xmlElement2.SelectSingleNode("Name").InnerText = text3;
					FxControls.ApplyEmitter(xmlElement2, slot.Look, opt.OwnHiddenAllowed);
					FxYptXml.DictNode(doc, "EmitterRuleDictionary").AppendChild(xmlElement2);
					expected.Add(("EmitterRuleDictionary", (XmlElement)xmlElement2.CloneNode(deep: true)));
				}
				xmlNode.InnerText = dictionary[text];
			}
			if (text2.Length <= 0)
			{
				continue;
			}
			if (!dictionary2.ContainsKey(text2))
			{
				dictionary2[text2] = text3;
				XmlElement node3 = FxYptXml.Find(droot, "ParticleRuleDictionary", text2);
				XmlElement xmlElement3 = (XmlElement)doc.ImportNode(node3, deep: true);
				xmlElement3.SelectSingleNode("Name").InnerText = text3;
				IReadOnlyList<string> source = FxControls.DonorTextures(slot.Look.Base);
				foreach (XmlNode item2 in xmlElement3.SelectNodes(".//TextureName"))
				{
					if (source.Contains(item2.InnerText, StringComparer.OrdinalIgnoreCase))
					{
						string text4 = FxControls.SlotTextureOf(item2.InnerText);
						if (text4 != null)
						{
							item2.InnerText = text4;
						}
					}
				}
				if (flag)
				{
					FxControls.ApplySmoke(xmlElement3, slot.Look);
				}
				else
				{
					FxControls.ApplyBody(xmlElement3, slot.Look, opt.Lab);
				}
				FxYptXml.DictNode(doc, "ParticleRuleDictionary").AppendChild(xmlElement3);
				expected.Add(("ParticleRuleDictionary", (XmlElement)xmlElement3.CloneNode(deep: true)));
			}
			xmlNode2.InnerText = dictionary2[text2];
		}
		int count = xmlElement.SelectNodes("EventEmitters/Item").Count;
		if (count > 7)
		{
			throw new FxException("slotCheck", ("what", $"{slot.Name}: событий {count}, больше 7"));
		}
		FxControls.ApplyEffect(xmlElement, slot.Look, opt.OwnHiddenAllowed);
		FxYptXml.DictNode(doc, "EffectRuleDictionary").AppendChild(xmlElement);
		expected.Add(("EffectRuleDictionary", (XmlElement)xmlElement.CloneNode(deep: true)));
		string NewName(bool smoke)
		{
			if (smoke)
			{
				return slot.Name + "_smoke" + ((++smokes > 1) ? smokes.ToString(CultureInfo.InvariantCulture) : "");
			}
			if (!body)
			{
				body = true;
				return slot.Name;
			}
			return slot.Name + "_e" + (++extra).ToString(CultureInfo.InvariantCulture);
		}
	}

	internal static bool Same(XmlNode a, XmlNode b, out string where)
	{
		where = "";
		if (a.Name != b.Name)
		{
			where = a.Name + " ≠ " + b.Name;
			return false;
		}
		XmlAttributeCollection? attributes = a.Attributes;
		Dictionary<string, string> dictionary = ((attributes != null) ? attributes.OfType<XmlAttribute>().ToDictionary((XmlAttribute x) => x.Name, (XmlAttribute x) => x.Value) : null) ?? new Dictionary<string, string>();
		XmlAttributeCollection? attributes2 = b.Attributes;
		Dictionary<string, string> dictionary2 = ((attributes2 != null) ? attributes2.OfType<XmlAttribute>().ToDictionary((XmlAttribute x) => x.Name, (XmlAttribute x) => x.Value) : null) ?? new Dictionary<string, string>();
		if (dictionary.Count != dictionary2.Count)
		{
			where = a.Name + ": атрибуты";
			return false;
		}
		foreach (var (text3, text4) in dictionary)
		{
			if (!dictionary2.TryGetValue(text3, out var value) || !SameValue(text4, value))
			{
				where = $"{a.Name}@{text3} {text4} ≠ {value}";
				return false;
			}
		}
		List<XmlElement> list = Children(a);
		List<XmlElement> list2 = Children(b);
		if (list.Count != list2.Count)
		{
			where = a.Name + ": число узлов " + list.Count + " ≠ " + list2.Count;
			return false;
		}
		if (list.Count == 0)
		{
			if (!SameValue(a.InnerText.Trim(), b.InnerText.Trim()))
			{
				where = $"{a.Name} {a.InnerText} ≠ {b.InnerText}";
				return false;
			}
			return true;
		}
		for (int num = 0; num < list.Count; num++)
		{
			if (!Same(list[num], list2[num], out where))
			{
				where = a.Name + "/" + where;
				return false;
			}
		}
		return true;
	}

	private static List<XmlElement> Children(XmlNode n)
	{
		return (from e in n.ChildNodes.OfType<XmlElement>()
			where !Enumerable.Contains(FxCoreDigest.VolatileTags, e.Name)
			select e).ToList();
	}

	private static bool SameValue(string x, string y)
	{
		if (x == y)
		{
			return true;
		}
		if (double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && double.TryParse(y, NumberStyles.Float, CultureInfo.InvariantCulture, out var result2))
		{
			return Math.Abs(result - result2) <= 1E-05 * Math.Max(1.0, Math.Max(Math.Abs(result), Math.Abs(result2)));
		}
		return false;
	}

	private static void SaveCache(string file, byte[] data, string dir)
	{
		try
		{
			Directory.CreateDirectory(dir);
			File.WriteAllBytes(file + ".tmp", data);
			File.Move(file + ".tmp", file, overwrite: true);
			foreach (FileInfo item in (from f in new DirectoryInfo(dir).EnumerateFiles("*.ypt")
				orderby f.LastWriteTimeUtc descending
				select f).Skip(12))
			{
				try
				{
					item.Delete();
				}
				catch
				{
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[FxSlots] кеш не записан: " + ex.Message);
		}
	}

	internal static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b));
	}

	private static string Sha16(byte[] b)
	{
		return Sha(b).Substring(0, 16).ToLowerInvariant();
	}
}
