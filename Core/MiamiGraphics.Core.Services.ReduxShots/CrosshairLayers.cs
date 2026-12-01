using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ImageMagick;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.ReduxShots;

public sealed class CrosshairLayers
{
	public sealed record Group(string Code, string Label, int? Frame, double Scale);

	public sealed record HitPlacement(string Id, double Tx, double Ty, double Sx, double Sy);

	public sealed record HitFrame(int Frame, ShotImage? Img, double Dx, double Dy);

	public sealed class Pass
	{
		public int Zoom { get; init; }

		public int Half { get; init; }

		public Dictionary<string, (ShotImage? Under, ShotImage? Ret)> Layers { get; } = new Dictionary<string, (ShotImage, ShotImage)>();

		public Dictionary<string, HitPlacement> Hit { get; } = new Dictionary<string, HitPlacement>();

		public Dictionary<string, List<HitFrame>> HitFrames { get; } = new Dictionary<string, List<HitFrame>>();
	}

	public sealed record KillFrame(ShotImage Img, double X, double Y);

	public sealed record Kill(string Section, bool Custom, double Scale, double Fps, List<KillFrame?> Frames);

	private sealed class XmlBuilder
	{
		private readonly XDocument _src;

		private readonly Dictionary<string, string> _tex;

		private readonly string _sid;

		private readonly string _work;

		private readonly FfdecCli _ff;

		private readonly Dictionary<string, string> _lossless = new Dictionary<string, string>();

		public readonly HashSet<string> Missing = new HashSet<string>();

		private readonly Lazy<string> _blankTex;

