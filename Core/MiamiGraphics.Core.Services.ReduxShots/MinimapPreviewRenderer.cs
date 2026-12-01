using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ImageMagick;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.ReduxShots;

public static class MinimapPreviewRenderer
{
	public sealed class Source
	{
		public required string GfxXml { get; init; }

		public required string AsText { get; init; }

		public required XDocument FontLib { get; init; }

		public string? TtfDir { get; init; }

		public required IReadOnlyList<string> TexDirs { get; init; }

		public string? RadarPng { get; init; }
	}

	public sealed class Options
	{
		public double Zoom { get; init; } = 6.0;

		public int Hp { get; init; } = 75;

		public int Ar { get; init; }

		public bool Anim { get; init; }

		public bool LoopAuto { get; init; }

		public Rect? Canvas { get; init; }

		public bool AutoCanvas { get; init; }

		public double ArrowScale { get; init; } = 0.7;

		public double ArrowY { get; init; } = 0.69;

		public bool Big { get; init; }

		public double BigK { get; init; } = 2.43;

		public double? HitAlpha { get; init; }

		public bool WindowStd { get; init; } = true;

		public double BigPad { get; init; }

		public bool ClipStage { get; init; } = true;

		public int Step { get; init; } = 15;

		public int MinHp { get; init; } = 30;

		public double Every { get; init; } = 1.0;

		public double Lead { get; init; } = 0.6;

		public double Tail { get; init; } = 1.8;

		public double Fps { get; init; } = 30.0;
	}

	public readonly record struct Rect(double X0, double Y0, double X1, double Y1);

	public sealed record HitFx(string Mc, double Alpha, double Fade, double Delay);

	public sealed record HitRed(double Alpha, double Fade);

	public sealed class Hits
	{
		public List<HitFx> Hp { get; set; } = new List<HitFx>();

		public List<HitFx> Ar { get; set; } = new List<HitFx>();

		public HitRed? Red { get; set; }
	}

	public sealed record HitEvent(double T, int Hp, int Ar, int PrevHp, int PrevAr);

	public sealed class Result
	{
		public required string Out { get; init; }

		public bool Multi { get; init; }

		public int Frames { get; init; }

		public double Fps { get; init; }

		public Rect Canvas { get; init; }

		public Rect Radar { get; init; }

		public required List<HitEvent> Events { get; init; }

		public required Hits Hits { get; init; }

		public int Cycle { get; init; }

		public bool NoDigits { get; init; }

		public bool RedStub { get; init; }

		public Rect Stage { get; init; }

		public double StageOverflow { get; init; }

		public required List<string> Notes { get; init; }
	}

	private sealed record AsInfoT(double MpMod, double DepthX, double DepthY, bool Numbers);

	private sealed record State(int Hp, int Ar, Dictionary<string, double> Alphas, int RedXs, double RedAlpha);

	private sealed record Obj(XElement Elem, string? Name, int Depth, Func<int, int> Clip, M PM, Cx PC, M M, Cx C, bool Flat = false);

	private readonly record struct M(double A, double B, double C, double D, double Tx, double Ty)
	{
		public static readonly M Id = new M(1.0, 0.0, 0.0, 1.0, 0.0, 0.0);

		public static M Mul(M p, M c)
		{
			return new M(p.A * c.A + p.C * c.B, p.B * c.A + p.D * c.B, p.A * c.C + p.C * c.D, p.B * c.C + p.D * c.D, p.A * c.Tx + p.C * c.Ty + p.Tx, p.B * c.Tx + p.D * c.Ty + p.Ty);
		}

		public M WithXScale(double v)
		{
			double num = Math.Sqrt(A * A + B * B);
			if (!(num < 1E-09))
			{
				return this with
				{
					A = A * v / num,
					B = B * v / num
				};
			}
			return this with
			{
				A = v,
				B = 0.0
			};
		}
	}

	internal readonly record struct Cx(int Mr, int Mg, int Mb, int Ma, int Ar, int Ag, int Ab, int Aa)
	{
		public static readonly Cx Id = new Cx(256, 256, 256, 256, 0, 0, 0, 0);

		public static Cx Mul(Cx p, Cx c)
		{
			return new Cx(R((double)(p.Mr * c.Mr) / 256.0), R((double)(p.Mg * c.Mg) / 256.0), R((double)(p.Mb * c.Mb) / 256.0), R((double)(p.Ma * c.Ma) / 256.0), R((double)(p.Mr * c.Ar) / 256.0 + (double)p.Ar), R((double)(p.Mg * c.Ag) / 256.0 + (double)p.Ag), R((double)(p.Mb * c.Ab) / 256.0 + (double)p.Ab), R((double)(p.Ma * c.Aa) / 256.0 + (double)p.Aa));
		}

		public Cx WithAlpha(double a)
		{
			return this with
			{
				Ma = R(256.0 * a)
			};
		}

		private static int R(double v)
		{
			return (int)Math.Round(v);
		}
	}

	private sealed record Shadow(double Angle, double Blur, double Dist, byte R, byte G, byte B, byte Al);

	private sealed record TextField(string Field, string? Font, double Size, double Sx, double Sy, double X0, double X1, double Y0, int Align, byte R, byte G, byte B, byte Al, Shadow? Shadow, int Depth, string? AlphaMc, string? Name, string? Label = null);

	private const double TW = 20.0;

	private const int MARK = -12;

	private static readonly HashSet<string> Hide = new HashSet<string> { "healthHealMC", "armourHealMC", "minimapFlashMC", "abilityMC", "airMC", "wantedOverlaySP", "wantedRed", "wantedBlue" };

	private static readonly HashSet<string> HitMcs = new HashSet<string> { "healthHitMC", "armourHitMC", "armourhHitMC" };

	private static readonly Dictionary<string, (int R, int G, int B)> KnownHud = new Dictionary<string, (int, int, int)> { ["HUD_COLOUR_RED"] = (224, 50, 50) };