		public XmlBuilder(XDocument src, Dictionary<string, string> tex, string sid, string work, FfdecCli ff)
		{
			_src = src;
			_tex = tex;
			_sid = sid;
			_work = work;
			_ff = ff;
			_blankTex = new Lazy<string>(() => WriteBlankTexture(_work));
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

		public (int X, int Y) MarkerFor(HashSet<int> frames)
		{
			double[] array = new SwfBounds(Build(frames, "all").Root).Rect(_sid) ?? new double[4];
			return (X: (int)array[0] - 200 - 80, Y: (int)array[1] - 200 - 80);
		}

		public XDocument Build(HashSet<int> frames, string only, bool dropInvisible = true, (int X, int Y)? marker = null, string? markerIn = null, HashSet<string>? freezeExcept = null)
		{
			XDocument xDocument = new XDocument(_src);
			XElement root = xDocument.Root;
			(from x in root.Descendants("item")
				where (string?)x.Attribute("type") == "TagStub"
				select x).ToList().ForEach((XElement x) =>
			{
				x.Remove();
			});
			HashSet<string> hashSet = new HashSet<string> { _sid };
			if (freezeExcept != null)
			{
				hashSet.UnionWith(freezeExcept);
			}
			foreach (XElement item3 in (from x in root.Descendants("item")
				where (string?)x.Attribute("type") == "DefineSpriteTag"
				select x).ToList())
			{
				if (hashSet.Contains(((string?)item3.Attribute("spriteId")) ?? "") || FrameCount(item3) <= 1)
				{
					continue;
				}
				XElement xElement = item3.Element("subTags");
				if (xElement == null)
				{
					continue;
				}
				bool flag = false;
				foreach (XElement item4 in xElement.Elements().ToList())
				{
					if (flag)
					{
						if ((string?)item4.Attribute("type") != "EndTag")
						{
							item4.Remove();
						}
					}
					else if ((string?)item4.Attribute("type") == "ShowFrameTag")
					{
						flag = true;
					}
				}
				item3.SetAttributeValue("frameCount", "1");
			}
			foreach (XElement item5 in from x in root.Descendants("item")
				where (string?)x.Attribute("type") == "DefineSpriteTag"
				select x)
			{
				HashSet<string> hashSet2 = new HashSet<string>();
				foreach (XElement item6 in item5.Element("subTags")?.Elements() ?? Enumerable.Empty<XElement>())
				{
					string text = ((string?)item6.Attribute("type")) ?? "";
					string item = ((string?)item6.Attribute("depth")) ?? "";
					if (text.StartsWith("RemoveObject", StringComparison.Ordinal))
					{
						hashSet2.Remove(item);
					}
					else if (text.StartsWith("PlaceObject", StringComparison.Ordinal) && (string?)item6.Attribute("placeFlagHasCharacter") == "true")
					{
						if ((string?)item6.Attribute("placeFlagMove") == "true" && !hashSet2.Contains(item))
						{
							item6.SetAttributeValue("placeFlagMove", "false");
						}
						hashSet2.Add(item);
					}
				}
			}
			foreach (XElement item7 in root.Descendants("item").Where((XElement x) =>
			{
				string text7 = (string?)x.Attribute("type");
				return (text7 == "DefineExternalImage2" || text7 == "DefineExternalImage") ? true : false;
			}).ToList())
			{
				string text2 = (((string?)item7.Attribute("exportName")) ?? Path.GetFileNameWithoutExtension(((string?)item7.Attribute("fileName")) ?? "")).ToLowerInvariant();
				if (!_tex.TryGetValue(text2, out string value))
				{
					Missing.Add(text2);
					string value2 = _blankTex.Value;
					item7.SetAttributeValue("fileName", value2);
					string text3 = (string?)item7.Attribute("exportName");
					if (text3 != null && !IsPlainLeafName(text3))
					{
						item7.SetAttributeValue("exportName", Path.GetFileNameWithoutExtension(value2));
					}
				}
				else
				{
					int w = int.Parse((string?)item7.Attribute("targetWidth"), CultureInfo.InvariantCulture);
					int h = int.Parse((string?)item7.Attribute("targetHeight"), CultureInfo.InvariantCulture);
					string text4 = ((string?)item7.Attribute("characterID")) ?? ((string?)item7.Attribute("characterId"));
					item7.RemoveAttributes();
					item7.Add(new XAttribute("type", "DefineBitsLossless2Tag"), new XAttribute("bitmapFormat", "5"), new XAttribute("bitmapWidth", w.ToString(CultureInfo.InvariantCulture)), new XAttribute("bitmapHeight", h.ToString(CultureInfo.InvariantCulture)), new XAttribute("characterID", text4 ?? ""), new XAttribute("forceWriteAsLong", "true"), new XAttribute("zlibBitmapData", Lossless2Hex(value, w, h)));
				}
			}
			XElement xElement2 = SpriteItem(root, _sid).Element("subTags");
			int num = 1;
			Dictionary<string, XElement> dictionary = new Dictionary<string, XElement>();
			HashSet<XElement> hashSet3 = new HashSet<XElement>();
			foreach (XElement item8 in xElement2.Elements().ToList())
			{
				string text5 = ((string?)item8.Attribute("type")) ?? "";
				if (text5 == "ShowFrameTag")
				{
					if (frames.Contains(num))
					{
						hashSet3.UnionWith(dictionary.Values);
					}
					num++;
				}
				else if (text5.StartsWith("RemoveObject", StringComparison.Ordinal))
				{
					dictionary.Remove(((string?)item8.Attribute("depth")) ?? "");
				}
				else if (text5.StartsWith("PlaceObject", StringComparison.Ordinal) && (string?)item8.Attribute("placeFlagHasCharacter") == "true")
				{
					dictionary[((string?)item8.Attribute("depth")) ?? ""] = item8;
				}
			}
			Visibility visibility = new Visibility(root);
			HashSet<string> hashSet4 = (from t in xElement2.Elements()
				where (string?)t.Attribute("name") == "reticle"
				select (string?)t.Attribute("depth")).ToHashSet();
			HashSet<string> hashSet5 = (from t in xElement2.Elements()
				where (string?)t.Attribute("name") == "hitmarkerMC"
				select (string?)t.Attribute("depth")).ToHashSet();
			foreach (XElement item9 in xElement2.Elements().ToList())
			{
				if (!(((string?)item9.Attribute("type")) ?? "").StartsWith("PlaceObject", StringComparison.Ordinal))
				{
					continue;
				}
				string item2 = (string?)item9.Attribute("depth");
				string text6 = (string?)item9.Attribute("name");
				bool flag2 = hashSet4.Contains(item2);
				if (flag2)
				{
					bool flag3 = ((text6 == null || text6 == "reticle") ? true : false);
					flag2 = flag3;
				}
				bool flag4 = flag2;
				flag2 = hashSet5.Contains(item2);
				if (flag2)
				{
					bool flag3 = ((text6 == null || text6 == "hitmarkerMC") ? true : false);
					flag2 = flag3;
				}
				bool flag5 = flag2;
				if ((string?)item9.Attribute("placeFlagHasCharacter") == "true")
				{
					bool flag6 = !hashSet3.Contains(item9) || (dropInvisible && !visibility.Placement(item9));
					if (only == "reticle")
					{
						flag6 |= text6 != "reticle";
					}
					else if (only == "rest")
					{
						flag2 = flag6;
						bool flag3 = ((text6 == "reticle" || text6 == "hitmarkerMC") ? true : false);
						flag6 = flag2 | flag3;
					}
					if (flag6)
					{
						item9.Remove();
					}
					else if (text6 == "reticle")
					{
						XElement xElement3 = item9.Element("colorTransform");
						if (xElement3 != null)
						{
							xElement3.Remove();
							item9.SetAttributeValue("placeFlagHasColorTransform", "false");
						}
					}
				}
				else if ((only == "reticle" && !flag4) || (only == "rest" && (flag4 | flag5)))
				{
					item9.Remove();
				}
				else if (flag4)
				{
					XElement xElement4 = item9.Element("colorTransform");
					if (xElement4 != null)
					{
						xElement4.Remove();
						item9.SetAttributeValue("placeFlagHasColorTransform", "false");
					}
				}
			}
			if (marker.HasValue)
			{
				(int, int) valueOrDefault = marker.GetValueOrDefault();
				AddMarker(root, markerIn ?? _sid, valueOrDefault.Item1, valueOrDefault.Item2);
			}
			return xDocument;
		}

		public string Compile(XDocument doc, string name)
		{
			string text = Path.Combine(_work, name + ".xml");
			using (StreamWriter textWriter = new StreamWriter(text, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
			{
				doc.Save(textWriter);
			}
			string text2 = Path.Combine(_work, name + ".gfx");
			if (File.Exists(text2))
			{
				File.Delete(text2);
			}
			_ff.Run("-xml2swf", text, text2);
			if (!File.Exists(text2))
			{
				throw new InvalidOperationException("xml2swf не собрал " + name);
			}
			return text2;
		}

		public string ExportFrames(string gfx, string spriteId, string name, double zoom)
		{
			string text = Path.Combine(_work, name);
			if (Directory.Exists(text))
			{
				Directory.Delete(text, recursive: true);
			}
			_ff.Run("-format", "sprite:png", "-zoom", zoom.ToString(CultureInfo.InvariantCulture), "-selectid", spriteId, "-export", "sprite", text, gfx);
			string text2 = (Directory.Exists(text) ? Directory.GetDirectories(text).FirstOrDefault((string n) => Path.GetFileName(n) == "DefineSprite_" + spriteId || Path.GetFileName(n).StartsWith("DefineSprite_" + spriteId + "_", StringComparison.Ordinal)) : null);
			if (text2 == null)
			{
				throw new InvalidOperationException("FFDec не выгрузил кадры спрайта " + spriteId);
			}
			lock (Marks)
			{
				Marks.Remove(text2);
				return text2;
			}
		}

		private string Lossless2Hex(string png, int w, int h)
		{
			string key = $"{png}|{w}|{h}";
			if (_lossless.TryGetValue(key, out string value))
			{
				return value;
			}
			ShotImage shotImage = ShotImage.Load(png);
			if (shotImage.Width != w || shotImage.Height != h)
			{
				shotImage = shotImage.Resize(w, h);
			}
			byte[] array = new byte[w * h * 4];
			for (int i = 0; i < array.Length; i += 4)
			{
				int num = shotImage.Px[i + 3];
				array[i] = (byte)num;
				array[i + 1] = (byte)(shotImage.Px[i] * num / 255);
				array[i + 2] = (byte)(shotImage.Px[i + 1] * num / 255);
				array[i + 3] = (byte)(shotImage.Px[i + 2] * num / 255);
			}
			using MemoryStream memoryStream = new MemoryStream();
			using (ZLibStream zLibStream = new ZLibStream(memoryStream, CompressionLevel.Optimal, leaveOpen: true))
			{
				zLibStream.Write(array);
			}
			return _lossless[key] = Convert.ToHexString(memoryStream.ToArray()).ToLowerInvariant();
		}

		private static int FrameCount(XElement it)
		{
			string text = (string?)it.Attribute("frameCount");
			if (text == null)
			{
				return 1;
			}
			return int.Parse(text, CultureInfo.InvariantCulture);
		}

		private static void AddMarker(XElement root, string sid, int mx, int my)
		{
			int value = (from x in root.Descendants("item")
				where (((string?)x.Attribute("type")) ?? "").StartsWith("Define", StringComparison.Ordinal)
				select ((string?)x.Attribute("spriteId")) ?? ((string?)x.Attribute("shapeId")) ?? ((string?)x.Attribute("characterID")) ?? "" into s
				where s.Length > 0 && s.All(char.IsDigit)
				select int.Parse(s, CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max() + 1;
			XElement content = XElement.Parse($"<item type=\"DefineShape3Tag\" forceWriteAsLong=\"true\" shapeId=\"{value}\">\r\n  <shapeBounds type=\"RECT\" Xmax=\"{80}\" Xmin=\"0\" Ymax=\"{80}\" Ymin=\"0\" nbits=\"9\" />\r\n  <shapes type=\"SHAPEWITHSTYLE\" numFillBits=\"1\" numLineBits=\"0\">\r\n    <fillStyles type=\"FILLSTYLEARRAY\"><fillStyles>\r\n      <item type=\"FILLSTYLE\" fillStyleType=\"0\"><color type=\"RGBA\" alpha=\"255\" blue=\"255\" green=\"0\" red=\"255\" /></item>\r\n    </fillStyles></fillStyles>\r\n    <lineStyles type=\"LINESTYLEARRAY\"><lineStyles /></lineStyles>\r\n    <shapeRecords>\r\n      <item type=\"StyleChangeRecord\" fillStyle1=\"1\" moveBits=\"2\" moveDeltaX=\"0\" moveDeltaY=\"0\" stateFillStyle0=\"false\" stateFillStyle1=\"true\" stateLineStyle=\"false\" stateMoveTo=\"true\" stateNewStyles=\"false\" />\r\n      <item type=\"StraightEdgeRecord\" deltaX=\"{80}\" deltaY=\"0\" generalLineFlag=\"false\" numBits=\"7\" vertLineFlag=\"false\" />\r\n      <item type=\"StraightEdgeRecord\" deltaX=\"0\" deltaY=\"{80}\" generalLineFlag=\"false\" numBits=\"7\" vertLineFlag=\"true\" />\r\n      <item type=\"StraightEdgeRecord\" deltaX=\"-{80}\" deltaY=\"0\" generalLineFlag=\"false\" numBits=\"7\" vertLineFlag=\"false\" />\r\n      <item type=\"StraightEdgeRecord\" deltaX=\"0\" deltaY=\"-{80}\" generalLineFlag=\"false\" numBits=\"7\" vertLineFlag=\"true\" />\r\n      <item type=\"EndShapeRecord\" />\r\n    </shapeRecords>\r\n  </shapes>\r\n</item>");
			XElement xElement = root.Element("tags").Elements().FirstOrDefault((XElement x) => (string?)x.Attribute("type") == "DefineSpriteTag" && (string?)x.Attribute("spriteId") == sid) ?? throw new InvalidOperationException("нет спрайта для метки");
			xElement.AddBeforeSelf(content);
			XElement content2 = XElement.Parse($"<item type=\"PlaceObject2Tag\" characterId=\"{value}\" depth=\"16000\" forceWriteAsLong=\"false\"\r\n  placeFlagHasCharacter=\"true\" placeFlagHasClipActions=\"false\" placeFlagHasClipDepth=\"false\" placeFlagHasColorTransform=\"false\"\r\n  placeFlagHasMatrix=\"true\" placeFlagHasName=\"false\" placeFlagHasRatio=\"false\" placeFlagMove=\"false\">\r\n  <matrix type=\"MATRIX\" hasRotate=\"false\" hasScale=\"false\" nRotateBits=\"0\" nScaleBits=\"0\" nTranslateBits=\"20\"\r\n    translateX=\"{mx}\" translateY=\"{my}\" /></item>");
			XElement xElement2 = xElement.Element("subTags");
			XElement xElement3 = xElement2.Elements().FirstOrDefault((XElement t) => (string?)t.Attribute("type") == "ShowFrameTag");
			if (xElement3 != null)
			{
				xElement3.AddBeforeSelf(content2);
				return;
			}
			xElement2.Add(content2);
			xElement2.Add(new XElement("item", new XAttribute("type", "ShowFrameTag"), new XAttribute("forceWriteAsLong", "false")));
			string text = (string?)xElement.Attribute("frameCount");
			if ((text == null || text == "0") ? true : false)
			{
				xElement.SetAttributeValue("frameCount", "1");
			}
		}
	}

	private sealed class Visibility
	{
		private readonly Dictionary<string, XElement> _chars = new Dictionary<string, XElement>();

		private readonly Dictionary<string, bool> _memo = new Dictionary<string, bool>();

		public Visibility(XElement root)
		{
			foreach (XElement item in root.Descendants("item"))
			{
				if ((((string?)item.Attribute("type")) ?? "").StartsWith("Define", StringComparison.Ordinal))
				{
					string text = ((string?)item.Attribute("spriteId")) ?? ((string?)item.Attribute("shapeId")) ?? ((string?)item.Attribute("characterID")) ?? ((string?)item.Attribute("characterId"));
					if (text != null)
					{
						_chars.TryAdd(text, item);
					}
				}
			}
		}

		private bool Bitmap(string? bid)
		{
			if (bid == null || !_chars.TryGetValue(bid, out XElement value))
			{
				return false;
			}
			if ((string?)value.Attribute("type") == "DefineBitsLossless2Tag" && (string?)value.Attribute("bitmapFormat") == "5")
			{
				string text = (string?)value.Attribute("zlibBitmapData");
				if (text != null && text.Length > 0)
				{
					try
					{
						byte[] array = Inflate(Convert.FromHexString(text));
						for (int i = 0; i < array.Length; i += 4)
						{
							if (array[i] != 0)
							{
								return true;
							}
						}
						return false;
					}
					catch
					{
						return true;
					}
				}
			}
			return true;
		}

		public bool Placement(XElement pl)
		{
			XElement xElement = pl.Element("colorTransform");
			if (xElement != null && (string?)xElement.Attribute("hasMultTerms") == "true" && (string?)xElement.Attribute("alphaMultTerm") == "0")
			{
				string text = (string?)xElement.Attribute("alphaAddTerm");
				if (text == null || int.Parse(text, CultureInfo.InvariantCulture) <= 0)
				{
					return false;
				}
			}
			return Vis(((string?)pl.Attribute("characterId")) ?? ((string?)pl.Attribute("characterID")));
		}

		private static bool AlphaVisible(XElement fs)
		{
			XElement xElement = fs.Element("color");
			if (xElement != null)
			{
				string text = (string?)xElement.Attribute("alpha");
				if (text != null)
				{
					return int.Parse(text, CultureInfo.InvariantCulture) > 0;
				}
			}
			return true;
		}

		private bool Vis(string? cid)
		{
			if (cid == null)
			{
				return false;
			}
			if (_memo.TryGetValue(cid, out var value))
			{
				return value;
			}
			_memo[cid] = false;
			bool flag = false;
			if (_chars.TryGetValue(cid, out XElement value2))
			{
				string text = ((string?)value2.Attribute("type")) ?? "";
				if (text.StartsWith("DefineShape", StringComparison.Ordinal))
				{
					foreach (XElement item in value2.DescendantsAndSelf())
					{
						bool flag2;
						switch ((string?)item.Attribute("type"))
						{
						case "FILLSTYLE":
						{
							string text3 = (string?)item.Attribute("fillStyleType");
							int num = ((text3 != null) ? int.Parse(text3, CultureInfo.InvariantCulture) : 0);
							if (num == 0)
							{
								flag2 = AlphaVisible(item);
							}
							else
							{
								bool flag3 = ((num == 16 || (uint)(num - 18) <= 1u) ? true : false);
								flag2 = flag3 || Bitmap((string?)item.Attribute("bitmapId"));
							}
							flag = flag2;
							break;
						}
						case "LINESTYLE":
						case "LINESTYLE2":
							flag2 = true;
							goto IL_014a;
						default:
							{
								flag2 = false;
								goto IL_014a;
							}
							IL_014a:
							if (flag2)
							{
								string text2 = (string?)item.Attribute("width");
								if (text2 != null && int.Parse(text2, CultureInfo.InvariantCulture) > 0)
								{
									flag = AlphaVisible(item);
								}
							}
							break;
						}
						if (flag)
						{
							break;
						}
					}
				}
				else if (text == "DefineSpriteTag")
				{
					foreach (XElement item2 in value2.Element("subTags")?.Elements() ?? Enumerable.Empty<XElement>())
					{
						if ((((string?)item2.Attribute("type")) ?? "").StartsWith("Place", StringComparison.Ordinal) && (string?)item2.Attribute("placeFlagHasCharacter") == "true" && Placement(item2))
						{
							flag = true;
							break;
						}
						if ((string?)item2.Attribute("type") == "ShowFrameTag")
						{
							break;
						}
					}
				}
				else
				{
					flag = true;
				}
			}
			_memo[cid] = flag;
			return flag;
		}
	}

	public const int MarkerTw = 80;

	private static readonly (string Group, string Code)[] Groups = new (string, string)[8]
	{
		("pistol", "WEAPON_PISTOL"),
		("smg", "WEAPONTYPE_SMG"),
		("rifle", "WEAPONTYPE_RIFLE"),
		("shotgun", "WEAPONTYPE_SHOTGUN"),
		("simple", "SIMPLE_RETICLE"),
		("simple_mp", "SIMPLE_MP_RETICLE"),
		("sniper", "SNIPER_LARGE"),
		("sniper_max", "SNIPER_MAX")
	};

	private static readonly string[] SniperLabels = new string[2] { "WEAPON_SNIPER_HEAVY", "WEAPON_SNIPER" };

	private static readonly Dictionary<string, (int X, int Y)> Marks = new Dictionary<string, (int, int)>();

	private const double KillZoom = 1.5;

	public int[] Idle { get; private set; } = new int[4] { 255, 255, 255, 100 };

	public int[] Aim { get; private set; } = new int[4] { 255, 255, 255, 100 };

	public double Fps { get; private set; } = 30.0;

	public Dictionary<string, Group> GroupInfo { get; } = new Dictionary<string, Group>();

	public Pass? Weapon { get; private set; }

	public Pass? Sniper { get; private set; }

	public int FullW { get; private set; } = 1280;

	public int FullH { get; private set; } = 720;

	public Dictionary<string, ShotImage?> Full { get; } = new Dictionary<string, ShotImage>();

	public Kill? KillFx { get; private set; }

	public List<string> MissingTextures { get; } = new List<string>();

	public List<string> Notes { get; } = new List<string>();

	public static CrosshairLayers Build(FfdecCli ff, string gfx, string? ytd, string vanillaTex, string work, int size = 512)
	{
		CrosshairLayers L = new CrosshairLayers();
		Directory.CreateDirectory(work);
		string text = Path.Combine(work, "src.xml");
		ff.Run("-swf2xml", gfx, text);
		string text2 = Path.Combine(work, "as");
		if (Directory.Exists(text2))
		{
			Directory.Delete(text2, recursive: true);
		}
		ff.Run("-selectclass", "com.rockstargames.gtav.hud.hudComponents.HUD_RETICLE,com.rockstargames.ui.utils.Colour", "-export", "script", text2, gfx);
		string text3 = (Directory.Exists(text2) ? Directory.EnumerateFiles(text2, "*", SearchOption.AllDirectories).FirstOrDefault((string f) => Path.GetFileName(f).Equals("HUD_RETICLE.as", StringComparison.OrdinalIgnoreCase)) : null);
		string src = ((text3 != null) ? File.ReadAllText(text3) : "");
		Dictionary<string, (string, bool)> dictionary = ParseTypeMap(src);
		L.Idle = ParseDefaultColour(src);
		L.Aim = ParseAimColour(src, L.Idle);
		double num = ParseBoost(src);
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>();
		if (ytd != null)
		{
			string text4 = Path.Combine(work, "tex");
			if (Directory.Exists(text4))
			{
				Directory.Delete(text4, recursive: true);
			}
			Directory.CreateDirectory(text4);
			try
			{
				MinimapPreviewPipeline.DumpYtd(File.ReadAllBytes(ytd), text4);
			}
			catch (Exception ex)
			{
				L.Notes.Add("hud_reticle.ytd не читается: " + ex.Message);
			}
			foreach (string item20 in Directory.EnumerateFiles(text4, "*.png"))
			{
				dictionary2.TryAdd(TexKey(item20), item20);
			}
		}
		foreach (string item21 in Directory.EnumerateFiles(vanillaTex, "*.png"))
		{
			dictionary2.TryAdd(TexKey(item21), item21);
		}
		XDocument xDocument = XDocument.Load(text);
		XElement root = xDocument.Root;
		var (text5, dictionary3) = ReticleSprite(root);
		if (text5 == null)
		{
			throw new InvalidOperationException("нет reticleMC (метки WEAPON_PISTOL/WEAPONTYPE_RIFLE)");
		}
		CrosshairLayers crosshairLayers = L;
		string text6 = (string?)root.Attribute("frameRate");
		crosshairLayers.Fps = ((text6 != null) ? double.Parse(text6, CultureInfo.InvariantCulture) : 30.0);
		(string, string)[] groups = Groups;
		for (int num2 = 0; num2 < groups.Length; num2++)
		{
			var (key, text7) = groups[num2];
			bool flag;
			string text8;
			if (dictionary.TryGetValue(text7, out var value) || dictionary.TryGetValue("default", out value))
			{
				string item = value.Item1;
				flag = value.Item2;
				text8 = item;
			}
			else
			{
				string text9 = (dictionary3.ContainsKey(text7) ? text7 : "WEAPON_PISTOL");
				flag = false;
				text8 = text9;
			}
			L.GroupInfo[key] = new Group(text7, text8, dictionary3.TryGetValue(text8, out var value2) ? new int?(value2) : ((int?)null), flag ? num : 1.0);
		}
		XmlBuilder xmlBuilder = new XmlBuilder(xDocument, dictionary2, text5, work, ff);
		(string, List<string>)[] array = new (string, List<string>)[2]
		{
			("w", (from tuple11 in Groups
				where !tuple11.Group.StartsWith("sniper")
				select tuple11.Group).ToList()),
			("s", (from tuple11 in Groups
				where tuple11.Group.StartsWith("sniper")
				select tuple11.Group).ToList())
		};
		for (int num2 = 0; num2 < array.Length; num2++)
		{
			(string, List<string>) tuple3 = array[num2];
			string item2 = tuple3.Item1;
			List<string> list = tuple3.Item2.Where((string g) => L.GroupInfo[g].Frame.HasValue).ToList();
			if (list.Count == 0)
			{
				continue;
			}
			HashSet<int> hashSet = list.Select((string g) => L.GroupInfo[g].Frame.Value).ToHashSet();
			string[] sniperLabels;
			if (item2 == "s")
			{
				sniperLabels = SniperLabels;
				foreach (string key2 in sniperLabels)
				{
					if (dictionary3.TryGetValue(key2, out var value3))
					{
						hashSet.Add(value3);
					}
				}
			}
			(int, int) value4 = xmlBuilder.MarkerFor(hashSet);
			Dictionary<string, string> dictionary4 = new Dictionary<string, string>();
			sniperLabels = new string[3] { "all", "rest", "reticle" };
			foreach (string text10 in sniperLabels)
			{
				XDocument doc = xmlBuilder.Build(hashSet, text10, dropInvisible: true, value4);
				dictionary4[text10] = xmlBuilder.Compile(doc, item2 + "_" + text10);
			}
			string text11 = xmlBuilder.ExportFrames(dictionary4["all"], text5, item2 + "_z1", 1.0);
			double num4 = 1.0;
			foreach (string item22 in list)
			{
				(ShotImage Img, double Mx, double My) tuple4 = LoadFrame(text11, L.GroupInfo[item22].Frame.Value, 1.0);
				ShotImage item3 = tuple4.Img;
				double item4 = tuple4.Mx;
				double item5 = tuple4.My;
				double num5 = item4 - (double)value4.Item1 / 20.0;
				double num6 = item5 - (double)value4.Item2 / 20.0;
				(int, int, int, int)? tuple5 = item3.BBox();
				if (tuple5.HasValue)
				{
					(int, int, int, int) valueOrDefault = tuple5.GetValueOrDefault();
					num4 = Math.Max(num4, Math.Max(Math.Max(Math.Abs((double)valueOrDefault.Item1 - num5), Math.Abs((double)valueOrDefault.Item3 - num5)), Math.Max(Math.Abs((double)valueOrDefault.Item2 - num6), Math.Abs((double)valueOrDefault.Item4 - num6))));
				}
			}
			num4 *= 1.12;
			ShotImage shotImage = ShotImage.Load(Path.Combine(text11, hashSet.Min() + ".png"));
			int num7 = Math.Max(1, Math.Min(24, Math.Min((int)((double)size / 2.0 / num4), 4096 / Math.Max(1, Math.Max(shotImage.Width, shotImage.Height)))));
			int half = (int)Math.Round(num4 * (double)num7);
			Pass pass = new Pass
			{
				Zoom = num7,
				Half = half
			};
			Dictionary<string, string> dictionary5 = new Dictionary<string, string>
			{
				["rest"] = xmlBuilder.ExportFrames(dictionary4["rest"], text5, item2 + "_rest_z", num7),
				["reticle"] = xmlBuilder.ExportFrames(dictionary4["reticle"], text5, item2 + "_reticle_z", num7)
			};
			foreach (string item23 in list)
			{
				ShotImage item6 = null;
				ShotImage item7 = null;
				sniperLabels = new string[2] { "rest", "reticle" };
				foreach (string text12 in sniperLabels)
				{
					(ShotImage Img, double Mx, double My) tuple6 = LoadFrame(dictionary5[text12], L.GroupInfo[item23].Frame.Value, num7);
					ShotImage item8 = tuple6.Img;
					double item9 = tuple6.Mx;
					double item10 = tuple6.My;
					ShotImage shotImage2 = CropAround(item8, item9 - (double)value4.Item1 / 20.0 * (double)num7, item10 - (double)value4.Item2 / 20.0 * (double)num7, half);
					double scale = L.GroupInfo[item23].Scale;
					if (text12 == "reticle" && scale != 1.0)
					{
						int num8 = Math.Max(1, (int)((double)shotImage2.Width * scale));
						ShotImage src2 = shotImage2.Resize(num8, num8);
						shotImage2 = new ShotImage(shotImage2.Width, shotImage2.Height);
						shotImage2.Paste(src2, (shotImage2.Width - num8) / 2, (shotImage2.Height - num8) / 2);
					}
					if (!shotImage2.BBox().HasValue)
					{
						shotImage2 = null;
					}
					if (text12 == "rest")
					{
						item6 = shotImage2;
					}
					else
					{
						item7 = shotImage2;
					}
				}
				pass.Layers[item23] = (item6, item7);
			}
			if (item2 == "s")
			{
				List<string> list2 = new List<string>();
				foreach (string item24 in list)
				{
					(XElement, SwfBounds.Mtx)? tuple7 = DisplayList(root, text5, L.GroupInfo[item24].Frame.Value)?.Values.FirstOrDefault(((XElement El, SwfBounds.Mtx M) tuple11) => (string?)tuple11.El.Attribute("name") == "hitmarkerMC");
					if (!tuple7.HasValue)
					{
						continue;
					}
					(XElement, SwfBounds.Mtx) valueOrDefault2 = tuple7.GetValueOrDefault();
					if (valueOrDefault2.Item1 != null)
					{
						string text13 = (string?)valueOrDefault2.Item1.Attribute("characterId");
						if (!list2.Contains(text13))
						{
							list2.Add(text13);
						}
						pass.Hit[item24] = new HitPlacement(text13, valueOrDefault2.Item2.Tx / 20.0 * (double)num7, valueOrDefault2.Item2.Ty / 20.0 * (double)num7, valueOrDefault2.Item2.A, valueOrDefault2.Item2.D);
					}
				}
				foreach (string item25 in list2)
				{
					(Dictionary<string, int> Labels, HashSet<int> Stops, int Count) tuple8 = SpriteLabels(root, item25);
					Dictionary<string, int> item11 = tuple8.Labels;
					HashSet<int> item12 = tuple8.Stops;
					int item13 = tuple8.Count;
					int num9 = (item11.TryGetValue("hitmarker", out var value5) ? value5 : ((item13 <= 1) ? 1 : 2));
					int num10 = item13;
					for (int num11 = num9; num11 <= item13; num11++)
					{
						if (item12.Contains(num11) && num11 > num9)
						{
							num10 = num11;
							break;
						}
					}
					HashSet<string> hashSet2 = new HashSet<string> { item25 };
					HashSet<string> freezeExcept = hashSet2;
					XDocument xDocument2 = xmlBuilder.Build(hashSet, "all", dropInvisible: false, null, null, freezeExcept);
					double[] array2 = new SwfBounds(xDocument2.Root).Rect(item25) ?? new double[4];
					(int, int) value6 = ((int)array2[0] - 200 - 80, (int)array2[1] - 200 - 80);
					xDocument2 = xmlBuilder.Build(hashSet, "all", dropInvisible: false, value6, item25, hashSet2);
					string dir = xmlBuilder.ExportFrames(xmlBuilder.Compile(xDocument2, "hit_" + item25), item25, "hit_" + item25 + "_z", num7);
					List<HitFrame> list3 = new List<HitFrame>();
					foreach (int item26 in new int[1] { 1 }.Concat(Enumerable.Range(num9, Math.Max(0, num10 - num9 + 1))))
					{
						(ShotImage Img, double Mx, double My) tuple9 = LoadFrame(dir, item26, num7);
						ShotImage item14 = tuple9.Img;
						double item15 = tuple9.Mx;
						double item16 = tuple9.My;
						double num12 = item15 - (double)value6.Item1 / 20.0 * (double)num7;
						double num13 = item16 - (double)value6.Item2 / 20.0 * (double)num7;
						(int, int, int, int)? tuple5 = item14.BBox();
						if (tuple5.HasValue)
						{
							(int, int, int, int) valueOrDefault3 = tuple5.GetValueOrDefault();
							list3.Add(new HitFrame(item26, item14.Crop(valueOrDefault3.Item1, valueOrDefault3.Item2, valueOrDefault3.Item3 - valueOrDefault3.Item1, valueOrDefault3.Item4 - valueOrDefault3.Item2), (double)valueOrDefault3.Item1 - num12, (double)valueOrDefault3.Item2 - num13));
						}
						else
						{
							list3.Add(new HitFrame(item26, null, 0.0, 0.0));
						}
					}
					pass.HitFrames[item25] = list3;
				}
				L.Sniper = pass;
			}
			else
			{
				L.Weapon = pass;
			}
		}
		HashSet<int> hashSet3 = (from g in new string[2] { "sniper", "sniper_max" }
			select L.GroupInfo[g].Frame into num18
			where num18.HasValue
			select num18.Value).ToHashSet();
		if (hashSet3.Count > 0)
		{
			HashSet<int> hashSet4 = new HashSet<int>(hashSet3);
			string[] sniperLabels = SniperLabels;
			foreach (string key3 in sniperLabels)
			{
				if (dictionary3.TryGetValue(key3, out var value7))
				{
					hashSet4.Add(value7);
				}
			}
			(int, int) value8 = xmlBuilder.MarkerFor(hashSet4);
			XDocument doc2 = xmlBuilder.Build(hashSet4, "rest", dropInvisible: false, value8);
			string dir2 = xmlBuilder.ExportFrames(xmlBuilder.Compile(doc2, "f_rest"), text5, "f_z1", 1.0);
			XElement xElement = root.Element("displayRect");
			double num14 = ((xElement != null) ? ((D(xElement, "Xmax") - D(xElement, "Xmin")) / 20.0) : 1280.0);
			double num15 = ((xElement != null) ? ((D(xElement, "Ymax") - D(xElement, "Ymin")) / 20.0) : 720.0);
			L.FullW = (int)num14;
			L.FullH = (int)num15;
			sniperLabels = new string[2] { "sniper", "sniper_max" };
			foreach (string key4 in sniperLabels)
			{
				int? frame = L.GroupInfo[key4].Frame;
				if (frame.HasValue)
				{
					int valueOrDefault4 = frame.GetValueOrDefault();
					(ShotImage Img, double Mx, double My) tuple10 = LoadFrame(dir2, valueOrDefault4, 1.0);
					ShotImage item17 = tuple10.Img;
					double item18 = tuple10.Mx;
					double item19 = tuple10.My;
					double num16 = item18 - (double)value8.Item1 / 20.0;
					double num17 = item19 - (double)value8.Item2 / 20.0;
					int x = (int)Math.Round(num16 - num14 / 2.0);
					int y = (int)Math.Round(num17 - num15 / 2.0);
					ShotImage shotImage3 = item17.Crop(x, y, (int)num14, (int)num15);
					L.Full[key4] = ((!shotImage3.BBox().HasValue) ? null : shotImage3);
				}
			}
		}
		try
		{
			L.KillFx = KillEffect(root, src, text5, L, xmlBuilder);
		}
		catch (Exception ex2)
		{
			L.Notes.Add("эффект убийства не снят: " + ex2.Message);
		}
		return L;
	}

	private static string TexKey(string path)
	{
		return Path.GetFileNameWithoutExtension(path).ToLowerInvariant().Split("__")[^1];
	}

	private static double D(XElement e, string n)
	{
		return double.Parse((string?)e.Attribute(n), CultureInfo.InvariantCulture);
	}

	private static string FuncBody(string src, string name, bool anyArgs = false)
	{
		Match match = Regex.Match(src, "function " + name + (anyArgs ? "\\([^)]*\\)\\s*\\{" : "\\(params\\)\\s*\\{"));
		if (!match.Success)
		{
			return "";
		}
		int num = match.Index + match.Length;
		int num2 = num;
		Match match2 = Regex.Match(src.Substring(num2, src.Length - num2), "\n   function ");
		return src.Substring(num, match2.Success ? match2.Index : (src.Length - num));
	}

	private static Dictionary<string, (string Label, bool Boost)> ParseTypeMap(string src)
	{
		Dictionary<string, (string, bool)> dictionary = new Dictionary<string, (string, bool)>();
		List<string> list = new List<string>();
		string text = null;
		bool item = false;
		string[] array = FuncBody(src, "SET_RETICLE_TYPE").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].Trim();
			Match match = Regex.Match(text2, "^case this\\.(\\w+):");
			if (match.Success)
			{
				if (text != null)
				{
					foreach (string item2 in list)
					{
						dictionary[item2] = (text, item);
					}
					list.Clear();
					text = null;
					item = false;
				}
				list.Add(match.Groups[1].Value);
				continue;
			}
			if (text2 == "default:")
			{
				list.Add("default");
				continue;
			}
			match = Regex.Match(text2, "^_loc\\d+_ = \"(\\w+)\";");
			if (match.Success && list.Count > 0)
			{
				text = match.Groups[1].Value;
			}
			else if (Regex.IsMatch(text2, "^_loc\\d+_ = this\\.simpleReticuleBoost;"))
			{
				item = true;
			}
			else
			{
				if (!(text2 == "break;") && !text2.StartsWith('}'))
				{
					continue;
				}
				if (list.Count > 0 && text != null)
				{
					foreach (string item3 in list)
					{
						dictionary[item3] = (text, item);
					}
				}
				list.Clear();
				text = null;
				item = false;
			}
		}
		return dictionary;
	}

	private static int[] ParseDefaultColour(string src)
	{
		string text = FuncBody(src, "STOP_FLASHING_RETICLE", anyArgs: true);
		if (!text.Contains("Colourise") || !text.Contains("DEFAULT_COLOUR"))
		{
			return new int[4] { 255, 255, 255, 100 };
		}
		Match m = Regex.Match(FuncBody(src, "HUD_RETICLE", anyArgs: true), "DEFAULT_COLOUR = \\[\\s*(-?\\d+),\\s*(-?\\d+),\\s*(-?\\d+),\\s*(-?\\d+)\\s*\\]");
		if (!m.Success)
		{
			return new int[4] { 255, 255, 255, 100 };
		}
		return (from i in Enumerable.Range(1, 4)
			select int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture)).ToArray();
	}

	private static int[] ParseAimColour(string src, int[] idle)
	{
		Match match = Regex.Match(FuncBody(src, "SET_RETICLE_LOCKON_TYPE"), "case 0:(.*?)(?:return undefined;|return;|break;)", RegexOptions.Singleline);
		if (!match.Success)
		{
			return idle;
		}
		MatchCollection matchCollection = Regex.Matches(match.Groups[1].Value, "Colourise\\(this\\.reticleMC\\.reticle,\\s*(-?\\d+),\\s*(-?\\d+),\\s*(-?\\d+),\\s*(-?\\d+)\\)");
		if (matchCollection.Count == 0)
		{
			return idle;
		}
		Match last = matchCollection[matchCollection.Count - 1];
		return (from i in Enumerable.Range(1, 4)
			select int.Parse(last.Groups[i].Value, CultureInfo.InvariantCulture)).ToArray();
	}

	private static double ParseBoost(string src)
	{
		Match match = Regex.Match(src, "var simpleReticuleBoost = ([\\d.]+);");
		if (!match.Success)
		{
			return 1.0;
		}
		return double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
	}

	public static ShotImage Colourise(ShotImage im, int[] c)
	{
		ShotImage shotImage = im.Clone();
		for (int i = 0; i < shotImage.Px.Length; i += 4)
		{
			shotImage.Px[i] = (byte)Math.Clamp(shotImage.Px[i] + c[0] - 255, 0, 255);
			shotImage.Px[i + 1] = (byte)Math.Clamp(shotImage.Px[i + 1] + c[1] - 255, 0, 255);
			shotImage.Px[i + 2] = (byte)Math.Clamp(shotImage.Px[i + 2] + c[2] - 255, 0, 255);
			shotImage.Px[i + 3] = (byte)Math.Clamp(shotImage.Px[i + 3] * c[3] / 100, 0, 255);
		}
		return shotImage;
	}

	private static XElement? SpriteItem(XElement root, string sid)
	{
		return root.Descendants("item").FirstOrDefault((XElement it) => (string?)it.Attribute("type") == "DefineSpriteTag" && (string?)it.Attribute("spriteId") == sid);
	}

	private static (string? Sid, Dictionary<string, int> Labels) ReticleSprite(XElement root)
	{
		foreach (XElement item in from x in root.Descendants("item")
			where (string?)x.Attribute("type") == "DefineSpriteTag"
			select x)
		{
			Dictionary<string, int> dictionary = new Dictionary<string, int>();
			int num = 1;
			foreach (XElement item2 in item.Element("subTags")?.Elements() ?? Enumerable.Empty<XElement>())
			{
				string text = (string?)item2.Attribute("type");
				if (text == "FrameLabelTag")
				{
					dictionary[((string?)item2.Attribute("name")) ?? ""] = num;
				}
				else if (text == "ShowFrameTag")
				{
					num++;
				}
			}
			if (dictionary.ContainsKey("WEAPON_PISTOL") && dictionary.ContainsKey("WEAPONTYPE_RIFLE"))
			{
				return (Sid: (string?)item.Attribute("spriteId"), Labels: dictionary);
			}
		}
		return (Sid: null, Labels: new Dictionary<string, int>());
	}

	private static Dictionary<string, (XElement El, SwfBounds.Mtx M)>? DisplayList(XElement root, string sid, int frame)
	{
		XElement xElement = SpriteItem(root, sid);
		if (xElement == null)
		{
			return null;
		}
		Dictionary<string, (XElement, SwfBounds.Mtx)> dictionary = new Dictionary<string, (XElement, SwfBounds.Mtx)>();
		int num = 1;
		foreach (XElement item3 in xElement.Element("subTags").Elements())
		{
			string text = ((string?)item3.Attribute("type")) ?? "";
			if (text == "ShowFrameTag")
			{
				if (num == frame)
				{
					return dictionary;
				}
				num++;
			}
			else if (text.StartsWith("RemoveObject", StringComparison.Ordinal))
			{
				dictionary.Remove(((string?)item3.Attribute("depth")) ?? "");
			}
			else if (text.StartsWith("PlaceObject", StringComparison.Ordinal))
			{
				XElement xElement2 = item3.Element("matrix");
				string text2 = ((string?)item3.Attribute("depth")) ?? "";
				bool flag = dictionary.TryGetValue(text2, out var value);
				if ((string?)item3.Attribute("placeFlagHasCharacter") == "true")
				{
					Dictionary<string, (XElement, SwfBounds.Mtx)> dictionary2 = dictionary;
					string key = text2;
					XElement item = item3;
					SwfBounds.Mtx item2;
					if (xElement2 != null)
					{
						item2 = SwfBounds.Matrix(xElement2);
					}
					else
					{
						item2 = ((flag && (string?)item3.Attribute("placeFlagMove") == "true") ? value.Item2 : SwfBounds.Mtx.Id);
					}
					dictionary2[key] = (item, item2);
				}
				else if (flag && xElement2 != null)
				{
					dictionary[text2] = (value.Item1, SwfBounds.Matrix(xElement2));
				}
			}
		}
		return null;
	}

	private static (Dictionary<string, int> Labels, HashSet<int> Stops, int Count) SpriteLabels(XElement root, string sid)
	{
		XElement xElement = SpriteItem(root, sid);
		Dictionary<string, int> dictionary = new Dictionary<string, int>();
		HashSet<int> hashSet = new HashSet<int>();
		int num = 1;
		foreach (XElement item in xElement.Element("subTags").Elements())
		{
			string text = (string?)item.Attribute("type");
			if (text == "FrameLabelTag")
			{
				dictionary[((string?)item.Attribute("name")) ?? ""] = num;
			}
			else if (text == "DoActionTag" && (((string?)item.Attribute("actionBytes")) ?? "").StartsWith("07", StringComparison.Ordinal))
			{
				hashSet.Add(num);
			}
			else if (text == "ShowFrameTag")
			{
				num++;
			}
		}
		string text2 = (string?)xElement.Attribute("frameCount");
		return (Labels: dictionary, Stops: hashSet, Count: (text2 == null) ? 1 : int.Parse(text2, CultureInfo.InvariantCulture));
	}

	private static (int X, int Y)? FindMarker(ShotImage im, double zoom)
	{
		int num = int.MaxValue;
		int num2 = int.MaxValue;
		byte[] px = im.Px;
		for (int i = 0; i < im.Height; i++)
		{
			for (int j = 0; j < im.Width; j++)
			{
				int num3 = (i * im.Width + j) * 4;
				if (px[num3 + 3] > 200 && px[num3] > 225 && px[num3 + 1] < 40 && px[num3 + 2] > 225)
				{
					if (j < num)
					{
						num = j;
					}
					if (i < num2)
					{
						num2 = i;
					}
				}
			}
		}
		if (num == int.MaxValue)
		{
			return null;
		}
		int num4 = (int)Math.Round(4.0 * zoom);
		for (int k = Math.Max(0, num2 - 2); k < Math.Min(im.Height, num2 + num4 + 2); k++)
		{
			for (int l = Math.Max(0, num - 2); l < Math.Min(im.Width, num + num4 + 2); l++)
			{
				Array.Clear(px, (k * im.Width + l) * 4, 4);
			}
		}
		return (num, num2);
	}

	private static (ShotImage Img, double Mx, double My) LoadFrame(string dir, int f, double zoom)
	{
		ShotImage shotImage = ShotImage.Load(Path.Combine(dir, f + ".png"));
		(int, int)? tuple = FindMarker(shotImage, zoom);
		lock (Marks)
		{
			if (tuple.HasValue)
			{
				(int, int) valueOrDefault = tuple.GetValueOrDefault();
				Marks[dir] = valueOrDefault;
			}
			else if (!Marks.ContainsKey(dir))
			{
				foreach (string item in Directory.GetFiles(dir, "*.png").OrderBy((string x) => x, StringComparer.Ordinal))
				{
					(int, int)? tuple2 = FindMarker(ShotImage.Load(item), zoom);
					if (tuple2.HasValue)
					{
						(int, int) valueOrDefault2 = tuple2.GetValueOrDefault();
						Marks[dir] = valueOrDefault2;
						break;
					}
				}
				if (!Marks.ContainsKey(dir))
				{
					throw new InvalidOperationException("метка не найдена: " + dir);
				}
			}
			var (num, num2) = Marks[dir];
			return (Img: shotImage, Mx: num, My: num2);
		}
	}

	private static ShotImage CropAround(ShotImage im, double cx, double cy, int half)
	{
		return im.Crop((int)Math.Round(cx - (double)half), (int)Math.Round(cy - (double)half), 2 * half, 2 * half);
	}

	private static Kill? KillEffect(XElement root, string src, string sid, CrosshairLayers L, XmlBuilder b)
	{
		int? frame = L.GroupInfo["rifle"].Frame;
		Dictionary<string, XElement> chars;
		string hid;
		if (frame.HasValue)
		{
			int valueOrDefault = frame.GetValueOrDefault();
			chars = new Dictionary<string, XElement>();
			foreach (XElement item14 in root.Descendants("item"))
			{
				if ((((string?)item14.Attribute("type")) ?? "").StartsWith("Define", StringComparison.Ordinal))
				{
					string text = ((string?)item14.Attribute("spriteId")) ?? ((string?)item14.Attribute("shapeId")) ?? ((string?)item14.Attribute("characterID"));
					if (text != null)
					{
						chars.TryAdd(text, item14);
					}
				}
			}
			(XElement, SwfBounds.Mtx)? tuple = DisplayList(root, sid, valueOrDefault)?.Values.FirstOrDefault(((XElement El, SwfBounds.Mtx M) x) => (string?)x.El.Attribute("name") == "hitmarker");
			if (tuple.HasValue)
			{
				(XElement, SwfBounds.Mtx) valueOrDefault2 = tuple.GetValueOrDefault();
				if (valueOrDefault2.Item1 != null)
				{
					hid = (string?)valueOrDefault2.Item1.Attribute("characterId");
					(Dictionary<string, int> Labels, HashSet<int> Stops, int Count) tuple2 = SpriteLabels(root, hid);
					Dictionary<string, int> item = tuple2.Labels;
					int item2 = tuple2.Count;
					Dictionary<string, (int Start, int End, int Bmp, int Anim)> secs = new Dictionary<string, (int, int, int, int)>();
					List<KeyValuePair<string, int>> list = item.OrderBy((KeyValuePair<string, int> kv) => kv.Value).ToList();
					XElement xElement = chars[hid];
					for (int num = 0; num < list.Count; num++)
					{
						var (key, num3) = list[num];
						int num4 = ((num + 1 < list.Count) ? (list[num + 1].Value - 1) : item2);
						int num5 = 1;
						HashSet<string> hashSet = new HashSet<string>();
						foreach (XElement item15 in xElement.Element("subTags").Elements())
						{
							if ((string?)item15.Attribute("type") == "ShowFrameTag")
							{
								num5++;
							}
							else if (num3 <= num5 && num5 <= num4 && (((string?)item15.Attribute("type")) ?? "").StartsWith("Place", StringComparison.Ordinal))
							{
								string text3 = (string?)item15.Attribute("characterId");
								if (text3 != null)
								{
									hashSet.Add(text3);
								}
							}
						}
						int num6 = 0;
						int num7 = 0;
						foreach (string item16 in hashSet)
						{
							(int Bmp, int Anim) tuple3 = Subtree(item16, new HashSet<string>());
							int item3 = tuple3.Bmp;
							int item4 = tuple3.Anim;
							num6 += item3;
							num7 += item4;
						}
						secs[key] = (num3, num4, num6, num7);
					}
					bool flag = Regex.IsMatch(src, "function PLAY_CUSTOM_HITMARKER|hitmarker\\._[xy]scale\\s*=");
					if (!flag && !secs.Values.Any(((int Start, int End, int Bmp, int Anim) s) => s.Bmp >= 2 || s.Anim >= 1))
					{
						return null;
					}
					bool custom = false;
					(string, double, double, double, int?)? tuple4 = (flag ? CustomPlacement(src) : (((string, double, double, double, int?)?)null));
					double num8;
					double num9;
					double num10;
					string text4;
					int num12;
					int num13;
					if (tuple4.HasValue)
					{
						(string, double, double, double, int?) valueOrDefault3 = tuple4.GetValueOrDefault();
						custom = true;
						string item5 = valueOrDefault3.Item1;
						double item6 = valueOrDefault3.Item2;
						double item7 = valueOrDefault3.Item3;
						num8 = valueOrDefault3.Item4;
						num9 = item7;
						num10 = item6;
						text4 = item5;
						int num11;
						if (secs.TryGetValue(text4, out (int, int, int, int) value))
						{
							(num11, _, _, _) = value;
						}
						else
						{
							num11 = 2;
						}
						num12 = num11;
						num13 = Math.Min(item2, num12 + (valueOrDefault3.Item5 ?? item2) - 1);
					}
					else
					{
						if (secs.Count == 0)
						{
							return null;
						}
						int best = secs.Values.Max(((int Start, int End, int Bmp, int Anim) v) => v.Bmp + 10 * v.Anim);
						text4 = list.Select((KeyValuePair<string, int> n) => n.Key).First((string k) => secs[k].Bmp + 10 * secs[k].Anim == best);
						int item8 = secs[text4].Start;
						num13 = secs[text4].End;
						num12 = item8;
						double a = valueOrDefault2.Item2.A;
						double num14 = valueOrDefault2.Item2.Tx / 20.0;
						num8 = valueOrDefault2.Item2.Ty / 20.0;
						num9 = num14;
						num10 = a;
					}
					HashSet<string> hashSet2 = SubtreeSprites(root, hid);
					HashSet<int> frames = new HashSet<int> { valueOrDefault };
					HashSet<string> freezeExcept = hashSet2;
					XDocument xDocument = b.Build(frames, "all", dropInvisible: false, null, null, freezeExcept);
					double[] array = new SwfBounds(xDocument.Root).Rect(hid) ?? new double[4];
					(int, int) value2 = ((int)array[0] - 200 - 80, (int)array[1] - 200 - 80);
					xDocument = b.Build(frames, "all", dropInvisible: false, value2, hid, hashSet2);
					string dir = b.ExportFrames(b.Compile(xDocument, "kill"), hid, "kill_z", 1.5);
					List<KillFrame> list2 = new List<KillFrame>();
					for (int num15 = num12; num15 <= num13; num15++)
					{
						(ShotImage Img, double Mx, double My) tuple6 = LoadFrame(dir, num15, 1.5);
						ShotImage item9 = tuple6.Img;
						double item10 = tuple6.Mx;
						double item11 = tuple6.My;
						double num16 = item10 - (double)value2.Item1 / 20.0 * 1.5;
						double num17 = item11 - (double)value2.Item2 / 20.0 * 1.5;
						(int, int, int, int)? tuple7 = item9.BBox();
						if (tuple7.HasValue)
						{
							(int, int, int, int) valueOrDefault4 = tuple7.GetValueOrDefault();
							ShotImage shotImage = item9.Crop(valueOrDefault4.Item1, valueOrDefault4.Item2, valueOrDefault4.Item3 - valueOrDefault4.Item1, valueOrDefault4.Item4 - valueOrDefault4.Item2);
							if (num10 != 1.0)
							{
								shotImage = shotImage.Resize(Math.Max(1, (int)Math.Round((double)shotImage.Width * num10)), Math.Max(1, (int)Math.Round((double)shotImage.Height * num10)));
							}
							list2.Add(new KillFrame(shotImage, num9 * 1.5 + ((double)valueOrDefault4.Item1 - num16) * num10, num8 * 1.5 + ((double)valueOrDefault4.Item2 - num17) * num10));
						}
						else
						{
							list2.Add(null);
						}
					}
					return new Kill(text4, custom, num10, L.Fps, list2);
				}
			}
			return null;
		}
		return null;
		bool BitmapVisible(string? bid)
		{
			if (bid == null || !chars.TryGetValue(bid, out XElement value3))
			{
				return false;
			}
			if (!((string?)value3.Attribute("type") != "DefineBitsLossless2Tag"))
			{
				string text5 = (string?)value3.Attribute("zlibBitmapData");
				if (text5 != null && text5.Length > 0)
				{
					try
					{
						byte[] array2 = Inflate(Convert.FromHexString(text5));
						for (int i = 0; i < array2.Length; i += 4)
						{
							if (array2[i] != 0)
							{
								return true;
							}
						}
						return false;
					}
					catch
					{
						return true;
					}
				}
			}
			return (((string?)value3.Attribute("type")) ?? "").StartsWith("DefineBits", StringComparison.Ordinal);
		}
		(int Bmp, int Anim) Subtree(string cid, HashSet<string> seen)
		{
			if (!seen.Add(cid) || !chars.TryGetValue(cid, out XElement value3))
			{
				return (Bmp: 0, Anim: 0);
			}
			int num18 = 0;
			int num19 = 0;
			string text5 = ((string?)value3.Attribute("type")) ?? "";
			if (text5.StartsWith("DefineShape", StringComparison.Ordinal))
			{
				foreach (XElement item17 in value3.DescendantsAndSelf())
				{
					if ((string?)item17.Attribute("type") == "FILLSTYLE")
					{
						string text6 = (string?)item17.Attribute("bitmapId");
						if (text6 != null && BitmapVisible(text6))
						{
							num18++;
						}
					}
				}
			}
			else if (text5 == "DefineSpriteTag")
			{
				string text7 = (string?)value3.Attribute("frameCount");
				if (text7 != null && int.Parse(text7, CultureInfo.InvariantCulture) > 1 && cid != hid)
				{
					num19++;
				}
				foreach (XElement item18 in value3.Element("subTags").Elements())
				{
					if ((((string?)item18.Attribute("type")) ?? "").StartsWith("Place", StringComparison.Ordinal))
					{
						string text8 = (string?)item18.Attribute("characterId");
						if (text8 != null)
						{
							(int Bmp, int Anim) tuple8 = Subtree(text8, seen);
							int item12 = tuple8.Bmp;
							int item13 = tuple8.Anim;
							num18 += item12;
							num19 += item13;
						}
					}
				}
			}
			return (Bmp: num18, Anim: num19);
		}
	}

	private static (string Sec, double Scale, double Dx, double Dy, int? Ticks)? CustomPlacement(string src)
	{
		Match match = Regex.Match(src, "function PLAY_CUSTOM_HITMARKER\\(\\)\\s*\\{(.*?)\\n   \\}", RegexOptions.Singleline);
		if (!match.Success)
		{
			return null;
		}
		string value = match.Groups[1].Value;
		Match match2 = Regex.Match(value, "hitmarker\\._xscale\\s*=\\s*([\\d.]+)");
		Match match3 = Regex.Match(value, "hitmarker\\._x\\s*=\\s*this\\.screenWidth\\s*\\*\\s*([\\d.]+)\\s*-\\s*this\\.reticleMC\\._x\\s*-\\s*([\\d.]+)");
		Match match4 = Regex.Match(value, "hitmarker\\._y\\s*=\\s*this\\.screenHeight\\s*\\*\\s*([\\d.]+)\\s*-\\s*this\\.reticleMC\\._y\\s*-\\s*([\\d.]+)");
		Match match5 = Regex.Match(value, "gotoAndPlay\\(\"(\\w+)\"\\)");
		Match match6 = Regex.Match(value, "killmarkerTicks\\s*>=\\s*(\\d+)");
		if (!match3.Success || !match4.Success || !match5.Success)
		{
			return null;
		}
		Match match7 = Regex.Match(src, "var screenWidth = (\\d+)");
		Match match8 = Regex.Match(src, "var screenHeight = (\\d+)");
		double num = (match7.Success ? P(match7.Groups[1]) : 1280.0);
		double num2 = (match8.Success ? P(match8.Groups[1]) : 720.0);
		return (match5.Groups[1].Value, match2.Success ? (P(match2.Groups[1]) / 100.0) : 1.0, num * P(match3.Groups[1]) - num / 2.0 - P(match3.Groups[2]), num2 * P(match4.Groups[1]) - num2 / 2.0 - P(match4.Groups[2]), match6.Success ? new int?(int.Parse(match6.Groups[1].Value, CultureInfo.InvariantCulture)) : ((int?)null));
		static double P(global::System.Text.RegularExpressions.Group g)
		{
			return double.Parse(g.Value, CultureInfo.InvariantCulture);
		}
	}

	private static HashSet<string> SubtreeSprites(XElement root, string cid)
	{
		Dictionary<string, XElement> dictionary = (from x in root.Descendants("item")
			where (string?)x.Attribute("type") == "DefineSpriteTag"
			group x by ((string?)x.Attribute("spriteId")) ?? "").ToDictionary((IGrouping<string, XElement> g) => g.Key, (IGrouping<string, XElement> g) => g.Last());
		HashSet<string> hashSet = new HashSet<string>();
		Stack<string> stack = new Stack<string>();
		stack.Push(cid);
		while (stack.Count > 0)
		{
			string text = stack.Pop();
			if (hashSet.Contains(text) || !dictionary.TryGetValue(text, out var value))
			{
				continue;
			}
			hashSet.Add(text);
			foreach (XElement item in value.Element("subTags").Elements())
			{
				if ((((string?)item.Attribute("type")) ?? "").StartsWith("Place", StringComparison.Ordinal))
				{
					string text2 = (string?)item.Attribute("characterId");
					if (text2 != null)
					{
						stack.Push(text2);
					}
				}
			}
		}
		return hashSet;
	}

	internal static byte[] Inflate(byte[] z)
	{
		using MemoryStream stream = new MemoryStream(z);
		using ZLibStream zLibStream = new ZLibStream(stream, CompressionMode.Decompress);
		using MemoryStream memoryStream = new MemoryStream();
		zLibStream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}
}