	public static Result Render(FfdecCli ff, Source src, string outPath, string work, Options a)
	{
		Directory.CreateDirectory(work);
		List<string> notes = new List<string>();
		string asText = src.AsText;
		AsInfoT info = AsInfo(asText);
		Hits hits = HitInfo(asText);
		if (hits.Ar.Count == 0)
		{
			hits.Ar = hits.Hp.ToList();
		}
		Dictionary<string, Cx> dictionary = BarTints(asText, a.Big, notes);
		XDocument xDocument = XDocument.Parse(src.GfxXml);
		XElement xElement = xDocument.Root.Element("tags");
		XElement xElement2 = xDocument.Root.Element("displayRect");
		Rect stage = ((xElement2 == null) ? new Rect(0.0, 0.0, 191.0, 136.0) : new Rect((double)I(xElement2, "Xmin") / 20.0, (double)I(xElement2, "Ymin") / 20.0, (double)I(xElement2, "Xmax") / 20.0, (double)I(xElement2, "Ymax") / 20.0));
		(Dictionary<string, XElement>, List<string>) tuple = CharsIndex(xElement);
		Dictionary<string, XElement> byId = tuple.Item1;
		List<string> item = tuple.Item2;
		Dictionary<string, string> dictionary2 = ExportsOf(xElement);
		string key = dictionary2[a.Big ? "HEALTH_ARMOUR_ABILITY_BIG" : "HEALTH_ARMOUR_ABILITY_SMALL"];
		dictionary2.TryGetValue("depth_bar", out var value);
		dictionary2.TryGetValue(a.Big ? "mapMaskSquareBig" : "mapMaskSquare", out var value2);
		string text = dictionary2.GetValueOrDefault("radar_centre") ?? dictionary2.GetValueOrDefault("radar_centre_stroke");
		Dictionary<string, string> dictionary3 = new Dictionary<string, string>();
		foreach (string texDir in src.TexDirs)
		{
			foreach (string item9 in Directory.EnumerateFiles(texDir, "*.png"))
			{
				dictionary3[Path.GetFileNameWithoutExtension(item9).ToLowerInvariant().Split("__")[^1]] = item9;
			}
		}
		string text2 = null;
		foreach (XElement item10 in xElement.Elements())
		{
			string text3 = T(item10);
			if (text3 != "DefineExternalImage2" && text3 != "DefineExternalImage")
			{
				continue;
			}
			string text4 = Path.GetFileNameWithoutExtension(A(item10, "fileName") ?? "").ToLowerInvariant();
			if (dictionary3.TryGetValue(text4, out var value3))
			{
				File.Copy(value3, Path.Combine(work, text4 + ".png"), overwrite: true);
				item10.SetAttributeValue("fileName", text4 + ".png");
				string text5 = A(item10, "exportName");
				if (text5 != null && !IsPlainLeafName(text5))
				{
					item10.SetAttributeValue("exportName", text4);
				}
				continue;
			}
			if (text2 == null)
			{
				text2 = WriteBlankTexture(work);
			}
			item10.SetAttributeValue("fileName", text2);
			string text6 = A(item10, "exportName");
			if (text6 != null && !IsPlainLeafName(text6))
			{
				item10.SetAttributeValue("exportName", Path.GetFileNameWithoutExtension(text2));
			}
			notes.Add("нет текстуры " + text4);
		}
		Dictionary<string, string> dictionary4 = new Dictionary<string, string>();
		XElement? xElement3 = src.FontLib.Root.Element("tags");
		Dictionary<string, string> dictionary5 = ExportsOf(xElement3);
		Dictionary<string, XElement> dictionary6 = new Dictionary<string, XElement>();
		foreach (XElement item11 in xElement3.Elements())
		{
			if (T(item11).Contains("Font"))
			{
				string text7 = A(item11, "fontId");
				if (text7 != null)
				{
					dictionary6.TryAdd(text7, item11);
				}
			}
		}
		foreach (XElement item12 in xElement.Elements().Where((XElement it) =>
		{
			string text29 = T(it);
			return (text29 == "ImportAssets2Tag" || text29 == "ImportAssetsTag") ? true : false;
		}).ToList())
		{
			List<(string, string)> list = (from x in item12.Element("tags").Elements()
				select x.Value).Zip(from x in item12.Element("names").Elements()
				select x.Value).ToList();
			foreach (var item13 in list)
			{
				string item2 = item13.Item1;
				string item3 = item13.Item2;
				dictionary4[item2] = item3;
			}
			int num = xElement.Elements().ToList().IndexOf(item12);
			item12.Remove();
			for (int num2 = 0; num2 < list.Count; num2++)
			{
				var (value4, text8) = list[num2];
				if (!dictionary5.TryGetValue(text8, out var value5) || !dictionary6.TryGetValue(value5, out var value6))
				{
					notes.Add("нет шрифта в библиотеке: " + text8);
					continue;
				}
				XElement xElement4 = new XElement(value6);
				xElement4.SetAttributeValue("fontId", value4);
				InsertAt(xElement, num + num2, xElement4);
			}
		}
		List<TextField> list2 = new List<TextField>();
		if (info.Numbers && value != null && byId.TryGetValue(value, out XElement value7))
		{
			foreach (XElement item14 in Placements(value7))
			{
				string text9 = A(item14, "name");
				string text10;
				if (text9 == "distanceToSurfaceTF")
				{
					text10 = "hp";
				}
				else
				{
					text10 = ((text9 == "distanceToFloorTF") ? "ar" : null);
				}
				if (text10 != null)
				{
					string text11 = A(item14, "characterId");
					if (text11 != null && byId.TryGetValue(text11, out XElement value8))
					{
						list2.Add(EditField(item14, value8, info.DepthX, info.DepthY, text10, dictionary4, 100000 + I(item14, "depth"), null));
					}
				}
			}
		}
		Dictionary<string, string> dictionary7 = TextTargets(asText);
		HashSet<string> hashSet = new HashSet<string>(HitMcs);
		foreach (HitFx item15 in hits.Hp.Concat(hits.Ar))
		{
			hashSet.Add(item15.Mc);
		}
		foreach (XElement item16 in FirstFrame(byId[key]))
		{
			string text12 = A(item16, "name");
			if (text12 != null && dictionary7.TryGetValue(text12, out var value9))
			{
				string text13 = A(item16, "characterId");
				if (text13 != null && byId.TryGetValue(text13, out XElement value10) && !(T(value10) != "DefineEditTextTag"))
				{
					list2.Add(EditField(item16, value10, 0.0, 0.0, value9, dictionary4, I(item16, "depth"), hashSet.Contains(text12) ? text12 : null));
					value10.SetAttributeValue("hasText", "false");
					value10.Attribute("initialText")?.Remove();
				}
			}
		}
		Dictionary<string, string> dictionary8 = new Dictionary<string, string>();
		foreach (Match item17 in Regex.Matches(asText, "HEALTH_ARMOUR_ABILITY\\.(\\w+)\\.text\\s*=\\s*\"([^\"]*)\""))
		{
			dictionary8[item17.Groups[1].Value] = item17.Groups[2].Value;
		}
		foreach (XElement item18 in FirstFrame(byId[key]))
		{
			string text14 = A(item18, "name");
			string text15 = A(item18, "characterId");
			if (text15 == null || !byId.TryGetValue(text15, out XElement value11) || T(value11) != "DefineEditTextTag" || (text14 != null && (dictionary7.ContainsKey(text14) || Hide.Contains(text14) || hashSet.Contains(text14))))
			{
				continue;
			}
			string text16 = A(value11, "fontId");
			string text17 = ((text16 != null) ? dictionary4.GetValueOrDefault(text16) : null);
			string text18 = ((text14 != null && dictionary8.TryGetValue(text14, out var value12)) ? value12 : (A(value11, "initialText") ?? ""));
			bool flag = text14 != null && !dictionary8.ContainsKey(text14) && Regex.IsMatch(asText, "\\." + Regex.Escape(text14) + "\\._visible\\s*=\\s*false");
			Cx cx = ReadCx(item18);
			if (!((string.IsNullOrEmpty(text17) || string.IsNullOrWhiteSpace(text18) || A(value11, "html") == "true") | flag) && (cx.Ma > 0 || cx.Aa > 0))
			{
				string text19 = TtfFor(src.TtfDir, text17);
				if (text19 != null && ShotMask.HasGlyphs(text19, text18))
				{
					TextField textField = EditField(item18, value11, 0.0, 0.0, "label", dictionary4, I(item18, "depth"), null);
					list2.Add(textField with
					{
						R = Ch(textField.R, cx.Mr, cx.Ar),
						G = Ch(textField.G, cx.Mg, cx.Ag),
						B = Ch(textField.B, cx.Mb, cx.Ab),
						Al = Ch(textField.Al, cx.Ma, cx.Aa),
						Label = text18
					});
					notes.Add($"надпись {text14}: «{text18}» шрифтом {text17} {textField.Size.ToString("0.0", CultureInfo.InvariantCulture)} px");
					value11.SetAttributeValue("hasText", "false");
					value11.Attribute("initialText")?.Remove();
				}
			}
		}
		list2.Sort((TextField x, TextField y) => x.Depth.CompareTo(y.Depth));
		bool noDigits = false;
		foreach (string item19 in (from textField2 in list2
			where textField2.Label == null
			select textField2.Font into x
			where x != null
			select x).Distinct().OrderBy((string x) => x, StringComparer.Ordinal))
		{
			string text20 = TtfFor(src.TtfDir, item19);
			if (text20 != null && !ShotMask.HasDigits(text20))
			{
				notes.Add("НЕТ ЦИФР: " + item19);
				noDigits = true;
			}
		}
		XElement sprite = byId[key];
		Dictionary<string, int> stops = StoppedClips(asText);
		int nextId = byId.Keys.Max((string k) => int.Parse(k, CultureInfo.InvariantCulture)) + 1000;
		List<XElement> snaps = new List<XElement>();
		List<Obj> list3 = new List<Obj>();
		List<XElement> list4 = FirstFrame(sprite);
		List<int> haD = (from p in list4
			select I(p, "depth") into x
			orderby x
			select x).ToList();
		foreach (XElement item20 in list4)
		{
			string text21 = A(item20, "name");
			int item4 = I(item20, "depth");
			if (text21 != null && Hide.Contains(text21))
			{
				continue;
			}
			int bse = 1000 + haD.IndexOf(item4) * 100;
			if (text21 != null && hashSet.Contains(text21) && FlatHit(item20))
			{
				M pM = ReadM(item20);
				Cx pC = ReadCx(item20);
				List<XElement> list5 = FirstFrame(byId[A(item20, "characterId")]);
				List<int> kd = (from e in list5
					select I(e, "depth") into x
					orderby x
					select x).ToList();
				notes.Add($"{text21}: развёрнут ({list5.Count} дет.) - добавки cxform внутри");
				foreach (XElement item21 in list5)
				{
					list3.Add(new Obj(Frozen(item21), text21, bse + 1 + kd.IndexOf(I(item21, "depth")), (int v) => bse + 1 + RankLe(kd, v), pM, pC, ReadM(item21), ReadCx(item21), Flat: true));
				}
				continue;
			}
			if (text21 == "healthArmourMC")
			{
				string text22 = A(item20, "characterId");
				if (text22 != null && byId.TryGetValue(text22, out XElement value13))
				{
					M pM2 = ReadM(item20);
					Cx pC2 = ReadCx(item20);
					List<XElement> list6 = FirstFrame(value13);
					List<int> kd2 = (from e in list6
						select I(e, "depth") into x
						orderby x
						select x).ToList();
					foreach (XElement item22 in list6)
					{
						string text23 = A(item22, "name");
						Cx c = ((text23 != null && dictionary.TryGetValue(text23, out var value14)) ? value14 : ReadCx(item22));
						list3.Add(new Obj(Frozen(item22), text23, bse + 1 + kd2.IndexOf(I(item22, "depth")), (int v) => bse + 1 + RankLe(kd2, v), pM2, pC2, ReadM(item22), c));
					}
					continue;
				}
			}
			list3.Add(new Obj(Frozen(item20), text21, bse, (int v) => 1000 + RankLe(haD, v) * 100 + 99, M.Id, Cx.Id, ReadM(item20), ReadCx(item20)));
		}
		(List<HitEvent>, int) tuple3 = Timeline(a);
		List<HitEvent> item5 = tuple3.Item1;
		int num3 = tuple3.Item2;
		HashSet<string> skip = (from o in list3
			where o.Name != null && (HitMcs.Contains(o.Name) || o.Name == "healthBarRed")
			select A(o.Elem, "characterId")).ToHashSet();
		int num4 = HudCycle(byId, list3.Select((Obj o) => A(o.Elem, "characterId")), skip);
		if (num4 > 1)
		{
			notes.Add($"анимация HUD: цикл {num4} кадр(ов)");
		}
		if (!a.Anim && a.LoopAuto && num4 > 1)
		{
			num3 = num4;
		}
		bool flag2 = a.Anim || num3 > 1;
		double[] array = ((value2 != null) ? SpriteRect(byId, value2) : null);
		if (array == null || array[2] <= array[0] || array[3] <= array[1])
		{
			notes.Add("маска радара пустая или нулевая - ванильный прямоугольник");
			array = ((!a.Big) ? new double[4] { 120.0, 160.0, 3700.0, 2462.0 } : new double[4] { 760.0, 160.0, 3060.0, 2560.0 });
		}
		else if (a.WindowStd)
		{
			double[] array2 = ((!a.Big) ? new double[4] { 120.0, 160.0, 3700.0, 2462.0 } : new double[4] { 760.0, 160.0, 3060.0, 2560.0 });
			if (!array.Select((double v) => Math.Round(v)).SequenceEqual(array2))
			{
				notes.Add("маска мода [" + string.Join(", ", array.Select((double v) => (v / 20.0).ToString("0.0", CultureInfo.InvariantCulture))) + "] - ванильный прямоугольник (WindowStd)");
			}
			array = array2;
		}
		XElement template = new XElement(list4[0]);
		IEnumerable<string> first;
		if (value2 == null || !byId.TryGetValue(value2, out XElement value15) || value15.Element("subTags") == null)
		{
			first = Enumerable.Empty<string>();
		}
		else
		{
			IEnumerable<string> enumerable = from p in Placements(value15)
				select A(p, "characterId");
			first = enumerable;
		}
		string text24 = first.Concat(item.Where((string k) => T(byId[k]).StartsWith("DefineShape", StringComparison.Ordinal))).FirstOrDefault(AnchorOk) ?? throw new InvalidOperationException("нет фигуры под метку выравнивания");
		double[] array3 = ShapeBounds(byId[text24]);
		string text25 = (nextId + 100).ToString(CultureInfo.InvariantCulture);
		XElement xElement5 = new XElement("item", new XAttribute("type", "DefineSpriteTag"), new XAttribute("forceWriteAsLong", "true"), new XAttribute("frameCount", num3.ToString(CultureInfo.InvariantCulture)), new XAttribute("hasEndTag", "true"), new XAttribute("spriteId", text25));
		XElement xElement6 = new XElement("subTags");
		xElement5.Add(xElement6);
		xElement6.Add(Place(text24, 1, new M(20.0 / (array3[2] - array3[0]), 0.0, 0.0, 20.0 / (array3[3] - array3[1]), -240.0, -240.0), new Cx(0, 0, 0, 0, 255, 0, 255, 255)));
		if (text != null)
		{
			double num5 = (a.Big ? (a.ArrowScale / a.BigK) : a.ArrowScale);
			double num6 = (a.Big ? 0.5 : a.ArrowY);
			xElement6.Add(Place(text, 2, new M(num5, 0.0, 0.0, num5, (array[0] + array[2]) / 2.0, array[1] + (array[3] - array[1]) * num6)));
		}
		List<State> list7 = new List<State>();
		Dictionary<int, (M, Cx)> dictionary9 = new Dictionary<int, (M, Cx)>();
		for (int num7 = 0; num7 < num3; num7++)
		{
			State state = StateAt(a, item5, hits, (double)num7 / a.Fps);
			double? hitAlpha = a.HitAlpha;
			if (hitAlpha.HasValue)
			{
				double valueOrDefault = hitAlpha.GetValueOrDefault();
				if (!a.Anim)
				{
					Dictionary<string, double> dictionary10 = new Dictionary<string, double>();
					foreach (HitFx item23 in hits.Ar)
					{
						dictionary10[item23.Mc] = valueOrDefault;
					}
					state = state with
					{
						Alphas = dictionary10
					};
				}
			}
			list7.Add(state);
			foreach (Obj item24 in list3)
			{
				var (m, cx2) = Props(item24, state);
				if (num7 > 0 && dictionary9.TryGetValue(item24.Depth, out var value16))
				{
					(M, Cx) tuple5 = value16;
					M m2 = m;
					Cx cx3 = cx2;
					if (tuple5.Item1 == m2 && tuple5.Item2 == cx3)
					{
						continue;
					}
				}
				XElement xElement7 = new XElement(item24.Elem);
				xElement7.SetAttributeValue("depth", item24.Depth.ToString(CultureInfo.InvariantCulture));
				if (num7 == 0)
				{
					if (A(xElement7, "placeFlagHasClipDepth") == "true")
					{
						xElement7.SetAttributeValue("clipDepth", item24.Clip(I(xElement7, "clipDepth")).ToString(CultureInfo.InvariantCulture));
					}
				}
				else
				{
					xElement7.SetAttributeValue("placeFlagMove", "true");
					xElement7.SetAttributeValue("placeFlagHasCharacter", "false");
					xElement7.SetAttributeValue("placeFlagHasName", "false");
					xElement7.Attribute("name")?.Remove();
					xElement7.SetAttributeValue("placeFlagHasClipDepth", "false");
					xElement7.SetAttributeValue("placeFlagHasClipActions", "false");
					if (T(xElement7) == "PlaceObject3Tag")
					{
						xElement7.SetAttributeValue("placeFlagHasClassName", "false");
						xElement7.SetAttributeValue("placeFlagHasImage", "false");
					}
					xElement7.Elements("clipActions").Remove();
				}
				WriteM(xElement7, m);
				SetCx(xElement7, cx2);
				xElement6.Add(xElement7);
				dictionary9[item24.Depth] = (m, cx2);
			}
			xElement6.Add(new XElement("item", new XAttribute("type", "ShowFrameTag"), new XAttribute("forceWriteAsLong", "false")));
		}
		foreach (XElement item25 in snaps)
		{
			xElement.Elements().Last().AddBeforeSelf(item25);
		}
		xElement.Elements().Last().AddBeforeSelf(xElement5);
		string text26 = Path.Combine(work, "preview.xml");
		using (StreamWriter textWriter = new StreamWriter(text26, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
		{
			xDocument.Save(textWriter);
		}
		string text27 = Path.Combine(work, "preview.gfx");
		ff.Run("-xml2swf", text26, text27);
		string text28 = Path.Combine(work, "spr");
		if (Directory.Exists(text28))
		{
			Directory.Delete(text28, recursive: true);
		}
		ff.Run("-format", "sprite:png", "-zoom", a.Zoom.ToString("R", CultureInfo.InvariantCulture), "-selectid", text25, "-export", "sprite", text28, text27);
		Dictionary<int, string> framePng = new Dictionary<int, string>();
		foreach (string item26 in Directory.EnumerateFiles(text28, "*.png", SearchOption.AllDirectories))
		{
			if (int.TryParse(Path.GetFileNameWithoutExtension(item26), NumberStyles.None, CultureInfo.InvariantCulture, out var result))
			{
				framePng[result] = item26;
			}
		}
		if (framePng.Count < num3)
		{
			throw new InvalidOperationException($"FFDec отдал {framePng.Count} кадров из {num3}");
		}
		double z = a.Zoom;
		double overflow = 0.0;
		double num8 = array[0] / 20.0;
		double num9 = array[1] / 20.0;
		double num10 = array[2] / 20.0;
		double num11 = array[3] / 20.0;
		double num12 = num8 - 6.0;
		double num13 = num9 - 8.0;
		Rect? canvas = a.Canvas;
		Rect canvas2;
		if (canvas.HasValue)
		{
			Rect valueOrDefault2 = canvas.GetValueOrDefault();
			canvas2 = valueOrDefault2;
		}
		else if (!a.AutoCanvas)
		{
			canvas2 = new Rect(num12, num13, num10 + 6.0, num11 + 6.0);
		}
		else
		{
			(ShotImage Img, double Ox, double Oy) tuple6 = LoadFrame(0);
			ShotImage item6 = tuple6.Img;
			double item7 = tuple6.Ox;
			double item8 = tuple6.Oy;
			double num14 = num8;
			double num15 = num9;
			double num16 = num10;
			double num17 = num11;
			int num18 = int.MaxValue;
			int num19 = int.MaxValue;
			int num20 = -1;
			int num21 = -1;
			for (int num22 = 0; num22 < item6.Height; num22++)
			{
				for (int num23 = 0; num23 < item6.Width; num23++)
				{
					if (item6.Px[(num22 * item6.Width + num23) * 4 + 3] > 8)
					{
						if (num23 < num18)
						{
							num18 = num23;
						}
						if (num23 > num20)
						{
							num20 = num23;
						}
						if (num22 < num19)
						{
							num19 = num22;
						}
						if (num22 > num21)
						{
							num21 = num22;
						}
					}
				}
			}
			if (num20 >= 0)
			{
				num14 = Math.Min(num14, ((double)num18 - item7) / z);
				num15 = Math.Min(num15, ((double)num19 - item8) / z);
				num16 = Math.Max(num16, ((double)(num20 + 1) - item7) / z);
				num17 = Math.Max(num17, ((double)(num21 + 1) - item8) / z);
			}
			foreach (TextField item27 in list2.Where((TextField textField2) => textField2.AlphaMc == null))
			{
				if (!a.Big && item27.Label == null)
				{
					num14 = Math.Min(num14, item27.X0);
					num16 = Math.Max(num16, item27.X1);
					num15 = Math.Min(num15, item27.Y0);
					num17 = Math.Max(num17, item27.Y0 + item27.Size * 1.3);
					continue;
				}
				double num24 = Math.Floor(item27.X0) - 10.0;
				double num25 = Math.Floor(item27.Y0) - 10.0;
				double num26 = Math.Ceiling(item27.X1) + 10.0;
				ShotImage shotImage = new ShotImage(height: (int)Math.Round((Math.Ceiling(item27.Y0 + item27.Size * 1.6) + 10.0 - num25) * z), width: (int)Math.Round((num26 - num24) * z));
				TextField t = item27 with
				{
					X0 = item27.X0 - num24,
					X1 = item27.X1 - num24,
					Y0 = item27.Y0 - num25
				};
				IEnumerable<string> enumerable2;
				if (item27.Label == null)
				{
					enumerable2 = new string[2]
					{
						((item27.Field == "hp") ? list7[0].Hp : list7[0].Ar).ToString(CultureInfo.InvariantCulture),
						"100"
					}.Distinct();
				}
				else
				{
					IEnumerable<string> enumerable = new string[1] { item27.Label };
					enumerable2 = enumerable;
				}
				foreach (string item28 in enumerable2)
				{
					DrawText(shotImage, t, item28, z, src.TtfDir, 1.0, notes);
				}
				int num27 = int.MaxValue;
				int num28 = int.MaxValue;
				int num29 = -1;
				int num30 = -1;
				for (int num31 = 0; num31 < shotImage.Height; num31++)
				{
					for (int num32 = 0; num32 < shotImage.Width; num32++)
					{
						if (shotImage.Px[(num31 * shotImage.Width + num32) * 4 + 3] > 8)
						{
							if (num32 < num27)
							{
								num27 = num32;
							}
							if (num32 > num29)
							{
								num29 = num32;
							}
							if (num31 < num28)
							{
								num28 = num31;
							}
							if (num31 > num30)
							{
								num30 = num31;
							}
						}
					}
				}
				if (num29 >= 0)
				{
					num14 = Math.Min(num14, num24 + (double)num27 / z);
					num16 = Math.Max(num16, num24 + (double)(num29 + 1) / z);
					num15 = Math.Min(num15, num25 + (double)num28 / z);
					num17 = Math.Max(num17, num25 + (double)(num30 + 1) / z);
				}
			}
			if (a.ClipStage)
			{
				num14 = Math.Max(num14, stage.X0);
				num15 = Math.Max(num15, stage.Y0);
				num16 = Math.Min(num16, stage.X1);
				num17 = Math.Min(num17, stage.Y1);
			}
			canvas2 = new Rect((num14 >= num12) ? num12 : (Math.Floor(num14) - 6.0), (num15 >= num13) ? num13 : (Math.Floor(num15) - 6.0), (num16 <= num10 + 6.0) ? (num10 + 6.0) : (Math.Ceiling(num16) + 6.0), (num17 <= num11 + 6.0) ? (num11 + 6.0) : (Math.Ceiling(num17) + 6.0));
		}
		int width = (int)Math.Round((canvas2.X1 - canvas2.X0) * z);
		int height = (int)Math.Round((canvas2.Y1 - canvas2.Y0) * z);
		ShotImage shotImage2 = new ShotImage(width, height);
		if (src.RadarPng != null)
		{
			double num33 = (a.Big ? a.BigPad : 0.0);
			double num34 = num8 - num33;
			double num35 = num9 - num33;
			double num36 = num10 + num33;
			double num37 = num11 + num33;
			ShotImage src2 = ShotImage.Load(src.RadarPng).Resize((int)Math.Round((num36 - num34) * z), (int)Math.Round((num37 - num35) * z));
			shotImage2.AlphaComposite(src2, (int)Math.Round((num34 - canvas2.X0) * z), (int)Math.Round((num35 - canvas2.Y0) * z));
		}
		if (flag2)
		{
			Directory.CreateDirectory(outPath);
		}
		else if (!outPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
		{
			outPath += ".png";
		}
		bool redStub = false;
		for (int num38 = 0; num38 < num3; num38++)
		{
			var (shotImage3, num39, num40) = LoadFrame(num38);
			if (num38 == 0)
			{
				int num41 = 0;
				for (int num42 = 0; num42 < shotImage3.Px.Length; num42 += 4)
				{
					if (shotImage3.Px[num42] == byte.MaxValue && shotImage3.Px[num42 + 1] == 0 && shotImage3.Px[num42 + 2] == 0 && shotImage3.Px[num42 + 3] == byte.MaxValue)
					{
						num41++;
					}
				}
				if ((double)num41 > 0.003 * (double)shotImage3.Width * (double)shotImage3.Height)
				{
					notes.Add($"КРАСНАЯ ЗАГЛУШКА: {num41} px - нет текстуры мода");
					redStub = true;
				}
			}
			ShotImage shotImage4 = shotImage2.Clone();
			shotImage4.AlphaComposite(shotImage3, (int)Math.Round(0.0 - num39 - canvas2.X0 * z), (int)Math.Round(0.0 - num40 - canvas2.Y0 * z));
			State state2 = list7[num38];
			foreach (TextField item29 in list2)
			{
				double num43 = ((item29.AlphaMc != null) ? state2.Alphas.GetValueOrDefault(item29.AlphaMc, 0.0) : 1.0);
				if (num43 > 0.003)
				{
					DrawText(shotImage4, item29 with
					{
						X0 = item29.X0 - canvas2.X0,
						X1 = item29.X1 - canvas2.X0,
						Y0 = item29.Y0 - canvas2.Y0
					}, item29.Label ?? ((item29.Field == "hp") ? state2.Hp : state2.Ar).ToString(CultureInfo.InvariantCulture), z, src.TtfDir, num43, notes);
				}
			}
			if (a.ClipStage)
			{
				int num44 = (int)Math.Round((stage.X0 - canvas2.X0) * z);
				int num45 = (int)Math.Round((stage.Y0 - canvas2.Y0) * z);
				int num46 = (int)Math.Round((stage.X1 - canvas2.X0) * z);
				int num47 = (int)Math.Round((stage.Y1 - canvas2.Y0) * z);
				byte[] px = shotImage4.Px;
				for (int num48 = 0; num48 < shotImage4.Height; num48++)
				{
					for (int num49 = 0; num49 < shotImage4.Width; num49++)
					{
						if (num49 < num44 || num49 >= num46 || num48 < num45 || num48 >= num47)
						{
							int num50 = (num48 * shotImage4.Width + num49) * 4;
							px[num50] = (px[num50 + 1] = (px[num50 + 2] = (px[num50 + 3] = 0)));
						}
					}
				}
			}
			shotImage4.SavePng(flag2 ? Path.Combine(outPath, $"f{num38:0000}.png") : outPath);
		}
		if (overflow > 0.5)
		{
			notes.Add($"HUD выходит за сцену ролика ({stage.X1 - stage.X0:0.#} x {stage.Y1 - stage.Y0:0.#} px) на {overflow:0.#} px" + (a.ClipStage ? " - обрезано, как в игре" : " - НЕ обрезано (ClipStage выкл.)"));
		}
		return new Result
		{
			Out = outPath,
			Multi = flag2,
			Frames = num3,
			Fps = a.Fps,
			Canvas = canvas2,
			Radar = new Rect(num8, num9, num10, num11),
			Events = item5,
			Hits = hits,
			Cycle = num4,
			NoDigits = noDigits,
			RedStub = redStub,
			Stage = stage,
			StageOverflow = overflow,
			Notes = notes
		};
		bool AnchorOk(string? sid)
		{
			if (sid == null || !byId.TryGetValue(sid, out XElement value17) || !T(value17).StartsWith("DefineShape", StringComparison.Ordinal))
			{
				return false;
			}
			double[] array4 = ShapeBounds(value17);
			XElement xElement8 = value17.Descendants("fillStyles").FirstOrDefault();
			if (array4[2] > array4[0] && array4[3] > array4[1] && xElement8 != null)
			{
				return xElement8.Descendants("item").Any();
			}
			return false;
		}
		static byte Ch(byte v, int mu, int ad)
		{
			return (byte)Math.Clamp((int)Math.Round((double)(v * mu) / 256.0 + (double)ad), 0, 255);
		}
		bool FlatHit(XElement p)
		{
			string text29 = A(p, "characterId");
			if (text29 == null || !byId.TryGetValue(text29, out XElement value17) || T(value17) != "DefineSpriteTag" || I(value17, "frameCount", 1) != 1)
			{
				return false;
			}
			if (A(p, "placeFlagHasBlendMode") == "true" || p.DescendantsAndSelf("item").Any((XElement f) => T(f).Contains("FILTER", StringComparison.Ordinal)))
			{
				return false;
			}
			return HasAdd(text29, ImmutableStack<string>.Empty);
		}
		XElement Frozen(XElement p)
		{
			string text29 = A(p, "name");
			if (text29 != null && stops.TryGetValue(text29, out var value17))
			{
				string text30 = A(p, "characterId");
				if (text30 != null && byId.TryGetValue(text30, out XElement value18) && !(T(value18) != "DefineSpriteTag") && I(value18, "frameCount", 1) >= 2)
				{
					string text31 = nextId++.ToString(CultureInfo.InvariantCulture);
					snaps.Add(SnapshotSprite(value18, value17, text31));
					XElement xElement8 = new XElement(p);
					xElement8.SetAttributeValue("characterId", text31);
					notes.Add($"{text29}: кадр {value17} (gotoAndStop)");
					return xElement8;
				}
			}
			return p;
		}
		bool HasAdd(string? cid, ImmutableStack<string> seen)
		{
			if (cid == null || !byId.TryGetValue(cid, out XElement value17) || T(value17) != "DefineSpriteTag" || seen.Contains(cid))
			{
				return false;
			}
			foreach (XElement item30 in FirstFrame(value17))
			{
				Cx cx4 = ReadCx(item30);
				if (cx4.Ar != 0 || cx4.Ag != 0 || cx4.Ab != 0 || cx4.Aa != 0)
				{
					return true;
				}
				string text29 = A(item30, "characterId");
				if (text29 != null && HasAdd(text29, seen.Push(cid)))
				{
					return true;
				}
			}
			return false;
		}
		(ShotImage Img, double Ox, double Oy) LoadFrame(int f)
		{
			ShotImage shotImage5 = ShotImage.Load(framePng[f + 1]);
			byte[] px2 = shotImage5.Px;
			int num51 = -1;
			int num52 = int.MaxValue;
			for (int i = 0; i < shotImage5.Height; i++)
			{
				if (num51 >= 0)
				{
					break;
				}
				for (int j = 0; j < shotImage5.Width; j++)
				{
					if (IsMark(px2, (i * shotImage5.Width + j) * 4))
					{
						num51 = i;
						num52 = j;
						break;
					}
				}
			}
			if (num51 < 0)
			{
				throw new InvalidOperationException($"кадр {f + 1}: метка не найдена - не могу выровнять HUD");
			}
			for (int k = num51; k < Math.Min(shotImage5.Height, num51 + (int)z + 1); k++)
			{
				for (int l = Math.Max(0, num52 - 1); l < Math.Min(shotImage5.Width, num52 + (int)z + 1); l++)
				{
					int num53 = (k * shotImage5.Width + l) * 4;
					if (IsMark(px2, num53))
					{
						px2[num53] = (px2[num53 + 1] = (px2[num53 + 2] = (px2[num53 + 3] = 0)));
					}
				}
			}
			int num54 = (int)Math.Ceiling(z);
			for (int n = Math.Max(0, num51 - 2); n < Math.Min(shotImage5.Height, num51 + num54 + 2); n++)
			{
				for (int num55 = Math.Max(0, num52 - 2); num55 < Math.Min(shotImage5.Width, num52 + num54 + 2); num55++)
				{
					int num56 = (n * shotImage5.Width + num55) * 4;
					if (px2[num56] > 150 && px2[num56 + 1] < 100 && px2[num56 + 2] > 150)
					{
						px2[num56] = (px2[num56 + 1] = (px2[num56 + 2] = (px2[num56 + 3] = 0)));
					}
				}
			}
			double num57 = (double)num52 - -12.0 * z;
			double num58 = (double)num51 - -12.0 * z;
			int num59 = (int)Math.Round(num57 + stage.X0 * z);
			int num60 = (int)Math.Round(num58 + stage.Y0 * z);
			int num61 = (int)Math.Round(num57 + stage.X1 * z);
			int num62 = (int)Math.Round(num58 + stage.Y1 * z);
			for (int num63 = 0; num63 < shotImage5.Height; num63++)
			{
				for (int num64 = 0; num64 < shotImage5.Width; num64++)
				{
					if (num64 < num59 || num64 >= num61 || num63 < num60 || num63 >= num62)
					{
						int num65 = (num63 * shotImage5.Width + num64) * 4;
						if (px2[num65 + 3] != 0)
						{
							if (f == 0 && px2[num65 + 3] > 8)
							{
								overflow = Math.Max(overflow, (double)Math.Max(Math.Max(num59 - num64, num64 + 1 - num61), Math.Max(num60 - num63, num63 + 1 - num62)) / z);
							}
							if (a.ClipStage)
							{
								px2[num65] = (px2[num65 + 1] = (px2[num65 + 2] = (px2[num65 + 3] = 0)));
							}
						}
					}
				}
			}
			return (Img: shotImage5, Ox: num57, Oy: num58);
		}
		XElement Place(string cid, int depth, M m3, Cx? cx4 = null)
		{
			XElement xElement8 = new XElement(template);
			xElement8.RemoveNodes();
			xElement8.Attribute("name")?.Remove();
			xElement8.SetAttributeValue("type", "PlaceObject2Tag");
			xElement8.SetAttributeValue("characterId", cid);
			xElement8.SetAttributeValue("depth", depth.ToString(CultureInfo.InvariantCulture));
			xElement8.SetAttributeValue("placeFlagHasCharacter", "true");
			xElement8.SetAttributeValue("placeFlagHasName", "false");
			xElement8.SetAttributeValue("placeFlagMove", "false");
			xElement8.SetAttributeValue("placeFlagHasColorTransform", "false");
			xElement8.SetAttributeValue("placeFlagHasClipDepth", "false");
			xElement8.SetAttributeValue("placeFlagHasRatio", "false");
			xElement8.SetAttributeValue("placeFlagHasClipActions", "false");
			xElement8.SetAttributeValue("clipDepth", "0");
			xElement8.SetAttributeValue("ratio", "0");
			WriteM(xElement8, m3);
			if (cx4.HasValue)
			{
				Cx valueOrDefault3 = cx4.GetValueOrDefault();
				SetCx(xElement8, valueOrDefault3);
			}
			return xElement8;
		}
		(M, Cx) Props(Obj o, State st)
		{
			string? name = o.Name;
			M m3 = o.M;
			Cx c2 = o.C;
			Cx p = o.PC;
			bool flag3 = true;
			Cx c3 = c2;
			M c4 = m3;
			string text29 = name;
			switch (text29)
			{
			case "healthBar":
				c4 = c4.WithXScale((double)st.Hp / 100.0);
				flag3 = st.Hp > 0;
				break;
			case "armourBar":
				c4 = c4.WithXScale((double)st.Ar / 100.0 * info.MpMod);
				flag3 = st.Ar > 0;
				break;
			case "armourTrough":
				c4 = c4.WithXScale(info.MpMod);
				break;
			case "healthBarRed":
				c4 = c4.WithXScale((double)st.RedXs / 100.0);
				c3 = c3.WithAlpha(st.RedAlpha);
				flag3 = st.RedAlpha > 0.003;
				break;
			default:
				if (HitMcs.Contains(text29) || st.Alphas.ContainsKey(text29))
				{
					double valueOrDefault3 = st.Alphas.GetValueOrDefault(text29, 0.0);
					if (o.Flat)
					{
						p = p.WithAlpha(valueOrDefault3);
					}
					else
					{
						c3 = c3.WithAlpha(valueOrDefault3);
					}
					flag3 = valueOrDefault3 > 0.003;
				}
				break;
			case "healthTrough":
			case null:
				break;
			}
			c4 = M.Mul(o.PM, c4);
			c3 = Cx.Mul(p, c3);
			if (!flag3)
			{
				c3 = c3.WithAlpha(0.0);
				c4 = new M(0.0, 0.0, 0.0, 0.0, c4.Tx, c4.Ty);
			}
			return (c4, c3);
		}
		static int RankLe(List<int> depths, int v)
		{
			return depths.Count((int x) => x <= v) - 1;
		}
	}

	private static bool IsMark(byte[] px, int i)
	{
		if (px[i + 3] > 200 && px[i] > 230 && px[i + 1] < 40)
		{
			return px[i + 2] > 230;
		}
		return false;
	}

	private static AsInfoT AsInfo(string s)
	{
		List<double> list = (from m in Regex.Matches(s, "multiplayerScaleModifier\\s*=\\s*([\\d.]+)")
			select D(m.Groups[1].Value)).ToList();
		string item = FnBody(s, "SETUP_HEALTH_ARMOUR").Body;
		Match match = ((item != null) ? Regex.Match(item, "attachMovie\\(\"depth_bar\",\"depth_bar\",\\d+,\\{_x:(-?[\\d.]+),_y:(-?[\\d.]+)\\}\\)") : Match.Empty);
		if (!match.Success)
		{
			match = Regex.Match(s, "attachMovie\\(\"depth_bar\",\"depth_bar\",\\d+,\\{_x:(-?[\\d.]+),_y:(-?[\\d.]+)\\}\\)");
		}
		return new AsInfoT((list.Count > 0) ? list.Max() : 2.049, match.Success ? D(match.Groups[1].Value) : 10.0, match.Success ? D(match.Groups[2].Value) : 103.0, Regex.IsMatch(s, "distanceToSurfaceTF\\.text\\s*=\\s*(newHealthValue|this\\.currentHealthValue)"));
	}

	private static Dictionary<string, string> TextTargets(string s)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		foreach (Match item in Regex.Matches(s, "this\\.(\\w+)\\s*=\\s*this\\.HEALTH_ARMOUR_ABILITY\\.(\\w+)\\s*;"))
		{
			dictionary[item.Groups[1].Value] = item.Groups[2].Value;
		}
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>();
		foreach (Match item2 in Regex.Matches(s, "this\\.(?:HEALTH_ARMOUR_ABILITY\\.)?(\\w+)\\.text\\s*=\\s*([\\w.]+)"))
		{
			string valueOrDefault = dictionary.GetValueOrDefault(item2.Groups[1].Value, item2.Groups[1].Value);
			string value = item2.Groups[2].Value;
			if ((value == "newHealthValue" || value == "this.currentHealthValue") ? true : false)
			{
				dictionary2[valueOrDefault] = "hp";
			}
			else if ((value == "newArmourValue" || value == "this.currentArmourValue") ? true : false)
			{
				dictionary2[valueOrDefault] = "ar";
			}
		}
		return dictionary2;
	}

	private static Dictionary<string, int> StoppedClips(string s)
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>();
		foreach (Match item in Regex.Matches(s, "(?:HEALTH_ARMOUR_ABILITY|HEALTH_ARMOUR_BAR_MC)\\.(\\w+)\\.stop\\(\\)"))
		{
			dictionary[item.Groups[1].Value] = 1;
		}
		if (Regex.IsMatch(s, "bar_bg\\.gotoAndStop\\(2\\)"))
		{
			dictionary["bar_bg"] = 2;
		}
		return dictionary;
	}

	internal static Dictionary<string, Cx> BarTints(string s, bool big, List<string> notes)
	{
		Dictionary<string, Cx> o = new Dictionary<string, Cx>();
		string item = FnBody(s, "SETUP_HEALTH_ARMOUR").Body;
		if (string.IsNullOrEmpty(item))
		{
			return o;
		}
		string text = ResolveIf(ResolveIf(ResolveIf(item, "this\\.healthLow\\s*==\\s*true\\b", truth: false), "this\\.mapType\\s*==\\s*1\\b", !big), "this\\.mapType\\s*!=\\s*1\\b", big);
		Regex rx = new Regex("this\\.(?<lv>colour\\w+)\\s*=\\s*\\{\\s*r\\s*:\\s*(?<r>\\d+)\\s*,\\s*g\\s*:\\s*(?<g>\\d+)\\s*,\\s*b\\s*:\\s*(?<b>\\d+)|this\\.(?<nv>colour\\w+)\\s*=\\s*new\\s+[\\w.]*HudColour\\(\\)|setHudColour\\(\\s*[\\w.]*?HudColour\\.(?<hud>\\w+)\\s*,\\s*this\\.(?<hv>colour\\w+)\\s*\\)|this\\.(?<alias>\\w+)\\s*=\\s*this\\.HEALTH_ARMOUR_BAR_MC\\.(?<inst>\\w+)\\s*;|Colour\\.Colourise\\(\\s*this\\.(?<tgt>[\\w.]+)\\s*,(?<args>[^()]*)\\)");
		Dictionary<string, (int R, int G, int B, string Src)?> vars = new Dictionary<string, (int, int, int, string)?>();
		Dictionary<string, string> alias = new Dictionary<string, string>();
		Scan(s.Replace(item, ""), apply: false);
		Scan(text, apply: true);
		foreach (var (value, cx2) in o.OrderBy((KeyValuePair<string, Cx> kv) => kv.Key, StringComparer.Ordinal))
		{
			notes.Add($"{value}: цвет скрипта {cx2.Ar + 255},{cx2.Ag + 255},{cx2.Ab + 255} (Colourise)");
		}
		return o;
		void Scan(string input, bool apply)
		{
			foreach (Match item2 in rx.Matches(input))
			{
				if (item2.Groups["lv"].Success)
				{
					vars[item2.Groups["lv"].Value] = (int.Parse(item2.Groups["r"].Value, CultureInfo.InvariantCulture), int.Parse(item2.Groups["g"].Value, CultureInfo.InvariantCulture), int.Parse(item2.Groups["b"].Value, CultureInfo.InvariantCulture), "числа");
				}
				else if (item2.Groups["nv"].Success)
				{
					vars[item2.Groups["nv"].Value] = null;
				}
				else if (item2.Groups["hud"].Success)
				{
					string value2 = item2.Groups["hud"].Value;
					vars[item2.Groups["hv"].Value] = (KnownHud.TryGetValue(value2, out (int, int, int) value3) ? (value3.Item1, value3.Item2, value3.Item3, value2) : (0, 0, 0, "?" + value2));
				}
				else if (item2.Groups["alias"].Success)
				{
					alias[item2.Groups["alias"].Value] = item2.Groups["inst"].Value;
				}
				else if (apply)
				{
					string value4 = item2.Groups["tgt"].Value;
					string text3;
					if (!value4.StartsWith("HEALTH_ARMOUR_BAR_MC.", StringComparison.Ordinal))
					{
						text3 = alias.GetValueOrDefault(value4);
					}
					else
					{
						string text4 = value4;
						int length = "HEALTH_ARMOUR_BAR_MC.".Length;
						text3 = text4.Substring(length, text4.Length - length);
					}
					string text5 = text3;
					if (text5 != null && !text5.Contains('.'))
					{
						string[] array = (from x in item2.Groups["args"].Value.Split(',')
							select x.Trim()).ToArray();
						if (array.Length >= 3)
						{
							(int, int, int, string)? tuple = null;
							Match match2 = Regex.Match(array[0], "^this\\.(colour\\w+)\\.r$");
							if (match2.Success && array[1] == "this." + match2.Groups[1].Value + ".g" && array[2] == "this." + match2.Groups[1].Value + ".b")
							{
								tuple = vars.GetValueOrDefault(match2.Groups[1].Value);
							}
							else if (array.Take(3).All((string x) => Regex.IsMatch(x, "^\\d+$")))
							{
								tuple = (int.Parse(array[0], CultureInfo.InvariantCulture), int.Parse(array[1], CultureInfo.InvariantCulture), int.Parse(array[2], CultureInfo.InvariantCulture), "числа");
							}
							if (tuple.HasValue)
							{
								(int, int, int, string) valueOrDefault = tuple.GetValueOrDefault();
								if (!valueOrDefault.Item4.StartsWith('?'))
								{
									double num = ((array.Length > 3 && double.TryParse(array[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var result)) ? (result / 100.0) : 1.0);
									o[text5] = new Cx(256, 256, 256, (int)Math.Round(256.0 * num), valueOrDefault.Item1 - 255, valueOrDefault.Item2 - 255, valueOrDefault.Item3 - 255, 0);
									continue;
								}
							}
							o.Remove(text5);
							if (tuple.HasValue)
							{
								(int, int, int, string) valueOrDefault2 = tuple.GetValueOrDefault();
								List<string> list = notes;
								string text4 = valueOrDefault2.Item4;
								list.Add(text5 + ": " + text4.Substring(1, text4.Length - 1) + " - цвет в игре не подтверждён, арт");
							}
						}
					}
				}
			}
		}
	}

	private static string ResolveIf(string s, string cond, bool truth)
	{
		Regex regex = new Regex("if\\s*\\(\\s*" + cond + "[^{]*\\{");
		Match match = regex.Match(s);
		while (match.Success)
		{
			int num = match.Index + match.Length - 1;
			string text = BlockFrom(s, num);
			int num2 = Math.Min(s.Length, num + 2 + text.Length);
			string text2 = null;
			string text3 = s;
			int num3 = num2;
			Match match2 = Regex.Match(text3.Substring(num3, text3.Length - num3), "^\\s*else\\s*\\{");
			if (match2.Success)
			{
				int num4 = num2 + match2.Length - 1;
				text2 = BlockFrom(s, num4);
				num2 = Math.Min(s.Length, num4 + 2 + text2.Length);
			}
			string text4 = s.Substring(0, match.Index);
			string text5 = (truth ? text : (text2 ?? ""));
			text3 = s;
			num3 = num2;
			s = text4 + text5 + text3.Substring(num3, text3.Length - num3);
			match = regex.Match(s);
		}
		return s;
	}

	private static string BlockFrom(string text, int i)
	{
		int num = 0;
		for (int j = i; j < text.Length; j++)
		{
			if (text[j] == '{')
			{
				num++;
			}
			else if (text[j] == '}' && --num == 0)
			{
				return text.Substring(i + 1, j - i - 1);
			}
		}
		int num2 = i + 1;
		return text.Substring(num2, text.Length - num2);
	}

	private static (string? Body, List<string> Params) FnBody(string text, string name)
	{
		Match match = Regex.Match(text, "function\\s+" + name + "\\s*\\(([^)]*)\\)\\s*\\{");
		if (!match.Success)
		{
			return (Body: null, Params: new List<string>());
		}
		return (Body: BlockFrom(text, match.Index + match.Length - 1), Params: (from x in match.Groups[1].Value.Split(',')
			select x.Trim() into x
			where x.Length > 0
			select x).ToList());
	}

	private static (string Branch, List<string> Params) DamageBranch(string text, string fn, string cond)
	{
		var (text2, item) = FnBody(text, fn);
		if (string.IsNullOrEmpty(text2))
		{
			return (Branch: "", Params: new List<string>());
		}
		Match match = Regex.Match(text2, cond);
		if (!match.Success)
		{
			return (Branch: "", Params: item);
		}
		int num = text2.IndexOf('{', match.Index + match.Length);
		return (Branch: (num >= 0) ? BlockFrom(text2, num) : "", Params: item);
	}

	private static List<HitFx> DamageEffects(string text, string branch, List<string> ps)
	{
		List<HitFx> list = new List<HitFx>();
		foreach (Match item2 in Regex.Matches(branch, "this\\.(\\w+)\\(([^()]*)\\)"))
		{
			string item = FnBody(text, item2.Groups[1].Value).Body;
			if (string.IsNullOrEmpty(item))
			{
				continue;
			}
			Match match2 = Regex.Match(item, "HEALTH_ARMOUR_ABILITY\\.(\\w+)\\._visible\\s*=\\s*(\\w+)");
			if (match2.Success)
			{
				string text2 = item2.Groups[2].Value.Split(',')[0].Trim();
				if (text2 == "true" || ps.Contains(text2))
				{
					string value = match2.Groups[1].Value;
					Match match3 = Regex.Match(item, "\\." + value + "\\._alpha\\s*=\\s*([\\d.]+)");
					Match match4 = Regex.Match(item, "fadeTime\\s*=\\s*([\\d.]+)");
					Match match5 = Regex.Match(item, "delay\\s*:\\s*([\\d.]+)");
					list.Add(new HitFx(value, match3.Success ? (D(match3.Groups[1].Value) / 100.0) : 1.0, match4.Success ? D(match4.Groups[1].Value) : 1.5, match5.Success ? D(match5.Groups[1].Value) : 0.0));
				}
			}
		}
		return list;
	}

	private static Hits HitInfo(string text)
	{
		(string Branch, List<string> Params) tuple = DamageBranch(text, "SET_PLAYER_HEALTH", "if\\s*\\(\\s*newHealthValue\\s*<\\s*this\\.currentHealthValue");
		string item = tuple.Branch;
		List<string> item2 = tuple.Params;
		(string Branch, List<string> Params) tuple2 = DamageBranch(text, "SET_PLAYER_ARMOUR", "if\\s*\\(\\s*newArmourValue\\s*<\\s*this\\.currentArmourValue");
		string item3 = tuple2.Branch;
		List<string> item4 = tuple2.Params;
		HitRed red = null;
		if (item.Contains("healthBarRed"))
		{
			Match match = Regex.Match(item, "healthBarRed\\._alpha\\s*=\\s*([\\d.]+)");
			Match match2 = Regex.Match(item, "TweenStarLite\\.to\\(this\\.HEALTH_ARMOUR_BAR_MC\\.healthBarRed,\\s*([\\d.]+)");
			red = new HitRed(match.Success ? (D(match.Groups[1].Value) / 100.0) : 0.85, match2.Success ? D(match2.Groups[1].Value) : 0.5);
		}
		return new Hits
		{
			Hp = DamageEffects(text, item, item2),
			Ar = DamageEffects(text, item3, item4),
			Red = red
		};
	}

	private static (List<HitEvent>, int) Timeline(Options a)
	{
		List<HitEvent> list = new List<HitEvent>();
		int num = a.Hp;
		int num2 = a.Ar;
		double num3 = a.Lead;
		while (a.Anim)
		{
			int num4 = Math.Max(0, num2 - a.Step);
			int num5 = num - (a.Step - (num2 - num4));
			if (num5 < a.MinHp)
			{
				break;
			}
			list.Add(new HitEvent(Math.Round(num3, 3), num5, num4, num, num2));
			num = num5;
			num2 = num4;
			num3 += a.Every;
		}
		if (list.Count == 0)
		{
			return (list, 1);
		}
		return (list, (int)Math.Round((list[list.Count - 1].T + a.Tail) * a.Fps));
	}

	private static State StateAt(Options a, List<HitEvent> events, Hits hits, double tt)
	{
		int hp = a.Hp;
		int ar = a.Ar;
		Dictionary<string, (double, HitFx)> dictionary = new Dictionary<string, (double, HitFx)>();
		(double, int)? tuple = null;
		foreach (HitEvent @event in events)
		{
			if (@event.T > tt + 1E-06)
			{
				break;
			}
			if (@event.Ar < @event.PrevAr)
			{
				foreach (HitFx item3 in hits.Ar)
				{
					dictionary[item3.Mc] = (@event.T, item3);
				}
			}
			if (@event.Hp < @event.PrevHp)
			{
				foreach (HitFx item4 in hits.Hp)
				{
					dictionary[item4.Mc] = (@event.T, item4);
				}
				tuple = (@event.T, @event.PrevHp);
			}
			hp = @event.Hp;
			ar = @event.Ar;
		}
		Dictionary<string, double> dictionary2 = new Dictionary<string, double>();
		foreach (KeyValuePair<string, (double, HitFx)> item5 in dictionary)
		{
			item5.Deconstruct(out var key, out var value);
			(double, HitFx) tuple2 = value;
			string key2 = key;
			double item = tuple2.Item1;
			HitFx item2 = tuple2.Item2;
			double num = tt - item;
			double num2 = ((num <= item2.Delay) ? 1.0 : Math.Max(0.0, 1.0 - (num - item2.Delay) / item2.Fade));
			dictionary2[key2] = item2.Alpha * num2;
		}
		int redXs = 0;
		double redAlpha = 0.0;
		if (tuple.HasValue)
		{
			(double, int) valueOrDefault = tuple.GetValueOrDefault();
			HitRed red = hits.Red;
			if ((object)red != null)
			{
				redXs = valueOrDefault.Item2;
				redAlpha = red.Alpha * Math.Max(0.0, 1.0 - (tt - valueOrDefault.Item1) / red.Fade);
			}
		}
		return new State(hp, ar, dictionary2, redXs, redAlpha);
	}

	private static string T(XElement e)
	{
		return ((string?)e.Attribute("type")) ?? "";
	}

	private static string? A(XElement e, string n)
	{
		return (string?)e.Attribute(n);
	}

	private static int I(XElement e, string n, int def = 0)
	{
		string text = A(e, n);
		if (text == null)
		{
			return def;
		}
		return int.Parse(text, CultureInfo.InvariantCulture);
	}

	private static double D(string s)
	{
		return double.Parse(s, CultureInfo.InvariantCulture);
	}

	private static string F(double v)
	{
		return v.ToString("R", CultureInfo.InvariantCulture);
	}

	private static bool IsPlainLeafName(string name)
	{
		if (!string.IsNullOrWhiteSpace(name) && name.IndexOfAny(new char[2] { '/', '\\' }) < 0 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
		{
			return SafePath.IsSafeRelative(name);
		}
		return false;
	}

	private static string WriteBlankTexture(string work)
	{
		using MagickImage magickImage = new MagickImage(MagickColors.Transparent, 1u, 1u);
		magickImage.Format = MagickFormat.Png32;
		magickImage.Write(Path.Combine(work, "__mg_blank_tex.png"));
		return "__mg_blank_tex.png";
	}

	private static void InsertAt(XElement parent, int index, XElement e)
	{
		List<XElement> list = parent.Elements().ToList();
		if (index >= list.Count)
		{
			parent.Add(e);
		}
		else
		{
			list[index].AddBeforeSelf(e);
		}
	}

	private static (Dictionary<string, XElement> ById, List<string> Order) CharsIndex(XElement tags)
	{
		Dictionary<string, XElement> dictionary = new Dictionary<string, XElement>();
		List<string> list = new List<string>();
		foreach (XElement item in tags.Elements())
		{
			string text = A(item, "spriteId") ?? A(item, "shapeId") ?? A(item, "characterID") ?? A(item, "fontId");
			if (T(item).StartsWith("Define", StringComparison.Ordinal) && text != null && dictionary.TryAdd(text, item))
			{
				list.Add(text);
			}
		}
		return (ById: dictionary, Order: list);
	}

	public static Dictionary<string, string> ExportsOf(XElement tags)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		foreach (XElement item in from x in tags.Elements()
			where T(x) == "ExportAssetsTag"
			select x)
		{
			foreach (var (xElement, xElement2) in item.Element("tags").Elements().Zip(item.Element("names").Elements()))
			{
				dictionary[xElement2.Value] = xElement.Value;
			}
		}
		return dictionary;
	}

	public static HashSet<string> ImportsOf(XElement tags)
	{
		return tags.Elements().Where((XElement x) =>
		{
			string text = T(x);
			return (text == "ImportAssets2Tag" || text == "ImportAssetsTag") ? true : false;
		}).SelectMany((XElement x) => from n in x.Element("names").Elements()
			select n.Value)
			.ToHashSet();
	}

	private static List<XElement> Placements(XElement sprite)
	{
		return (from p in sprite.Element("subTags").Elements()
			where T(p).StartsWith("PlaceObject", StringComparison.Ordinal)
			select p).ToList();
	}

	private static List<XElement> FirstFrame(XElement sprite)
	{
		List<XElement> list = new List<XElement>();
		foreach (XElement item in sprite.Element("subTags").Elements())
		{
			if (T(item) == "ShowFrameTag")
			{
				break;
			}
			if (T(item).StartsWith("PlaceObject", StringComparison.Ordinal))
			{
				list.Add(item);
			}
		}
		return list;
	}

	private static double[] ShapeBounds(XElement it)
	{
		XElement e = it.Element("shapeBounds");
		return new double[4]
		{
			D(A(e, "Xmin")),
			D(A(e, "Ymin")),
			D(A(e, "Xmax")),
			D(A(e, "Ymax"))
		};
	}

	private static double[]? SpriteRect(Dictionary<string, XElement> byId, string sid)
	{
		if (!byId.TryGetValue(sid, out XElement value))
		{
			return null;
		}
		if (T(value).StartsWith("DefineShape", StringComparison.Ordinal))
		{
			return ShapeBounds(value);
		}
		if (T(value) != "DefineSpriteTag")
		{
			return null;
		}
		List<double> list = new List<double>();
		List<double> list2 = new List<double>();
		foreach (XElement item in Placements(value))
		{
			string text = A(item, "characterId");
			double[] array = ((text != null) ? SpriteRect(byId, text) : null);
			if (array == null)
			{
				continue;
			}
			XElement xElement = item.Element("matrix");
			int num;
			double num2;
			if (xElement != null)
			{
				num = ((A(xElement, "hasScale") == "true") ? 1 : 0);
				if (num != 0)
				{
					num2 = D(A(xElement, "scaleX"));
					goto IL_00d6;
				}
			}
			else
			{
				num = 0;
			}
			num2 = 1.0;
			goto IL_00d6;
			IL_00d6:
			double num3 = num2;
			double num4 = ((num != 0) ? D(A(xElement, "scaleY")) : 1.0);
			double num5 = ((xElement != null) ? I(xElement, "translateX") : 0);
			double num6 = ((xElement != null) ? I(xElement, "translateY") : 0);
			list.Add(array[0] * num3 + num5);
			list.Add(array[2] * num3 + num5);
			list2.Add(array[1] * num4 + num6);
			list2.Add(array[3] * num4 + num6);
		}
		if (list.Count <= 0)
		{
			return null;
		}
		return new double[4]
		{
			list.Min(),
			list2.Min(),
			list.Max(),
			list2.Max()
		};
	}

	private static XElement SnapshotSprite(XElement sprite, int frame, string newId)
	{
		Dictionary<string, XElement> dictionary = new Dictionary<string, XElement>();
		int num = 0;
		foreach (XElement item in sprite.Element("subTags").Elements())
		{
			string text = T(item);
			if (text == "ShowFrameTag")
			{
				if (++num >= frame)
				{
					break;
				}
			}
			else if (text.StartsWith("RemoveObject", StringComparison.Ordinal))
			{
				dictionary.Remove(A(item, "depth") ?? "");
			}
			else
			{
				if (!text.StartsWith("PlaceObject", StringComparison.Ordinal))
				{
					continue;
				}
				string key = A(item, "depth") ?? "0";
				if (A(item, "placeFlagMove") == "true" && dictionary.TryGetValue(key, out var value))
				{
					if (A(item, "placeFlagHasCharacter") == "true")
					{
						value.SetAttributeValue("characterId", A(item, "characterId"));
					}
					string[] array = new string[2] { "matrix", "colorTransform" };
					foreach (string text2 in array)
					{
						XElement xElement = item.Element(text2);
						if (xElement != null)
						{
							value.Element(text2)?.Remove();
							value.Add(new XElement(xElement));
							value.SetAttributeValue((text2 == "matrix") ? "placeFlagHasMatrix" : "placeFlagHasColorTransform", "true");
						}
					}
				}
				else
				{
					XElement xElement2 = new XElement(item);
					xElement2.SetAttributeValue("placeFlagMove", "false");
					dictionary[key] = xElement2;
				}
			}
		}
		XElement xElement3 = new XElement("subTags", from kv in dictionary
			orderby int.Parse(kv.Key, CultureInfo.InvariantCulture)
			select kv.Value);
		xElement3.Add(new XElement("item", new XAttribute("type", "ShowFrameTag"), new XAttribute("forceWriteAsLong", "false")));
		return new XElement("item", new XAttribute("type", "DefineSpriteTag"), new XAttribute("forceWriteAsLong", "true"), new XAttribute("frameCount", "1"), new XAttribute("hasEndTag", "true"), new XAttribute("spriteId", newId), xElement3);
	}

	private static int HudCycle(Dictionary<string, XElement> byId, IEnumerable<string?> chars, HashSet<string?> skip)
	{
		HashSet<string> seen = new HashSet<string>();
		HashSet<int> counts = new HashSet<int>();
		foreach (string @char in chars)
		{
			Walk(@char);
		}
		long num = 1L;
		foreach (int item in counts)
		{
			num = num * item / Gcd(num, item);
			if (num > 300)
			{
				return 300;
			}
		}
		return (int)num;
		void Walk(string? cid)
		{
			if (cid == null || skip.Contains(cid) || !seen.Add(cid) || !byId.TryGetValue(cid, out XElement value) || T(value) != "DefineSpriteTag")
			{
				return;
			}
			int num2 = I(value, "frameCount", 1);
			if (num2 > 1)
			{
				counts.Add(num2);
			}
			foreach (XElement item2 in value.Element("subTags").Elements())
			{
				if (T(item2).StartsWith("PlaceObject", StringComparison.Ordinal))
				{
					string text = A(item2, "characterId");
					if (text != null && A(item2, "placeFlagHasCharacter") != "false")
					{
						Walk(text);
					}
				}
			}
		}
	}

	private static long Gcd(long a, long b)
	{
		while (b != 0L)
		{
			long num = b;
			b = a % b;
			a = num;
		}
		return a;
	}

	private static M ReadM(XElement p)
	{
		XElement xElement = p.Element("matrix");
		if (xElement == null)
		{
			return M.Id;
		}
		bool flag = A(xElement, "hasScale") == "true";
		bool flag2 = A(xElement, "hasRotate") == "true";
		return new M(flag ? D(A(xElement, "scaleX")) : 1.0, flag2 ? D(A(xElement, "rotateSkew0")) : 0.0, flag2 ? D(A(xElement, "rotateSkew1")) : 0.0, flag ? D(A(xElement, "scaleY")) : 1.0, I(xElement, "translateX"), I(xElement, "translateY"));
	}

	private static void WriteM(XElement p, M m)
	{
		p.Elements("matrix").Remove();
		bool flag = Math.Abs(m.B) > 1E-09 || Math.Abs(m.C) > 1E-09;
		p.Add(new XElement("matrix", new XAttribute("type", "MATRIX"), new XAttribute("hasScale", "true"), new XAttribute("hasRotate", flag ? "true" : "false"), new XAttribute("nScaleBits", "31"), new XAttribute("nRotateBits", flag ? "31" : "0"), new XAttribute("nTranslateBits", "31"), new XAttribute("scaleX", F(m.A)), new XAttribute("scaleY", F(m.D)), new XAttribute("rotateSkew0", F(m.B)), new XAttribute("rotateSkew1", F(m.C)), new XAttribute("translateX", ((long)Math.Round(m.Tx)).ToString(CultureInfo.InvariantCulture)), new XAttribute("translateY", ((long)Math.Round(m.Ty)).ToString(CultureInfo.InvariantCulture))));
		p.SetAttributeValue("placeFlagHasMatrix", "true");
	}

	private static Cx ReadCx(XElement p)
	{
		XElement c = p.Element("colorTransform");
		if (c == null)
		{
			return Cx.Id;
		}
		bool mt = A(c, "hasMultTerms") == "true";
		bool at = A(c, "hasAddTerms") == "true";
		return new Cx(Mu("red"), Mu("green"), Mu("blue"), Mu("alpha"), Ad("red"), Ad("green"), Ad("blue"), Ad("alpha"));
		int Ad(string k)
		{
			if (!at)
			{
				return 0;
			}
			return I(c, k + "AddTerm");
		}
		int Mu(string k)
		{
			if (!mt)
			{
				return 256;
			}
			return I(c, k + "MultTerm", 256);
		}
	}

	private static void SetCx(XElement p, Cx c)
	{
		p.Elements("colorTransform").Remove();
		p.Add(new XElement("colorTransform", new XAttribute("type", "CXFORMWITHALPHA"), new XAttribute("hasMultTerms", "true"), new XAttribute("hasAddTerms", "true"), new XAttribute("nbits", "15"), new XAttribute("redMultTerm", S(c.Mr)), new XAttribute("greenMultTerm", S(c.Mg)), new XAttribute("blueMultTerm", S(c.Mb)), new XAttribute("alphaMultTerm", S(c.Ma)), new XAttribute("redAddTerm", S(c.Ar)), new XAttribute("greenAddTerm", S(c.Ag)), new XAttribute("blueAddTerm", S(c.Ab)), new XAttribute("alphaAddTerm", S(c.Aa))));
		p.SetAttributeValue("placeFlagHasColorTransform", "true");
		static string S(int v)
		{
			return v.ToString(CultureInfo.InvariantCulture);
		}
	}

	private static TextField EditField(XElement p, XElement et, double dx, double dy, string field, Dictionary<string, string> importNames, int depth, string? alphaMc)
	{
		XElement xElement = p.Element("matrix");
		XElement e = et.Element("bounds");
		XElement xElement2 = et.Element("textColor");
		int num;
		double num2;
		if (xElement != null)
		{
			num = ((A(xElement, "hasScale") == "true") ? 1 : 0);
			if (num != 0)
			{
				num2 = D(A(xElement, "scaleX"));
				goto IL_006c;
			}
		}
		else
		{
			num = 0;
		}
		num2 = 1.0;
		goto IL_006c;
		IL_006c:
		double num3 = num2;
		double num4 = ((num != 0) ? D(A(xElement, "scaleY")) : 1.0);
		double num5 = ((xElement != null) ? ((double)I(xElement, "translateX") / 20.0) : 0.0);
		double num6 = ((xElement != null) ? ((double)I(xElement, "translateY") / 20.0) : 0.0);
		Shadow shadow = null;
		foreach (XElement item in from x in p.DescendantsAndSelf("item")
			where T(x) == "DROPSHADOWFILTER"
			select x)
		{
			XElement e2 = item.Element("dropShadowColor");
			shadow = new Shadow(D(A(item, "angle")), D(A(item, "blurX")), D(A(item, "distance")), (byte)I(e2, "red"), (byte)I(e2, "green"), (byte)I(e2, "blue"), (byte)I(e2, "alpha"));
		}
		string text = A(et, "fontId");
		return new TextField(field, (text != null) ? importNames.GetValueOrDefault(text) : null, (double)I(et, "fontHeight") / 20.0 * num4, num3, num4, dx + num5 + (double)I(e, "Xmin") / 20.0 * num3, dx + num5 + (double)I(e, "Xmax") / 20.0 * num3, dy + num6 + (double)I(e, "Ymin") / 20.0 * num4, I(et, "align"), (xElement2 != null) ? ((byte)I(xElement2, "red")) : byte.MaxValue, (xElement2 != null) ? ((byte)I(xElement2, "green")) : byte.MaxValue, (xElement2 != null) ? ((byte)I(xElement2, "blue")) : byte.MaxValue, (xElement2 != null) ? ((byte)I(xElement2, "alpha")) : byte.MaxValue, shadow, depth, alphaMc, A(p, "name"));
	}

	public static string? TtfFor(string? ttfDir, string? exportName)
	{
		if (ttfDir == null || exportName == null || !Directory.Exists(ttfDir))
		{
			return null;
		}
		foreach (string item in Directory.GetFiles(ttfDir).Select(Path.GetFileName).OrderBy((string x) => x, StringComparer.Ordinal))
		{
			int num = item.IndexOf('_');
			string text;
			if (num < 0)
			{
				text = "";
			}
			else
			{
				string text2 = item;
				int num2 = num + 1;
				text = text2.Substring(num2, text2.Length - num2);
			}
			string text3 = text;
			if (text3.StartsWith(exportName + "_", StringComparison.Ordinal))
			{
				string text2 = text3;
				int num2 = exportName.Length + 1;
				string text4 = text2.Substring(num2, text2.Length - num2);
				if (!text4.StartsWith("cond_", StringComparison.Ordinal) && !text4.StartsWith("MPTimer_", StringComparison.Ordinal) && !text4.StartsWith("NOT_GAMERNAME_", StringComparison.Ordinal))
				{
					return Path.Combine(ttfDir, item);
				}
			}
		}
		return null;
	}

	private static void DrawText(ShotImage canvas, TextField t, string text, double z, string? ttfDir, double alpha, List<string> notes)
	{
		string text2 = TtfFor(ttfDir, t.Font);
		if (text2 == null)
		{
			if (!notes.Contains("нет TTF для " + t.Font))
			{
				notes.Add("нет TTF для " + t.Font);
			}
		}
		else if (t.Sx != 0.0 && t.Sy != 0.0 && !(t.Size <= 0.0))
		{
			int sizePx = Math.Max(1, (int)Math.Round(t.Size * z));
			double num = t.Sx / t.Sy;
			double num2 = t.X0 * z + 2.0 * t.Sx * z;
			double num3 = t.X1 * z - 2.0 * t.Sx * z;
			double a = t.Y0 * z + 2.0 * t.Sy * z;
			var (array, num4, num5, num6) = ShotMask.Text(text2, sizePx, text);
			if (Math.Abs(num - 1.0) > 0.01)
			{
				(array, num4) = ShotMask.StretchX(array, num4, num5, num);
			}
			double num7 = num6 * num;
			double a2;
			if (t.Align != 0)
			{
				a2 = ((t.Align == 1) ? (num3 - num7) : ((num2 + num3 - num7) / 2.0));
			}
			else
			{
				a2 = num2;
			}
			int num8 = (int)Math.Round(a2);
			int num9 = (int)Math.Round(a);
			int num10 = 0;
			int num11 = 0;
			int num12 = 2;
			double num13 = 0.0;
			Shadow shadow = t.Shadow;
			if ((object)shadow != null)
			{
				num10 = (int)Math.Round(Math.Cos(shadow.Angle) * shadow.Dist * t.Sy * z);
				num11 = (int)Math.Round(Math.Sin(shadow.Angle) * shadow.Dist * t.Sy * z);
				num13 = Math.Max(0.1, shadow.Blur * t.Sy * z / 2.0);
				num12 = (int)Math.Ceiling(num13 * 4.0) + Math.Abs(num10) + Math.Abs(num11) + 2;
			}
			int dx = num8 - num12;
			int dy = num9 - num12;
			int num14 = num4 + 2 * num12;
			int num15 = num5 + 2 * num12;
			byte[] array2 = new byte[num14 * num15];
			ShotMask.Paste(array2, num14, num15, array, num4, num5, num12, num12);
			Shadow shadow2 = t.Shadow;
			if ((object)shadow2 != null)
			{
				byte[] mask = ShotMask.Blur(ShotMask.Shift(array2, num14, num15, num10, num11), num14, num15, num13);
				canvas.AlphaComposite(ShotImage.FromMask(mask, num14, num15, shadow2.R, shadow2.G, shadow2.B, (double)(int)shadow2.Al * alpha), dx, dy);
			}
			canvas.AlphaComposite(ShotImage.FromMask(array2, num14, num15, t.R, t.G, t.B, (double)(int)t.Al * alpha), dx, dy);
		}
	}
}
