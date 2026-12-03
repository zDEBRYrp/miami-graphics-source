using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxKillSignBuilder
{
	internal readonly record struct Mat(double A, double D, double B, double C, int Tx, int Ty);

	internal sealed record Tool(string Java, string Jar, string Code = "killSignTool");

	public const int Version = 4;

	public const string Linkage = "mgKillSign";

	public const string Function = "MG_KILL_SIGN";

	public const string OrigFunction = "MG_HM_ORIG";

	public const string StampFunction = "MG_KS_STAMP";

	public const string StampPrefix = "mgks4:";

	private static readonly Regex StampRx = new Regex("mgks4:[0-9a-f]{16}", RegexOptions.CultureInvariant);

	internal const string VanillaBody = "{\n      if(params[0] == 1)\n      {\n         this.hitmarker.gotoAndPlay(\"playHitmarkerKill\");\n      }\n      else if(params[0] == 2)\n      {\n         this.hitmarker.gotoAndPlay(\"playHitmarkerShot\");\n      }\n   }";

	public const string HudFunction = "MG_KS_SHOW";

	public const int HudDepth = 1048001;

	private static readonly Regex IdAttr = new Regex("^(?:spriteId|shapeId|characterID|characterId|fontId|fontID|buttonId|textId|bitmapId)$", RegexOptions.CultureInvariant);

	public static string StampOfKey(string cacheKey)
	{
		return "mgks4:" + cacheKey.Substring(0, Math.Min(16, cacheKey.Length));
	}

	public static string? StampIn(byte[]? gfx)
	{
		string text = ReticleBuilderService.TryGetSwfBodyText(gfx);
		if (text != null)
		{
			Match match = StampRx.Match(text);
			if (match != null && match.Success)
			{
				return match.Value;
			}
		}
		return null;
	}

	public static double CenterY(string place, double sizeStage, double stageH)
	{
		return place switch
		{
			"top" => 0.16 * stageH, 
			"center" => 0.5 * stageH, 
			"above" => 0.5 * stageH - sizeStage / 2.0 - 18.0, 
			_ => 0.87 * stageH, 
		};
	}

	public static double CenterX(FxKillSignPart part, double stageW, double stageH)
	{
		int? x = part.X;
		if (x.HasValue)
		{
			int valueOrDefault = x.GetValueOrDefault();
			if (part.Y.HasValue)
			{
				return stageW / 2.0 + (double)valueOrDefault * stageH / 1080.0;
			}
		}
		return stageW / 2.0;
	}

	public static double SizeOnStage(int sizePx, double stageH)
	{
		return (double)sizePx * stageH / 1080.0;
	}

	public static List<FxKillSignKey> Keys(FxKillSignPart part, double fps)
	{
		return FxKillSignMotion.Keys(part, fps);
	}

	internal static List<long> SpeedDelays(IReadOnlyList<FxKillSignFrame> frames, int speed)
	{
		double k = 100.0 / (double)Math.Clamp(speed, 25, 400);
		return frames.Select((FxKillSignFrame f) => Math.Max(1L, (long)Math.Round((double)f.DelayMs * k))).ToList();
	}

	internal static List<int> Sequence(IReadOnlyList<FxKillSignFrame> frames, double fps, int speed)
	{
		List<int> list = new List<int>();
		if (frames.Count == 1)
		{
			list.Add(0);
			return list;
		}
		List<long> list2 = SpeedDelays(frames, speed);
		int num = Math.Clamp((int)Math.Round((double)Math.Max(1L, list2.Sum()) / 1000.0 * fps), 1, 600);
		for (int i = 0; i < num; i++)
		{
			double num2 = (double)i * 1000.0 / fps;
			int num3 = 0;
			long num4 = 0L;
			while (num3 < frames.Count - 1 && (double)(num4 + list2[num3]) <= num2)
			{
				num4 += list2[num3++];
			}
			list.Add(num3);
		}
		return list;
	}

	internal static (Mat M, int Alpha) KeyMatrix(double k, FxKillSignKey key)
	{
		double num = 0.0;
		double num2 = 1.0;
		if (key.Rot != 0.0)
		{
			double num3 = key.Rot * Math.PI / 180.0;
			num = Math.Sin(num3);
			num2 = Math.Cos(num3);
		}
		return (M: new Mat(R(k * key.Sx * num2), R(k * key.Sy * num2), R(k * key.Sx * num), R((0.0 - k) * key.Sy * num), (int)Math.Round(key.Dx * 20.0), (int)Math.Round(key.Dy * 20.0)), Alpha: (int)Math.Round(key.Alpha * 256.0));
		static double R(double v)
		{
			return FxKillSignMotion.R4(v);
		}
	}

	public static bool HasSign(byte[]? gfx)
	{
		return ReticleBuilderService.TryGetSwfBodyText(gfx)?.Contains("MG_KILL_SIGN", StringComparison.Ordinal) ?? false;
	}

	public static bool HasHudSign(byte[]? gfx)
	{
		return ReticleBuilderService.TryGetSwfBodyText(gfx)?.Contains("MG_KS_SHOW", StringComparison.Ordinal) ?? false;
	}

	internal static bool HasSprite(byte[]? gfx)
	{
		return ReticleBuilderService.TryGetSwfBodyText(gfx)?.Contains("mgKillSign", StringComparison.Ordinal) ?? false;
	}

	public static string CacheKey(byte[] baseGfx, FxKillSignPart? part)
	{
		if (part != null && !FxAmmoScript.HasAmmo(baseGfx))
		{
			return FxJournal.Sha(Encoding.UTF8.GetBytes($"ks{4}|{FxJournal.Sha(baseGfx)}|{FxDoc.KillSignJson(part)}")).Substring(0, 32).ToLowerInvariant();
		}
		string value = ((part == null) ? "-" : FxDoc.KillSignJson(part));
		return FxJournal.Sha(Encoding.UTF8.GetBytes($"rs{4}|{FxJournal.Sha(baseGfx)}|{value}")).Substring(0, 32).ToLowerInvariant();
	}

	internal static int TargetSide(FxKillSignPart part, int frames, int storedSide)
	{
		int num = Math.Min(storedSide, part.Size * 2);
		if (frames > 1)
		{
			num = Math.Min(num, (int)Math.Sqrt(4000000.0 / (double)frames));
		}
		return Math.Max(16, num);
	}

	public static byte[] Build(byte[] baseGfx, FxKillSignPart? part, string java, string ffdecJar)
	{
		return FxHudPrimary.TryKillSign(baseGfx, part) ?? BuildWithFfdec(baseGfx, part, java, ffdecJar);
	}

	public static string StampFor(byte[] baseGfx, FxKillSignPart part)
	{
		return StampOfKey(CacheKey(baseGfx, part));
	}

	public static byte[] BuildWithFfdec(byte[] baseGfx, FxKillSignPart? part, string java, string ffdecJar)
	{
		HudCoreShadow.Ticket t = HudCoreShadow.StartKillSign(baseGfx, part);
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			byte[] array = BuildViaFfdec(baseGfx, part, java, ffdecJar);
			HudCoreShadow.Finish(t, array, null, stopwatch.ElapsedMilliseconds);
			return array;
		}
		catch (Exception ex)
		{
			HudCoreShadow.Finish(t, null, (ex is FxException ex2) ? ex2.Code : ex.GetType().Name, stopwatch.ElapsedMilliseconds);
			throw;
		}
	}

	private static byte[] BuildViaFfdec(byte[] baseGfx, FxKillSignPart? part, string java, string ffdecJar)
	{
		bool flag = FxAmmoScript.HasAmmo(baseGfx);
		bool flag2 = HasSign(baseGfx);
		if (part == null && !flag && !flag2)
		{
			throw new ArgumentException("нечего собирать");
		}
		Tool ff = new Tool(java, ffdecJar);
		if (!ReticleBuilderService.LooksLikeReticleGfx(baseGfx))
		{
			throw new FxException("killSignNotReticle");
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_ks_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Path.Combine(text, "t.swf");
			string text3 = Path.Combine(text, "t.xml");
			File.WriteAllBytes(text2, SwapHeader(baseGfx, toSwf: true));
			string text4 = text2;
			var (stageW, stageH) = HeaderStage(baseGfx);
			if (HasSprite(baseGfx))
			{
				Run(ff, "swf2xml", "-swf2xml", text2, text3);
				if (!File.Exists(text3))
				{
					throw new FxException("killSignTool", ("step", "swf2xml"));
				}
				XDocument xDocument = XDocument.Load(text3, LoadOptions.None);
				RemoveOld(xDocument.Root.Element("tags") ?? throw new FxException("killSignTool", ("step", "xml")));
				text4 = Path.Combine(text, "shaped.swf");
				SaveXmlSwf(ff, xDocument, Path.Combine(text, "gen.xml"), text4);
				if (!File.Exists(text4) || !ReticleBuilderService.LooksLikeReticleGfx(File.ReadAllBytes(text4)))
				{
					throw new FxException("killSignTool", ("step", "xml2swf"));
				}
			}
			string text5 = Path.Combine(text, "scripts");
			Directory.CreateDirectory(text5);
			Run(ff, "script", "-export", "script", text5, text4);
			string text6 = Directory.GetFiles(text5, "HUD_RETICLE.as", SearchOption.AllDirectories).FirstOrDefault() ?? throw new FxException("killSignTool", ("step", "HUD_RETICLE.as"));
			string[] files = Directory.GetFiles(text5, "*.as", SearchOption.AllDirectories);
			foreach (string text7 in files)
			{
				if (!string.Equals(text7, text6, StringComparison.OrdinalIgnoreCase))
				{
					File.Delete(text7);
				}
			}
			string text8 = File.ReadAllText(text6);
			if (flag)
			{
				text8 = FxAmmoScript.Strip(text8);
			}
			if (part != null)
			{
				text8 = PatchScript(text8, part, stageW, stageH, StampFor(baseGfx, part));
			}
			else if (flag2)
			{
				text8 = StripScript(text8);
			}
			File.WriteAllText(text6, text8);
			string text9 = Path.Combine(text, "final.swf");
			Run(ff, "importScript", "-importScript", text4, text9, text5);
			if (!File.Exists(text9))
			{
				throw new FxException("killSignTool", ("step", "importScript"));
			}
			byte[] array = SwapHeader(File.ReadAllBytes(text9), toSwf: false);
			if (!ReticleBuilderService.LooksLikeReticleGfx(array) || part != null != HasSign(array) || FxAmmoScript.HasAmmo(array) || HasSprite(array))
			{
				throw new FxException("killSignTool", ("step", "check"));
			}
			return array;
		}
		finally
		{
			if (Environment.GetEnvironmentVariable("MG_KS_KEEP") == "1")
			{
				Console.WriteLine("[FxKillSign] папка сборки: " + text);
			}
			else
			{
				try
				{
					Directory.Delete(text, recursive: true);
				}
				catch
				{
				}
			}
		}
	}

	internal static void Run(Tool ff, string step, params string[] args)
	{
		string text = AnsiPath.ForExe(ff.Java);
		ProcessStartInfo processStartInfo = new ProcessStartInfo(text)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8
		};
		string[] array = new string[5]
		{
			"-Xms32m",
			"-Xmx1g",
			"-XX:+UseSerialGC",
			"-jar",
			AnsiPath.ForArg(ff.Jar)
		};
		foreach (string item in array)
		{
			processStartInfo.ArgumentList.Add(item);
		}
		array = args;
		foreach (string arg in array)
		{
			processStartInfo.ArgumentList.Add(AnsiPath.ForArg(arg));
		}
		JavaLaunch.Apply(processStartInfo);
		StringBuilder tail = new StringBuilder();
		try
		{
			using Process process = new Process
			{
				StartInfo = processStartInfo
			};
			process.OutputDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				Keep(e.Data);
			};
			process.ErrorDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				Keep(e.Data);
			};
			process.Start();
			JavaLaunch.Started(processStartInfo, process, "/_/MiamiGraphics.Core/Services/Fx/FxKillSign.cs", "Run");
			try
			{
				process.PriorityClass = ProcessPriorityClass.BelowNormal;
			}
			catch
			{
			}
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			if (!process.WaitForExit(180000))
			{
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				throw new TimeoutException("180 s");
			}
			process.WaitForExit();
			if (process.ExitCode != 0)
			{
				throw new InvalidOperationException("exit " + process.ExitCode);
			}
		}
		catch (Exception ex)
		{
			string value;
			lock (tail)
			{
				value = tail.ToString().Trim();
			}
			Console.WriteLine($"[FxKillSign] FFDec {step}: {ex.Message}\n{value}");
			FeatureLog.Write((ff.Code == "ammoTool") ? "патроны у прицела" : "знак на килле", $"FFDec {step}: java={ff.Java}{((text != ff.Java) ? (" (как " + text + ")") : "")} {ex.Message}\n  {value}");
			throw new FxException(ff.Code, ("step", step));
		}
		void Keep(string? line)
		{
			if (string.IsNullOrWhiteSpace(line))
			{
				return;
			}
			lock (tail)
			{
				tail.AppendLine((line.Length > 300) ? line.Substring(0, 300) : line);
				if (tail.Length > 4000)
				{
					tail.Remove(0, tail.Length - 4000);
				}
			}
		}
	}

	internal static byte[] SwapHeader(byte[] b, bool toSwf)
	{
		byte[] array = (byte[])b.Clone();
		if (array.Length < 3)
		{
			return array;
		}
		if (toSwf)
		{
			if (array[0] == 71 && array[1] == 70 && array[2] == 88)
			{
				array[0] = 70;
				array[1] = 87;
				array[2] = 83;
			}
			else if (array[0] == 67 && array[1] == 70 && array[2] == 88)
			{
				array[1] = 87;
				array[2] = 83;
			}
		}
		else if (array[0] == 70 && array[1] == 87 && array[2] == 83)
		{
			array[0] = 71;
			array[1] = 70;
			array[2] = 88;
		}
		else if (array[0] == 67 && array[1] == 87 && array[2] == 83)
		{
			array[1] = 70;
			array[2] = 88;
		}
		return array;
	}

	private static (double W, double H, double Fps) Stage(XDocument doc)
	{
		XElement? root = doc.Root;
		XElement xElement = root.Element("displayRect");
		double num = ((xElement != null) ? ((double.Parse(((string?)xElement.Attribute("Xmax")) ?? "25600", CultureInfo.InvariantCulture) - double.Parse(((string?)xElement.Attribute("Xmin")) ?? "0", CultureInfo.InvariantCulture)) / 20.0) : 1280.0);
		double num2 = ((xElement != null) ? ((double.Parse(((string?)xElement.Attribute("Ymax")) ?? "14400", CultureInfo.InvariantCulture) - double.Parse(((string?)xElement.Attribute("Ymin")) ?? "0", CultureInfo.InvariantCulture)) / 20.0) : 720.0);
		double item = ((double.TryParse((string?)root.Attribute("frameRate"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && result > 1.0) ? result : 30.0);
		if (num < 100.0 || num2 < 100.0)
		{
			num2 = 720.0;
			num = 1280.0;
		}
		return (W: num, H: num2, Fps: item);
	}

	internal static (double W, double H) HeaderStage(byte[] gfx)
	{
		var (item, item2, _) = HeaderInfo(gfx);
		return (W: item, H: item2);
	}

	internal static (double W, double H, double Fps) HeaderInfo(byte[] gfx)
	{
		try
		{
			byte[] head;
			int bit;
			int nb;
			if (gfx.Length > 8 && gfx[0] == 67)
			{
				using ZLibStream zLibStream = new ZLibStream(new MemoryStream(gfx, 8, gfx.Length - 8), CompressionMode.Decompress);
				head = new byte[32];
				int num;
				for (int i = 0; i < head.Length; i += num)
				{
					if ((num = zLibStream.Read(head, i, head.Length - i)) <= 0)
					{
						break;
					}
				}
				long Bits(int count)
				{
					long num10 = 0L;
					int num11 = 0;
					while (num11 < count)
					{
						num10 = (num10 << 1) | (uint)((head[bit >> 3] >> 7 - (bit & 7)) & 1);
						num11++;
						bit++;
					}
					return num10;
				}
				long Signed()
				{
					long num10 = Bits(nb);
					if ((num10 & (1L << nb - 1)) == 0L)
					{
						return num10;
					}
					return num10 - (1L << nb);
				}
			}
			else
			{
				head = gfx.Skip(8).Take(32).ToArray();
			}
			bit = 0;
			nb = (int)Bits(5);
			long num2 = Signed();
			long num3 = Signed();
			long num4 = Signed();
			long num5 = Signed();
			double num6 = (double)(num3 - num2) / 20.0;
			double num7 = (double)(num5 - num4) / 20.0;
			int num8 = bit + 7 >> 3;
			double num9 = ((num8 + 1 < head.Length) ? ((double)(head[num8] | (head[num8 + 1] << 8)) / 256.0) : 0.0);
			if (num9 <= 1.0)
			{
				num9 = 30.0;
			}
			return (num6 >= 100.0 && num7 >= 100.0) ? (W: num6, H: num7, Fps: num9) : (W: 1280.0, H: 720.0, Fps: num9);
		}
		catch
		{
			return (W: 1280.0, H: 720.0, Fps: 30.0);
		}
	}

	internal static void SaveXmlSwf(Tool ff, XDocument doc, string xmlPath, string swfPath)
	{
		using (XmlWriter writer = XmlWriter.Create(xmlPath, new XmlWriterSettings
		{
			Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
		}))
		{
			doc.Save(writer);
		}
		Run(ff, "xml2swf", "-xml2swf", xmlPath, swfPath);
	}

	internal static (double W, double H, double Fps) StageOf(XDocument doc)
	{
		return Stage(doc);
	}

	private static XElement Item(string type, params object[] content)
	{
		return new XElement("item", new XAttribute("type", type), content);
	}

	internal static int RemoveOld(XElement tags)
	{
		List<XElement> list = (from e in tags.Elements("item")
			where (string?)e.Attribute("type") == "ExportAssetsTag" && (e.Element("names")?.Elements("item").Any((XElement n) => n.Value == "mgKillSign") ?? false)
			select e).ToList();
		if (list.Count == 0)
		{
			return 0;
		}
		Dictionary<string, XElement> dictionary = new Dictionary<string, XElement>(StringComparer.Ordinal);
		foreach (XElement item in tags.Elements("item"))
		{
			if ((((string?)item.Attribute("type")) ?? "").StartsWith("Define", StringComparison.Ordinal))
			{
				string text = ((string?)item.Attribute("spriteId")) ?? ((string?)item.Attribute("shapeId")) ?? ((string?)item.Attribute("characterID"));
				if (text != null)
				{
					dictionary.TryAdd(text, item);
				}
			}
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		Stack<string> stack = new Stack<string>();
		foreach (XElement item2 in list)
		{
			foreach (string item3 in item2.Element("tags")?.Elements("item").Select((XElement x) => x.Value) ?? Enumerable.Empty<string>())
			{
				stack.Push(item3);
			}
		}
		while (stack.Count > 0)
		{
			string text2 = stack.Pop();
			if (!hashSet.Add(text2) || !dictionary.TryGetValue(text2, out var value))
			{
				continue;
			}
			foreach (XElement item4 in value.Descendants("item"))
			{
				if ((((string?)item4.Attribute("type")) ?? "").StartsWith("PlaceObject", StringComparison.Ordinal))
				{
					string text3 = (string?)item4.Attribute("characterId");
					if (text3 != null && text3 != "0")
					{
						stack.Push(text3);
					}
				}
				if ((string?)item4.Attribute("type") == "FILLSTYLE")
				{
					string text4 = (string?)item4.Attribute("bitmapId");
					if (text4 != null && text4 != "0" && text4 != "65535")
					{
						stack.Push(text4);
					}
				}
			}
		}
		int num = 0;
		foreach (string item5 in hashSet)
		{
			if (dictionary.TryGetValue(item5, out var value2))
			{
				value2.Remove();
				num++;
			}
		}
		foreach (XElement item6 in list)
		{
			item6.Remove();
		}
		return num;
	}

	internal static void AddSprite(XDocument doc, FxKillSignPart part, IReadOnlyList<FxKillSignFrame> frames, double stageH, double fps)
	{
		XElement xElement = doc.Root.Element("tags") ?? throw new FxException("killSignTool", ("step", "xml"));
		RemoveOld(xElement);
		int num = 0;
		foreach (XAttribute item in doc.Descendants().Attributes())
		{
			if (IdAttr.IsMatch(item.Name.LocalName) && int.TryParse(item.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) && result < 65535)
			{
				num = Math.Max(num, result);
			}
		}
		int num2 = num + 1;
		List<int> list = Sequence(frames, fps, part.GifSpeed);
		List<int> list2 = list.Distinct().ToList();
		int num3 = Math.Max(frames[0].Width, frames[0].Height);
		int num4 = TargetSide(part, list2.Count, num3);
		double num5 = Math.Min(1.0, (double)num4 / (double)num3);
		int num6 = Math.Max(1, (int)Math.Round((double)frames[0].Width * num5));
		int num7 = Math.Max(1, (int)Math.Round((double)frames[0].Height * num5));
		List<XElement> list3 = new List<XElement>();
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		foreach (int item2 in list2)
		{
			FxKillSignFrame fxKillSignFrame = frames[item2];
			byte[] rgba = ((num6 == fxKillSignFrame.Width && num7 == fxKillSignFrame.Height) ? fxKillSignFrame.Rgba : FxKillSignStore.Resize(fxKillSignFrame.Rgba, fxKillSignFrame.Width, fxKillSignFrame.Height, num6, num7));
			int num8 = num2++;
			int num9 = num2++;
			list3.Add(Bitmap(num8, num6, num7, rgba));
			list3.Add(Shape(num9, num8, num6, num7));
			dictionary[item2] = num9;
			if (num2 > 65000)
			{
				throw new FxException("killSignTool", ("step", "ids"));
			}
		}
		int num10 = num2++;
		List<XElement> list4 = new List<XElement>();
		int num11 = -1;
		for (int i = 0; i < list.Count; i++)
		{
			int num12 = list[i];
			if (num12 != num11)
			{
				list4.Add(Place(dictionary[num12], num11 >= 0, null, null));
			}
			num11 = num12;
			if (!part.Loop && list.Count > 1 && i == list.Count - 1)
			{
				list4.Add(Item("DoActionTag", new XAttribute("actionBytes", "0700"), new XAttribute("forceWriteAsLong", "false")));
			}
			list4.Add(Item("ShowFrameTag", new XAttribute("forceWriteAsLong", "false")));
		}
		list3.Add(Sprite(num10, list4));
		double k = SizeOnStage(part.Size, stageH) / (double)Math.Max(num6, num7);
		List<FxKillSignKey> list5 = Keys(part, fps);
		int id = num2++;
		List<XElement> list6 = new List<XElement>();
		list6.Add(Item("DoActionTag", new XAttribute("actionBytes", "0700"), new XAttribute("forceWriteAsLong", "false")));
		list6.Add(Item("ShowFrameTag", new XAttribute("forceWriteAsLong", "false")));
		List<XElement> list7 = list6;
		(Mat, int)? tuple = null;
		(Mat, int) tuple2;
		for (int j = 0; j < list5.Count; tuple = tuple2, list7.Add(Item("ShowFrameTag", new XAttribute("forceWriteAsLong", "false"))), j++)
		{
			tuple2 = KeyMatrix(k, list5[j]);
			if (!tuple.HasValue)
			{
				list7.Add(Place(num10, move: false, tuple2.Item1, tuple2.Item2));
				continue;
			}
			(Mat, int)? tuple3 = tuple;
			(Mat, int) tuple4 = tuple2;
			bool hasValue = tuple3.HasValue;
			if (hasValue)
			{
				if (!hasValue)
				{
					continue;
				}
				(Mat, int) valueOrDefault = tuple3.GetValueOrDefault();
				if (!(valueOrDefault.Item1 != tuple4.Item1) && valueOrDefault.Item2 == tuple4.Item2)
				{
					continue;
				}
			}
			list7.Add(Place(0, move: true, tuple2.Item1, tuple2.Item2));
		}
		list7.Add(Item("RemoveObject2Tag", new XAttribute("depth", "1"), new XAttribute("forceWriteAsLong", "false")));
		list7.Add(Item("DoActionTag", new XAttribute("actionBytes", "961000070100000007010000000074686973001c960d0000676f746f416e6453746f7000521700"), new XAttribute("forceWriteAsLong", "false")));
		list7.Add(Item("ShowFrameTag", new XAttribute("forceWriteAsLong", "false")));
		list3.Add(Sprite(id, list7));
		list3.Add(Item("ExportAssetsTag", new XAttribute("forceWriteAsLong", "true"), new XElement("tags", new XElement("item", id.ToString(CultureInfo.InvariantCulture))), new XElement("names", new XElement("item", "mgKillSign"))));
		XElement xElement2 = xElement.Elements("item").FirstOrDefault((XElement e) =>
		{
			string text = (string?)e.Attribute("type");
			return (text == "DoActionTag" || text == "DoInitActionTag") ? true : false;
		}) ?? xElement.Elements("item").LastOrDefault((XElement e) => (string?)e.Attribute("type") == "ShowFrameTag");
		if (xElement2 != null)
		{
			xElement2.AddBeforeSelf(list3);
		}
		else
		{
			xElement.Add(list3);
		}
	}

	private static XElement Sprite(int id, List<XElement> sub)
	{
		int num = sub.Count((XElement e) => (string?)e.Attribute("type") == "ShowFrameTag");
		return Item("DefineSpriteTag", new XAttribute("forceWriteAsLong", "true"), new XAttribute("frameCount", num), new XAttribute("hasEndTag", "true"), new XAttribute("spriteId", id), new XElement("subTags", sub));
	}

	private static XElement Bitmap(int id, int w, int h, byte[] rgba)
	{
		byte[] array = new byte[w * h * 4];
		for (int i = 0; i < w * h; i++)
		{
			int num = rgba[i * 4 + 3];
			array[i * 4] = (byte)num;
			array[i * 4 + 1] = (byte)((rgba[i * 4] * num + 127) / 255);
			array[i * 4 + 2] = (byte)((rgba[i * 4 + 1] * num + 127) / 255);
			array[i * 4 + 3] = (byte)((rgba[i * 4 + 2] * num + 127) / 255);
		}
		using MemoryStream memoryStream = new MemoryStream();
		using (ZLibStream zLibStream = new ZLibStream(memoryStream, CompressionLevel.Optimal, leaveOpen: true))
		{
			zLibStream.Write(array, 0, array.Length);
		}
		return Item("DefineBitsLossless2Tag", new XAttribute("bitmapColorTableSize", "0"), new XAttribute("bitmapFormat", "5"), new XAttribute("bitmapHeight", h), new XAttribute("bitmapWidth", w), new XAttribute("characterID", id), new XAttribute("forceWriteAsLong", "true"), new XAttribute("zlibBitmapData", Convert.ToHexString(memoryStream.ToArray()).ToLowerInvariant()));
	}

	private static int SignedBits(long v)
	{
		if (v == 0L)
		{
			return 2;
		}
		int i;
		for (i = 1; -(1L << i - 1) > v || v > (1L << i - 1) - 1; i++)
		{
		}
		return Math.Max(i, 2);
	}

	private static XElement Shape(int id, int bitmapId, int w, int h)
	{
		int num = -w * 10;
		int num2 = -h * 10;
		int num3 = num + w * 20;
		int num4 = num2 + h * 20;
		int num5 = new int[4] { num, num3, num2, num4 }.Max((int v) => SignedBits(v));
		return Item("DefineShape2Tag", new XAttribute("forceWriteAsLong", "false"), new XAttribute("shapeId", id), new XElement("shapeBounds", new XAttribute("type", "RECT"), new XAttribute("Xmax", num3), new XAttribute("Xmin", num), new XAttribute("Ymax", num4), new XAttribute("Ymin", num2), new XAttribute("nbits", num5)), new XElement("shapes", new XAttribute("type", "SHAPEWITHSTYLE"), new XAttribute("numFillBits", "1"), new XAttribute("numLineBits", "0"), new XElement("fillStyles", new XAttribute("type", "FILLSTYLEARRAY"), new XElement("fillStyles", Item("FILLSTYLE", new XAttribute("bitmapId", bitmapId), new XAttribute("fillStyleType", "65"), new XElement("bitmapMatrix", new XAttribute("type", "MATRIX"), new XAttribute("hasRotate", "false"), new XAttribute("hasScale", "true"), new XAttribute("nRotateBits", "0"), new XAttribute("nScaleBits", "22"), new XAttribute("nTranslateBits", Math.Max(SignedBits(num), SignedBits(num2))), new XAttribute("rotateSkew0", "0.0"), new XAttribute("rotateSkew1", "0.0"), new XAttribute("scaleX", "20.0"), new XAttribute("scaleY", "20.0"), new XAttribute("translateX", num), new XAttribute("translateY", num2))))), new XElement("lineStyles", new XAttribute("type", "LINESTYLEARRAY"), new XElement("lineStyles"), new XElement("lineStyles2")), new XElement("shapeRecords", Item("StyleChangeRecord", new XAttribute("fillStyle0", "1"), new XAttribute("fillStyle1", "0"), new XAttribute("lineStyle", "0"), new XAttribute("moveBits", Math.Max(SignedBits(num), SignedBits(num2))), new XAttribute("moveDeltaX", num), new XAttribute("moveDeltaY", num2), new XAttribute("numFillBits", "0"), new XAttribute("numLineBits", "0"), new XAttribute("stateFillStyle0", "true"), new XAttribute("stateFillStyle1", "false"), new XAttribute("stateLineStyle", "false"), new XAttribute("stateMoveTo", "true"), new XAttribute("stateNewStyles", "false")), Edge(w * 20, 0), Edge(0, h * 20), Edge(-w * 20, 0), Edge(0, -h * 20), Item("EndShapeRecord", new XAttribute("endOfShape", "0")))));
		static XElement Edge(int dx, int dy)
		{
			return Item("StraightEdgeRecord", new XAttribute("deltaX", dx), new XAttribute("deltaY", dy), new XAttribute("generalLineFlag", "false"), new XAttribute("numBits", Math.Max(SignedBits((dx == 0) ? dy : dx) - 2, 0)), new XAttribute("vertLineFlag", (dx == 0) ? "true" : "false"));
		}
	}

	private static XElement Place(int charId, bool move, Mat? matrix, int? alpha)
	{
		bool flag = charId != 0;
		XElement xElement = Item("PlaceObject2Tag", new XAttribute("characterId", charId), new XAttribute("clipDepth", "0"), new XAttribute("depth", "1"), new XAttribute("forceWriteAsLong", "false"), new XAttribute("placeFlagHasCharacter", flag ? "true" : "false"), new XAttribute("placeFlagHasClipActions", "false"), new XAttribute("placeFlagHasClipDepth", "false"), new XAttribute("placeFlagHasColorTransform", alpha.HasValue ? "true" : "false"), new XAttribute("placeFlagHasMatrix", matrix.HasValue ? "true" : "false"), new XAttribute("placeFlagHasName", "false"), new XAttribute("placeFlagHasRatio", "false"), new XAttribute("placeFlagMove", move ? "true" : "false"), new XAttribute("ratio", "0"));
		if (matrix.HasValue)
		{
			Mat valueOrDefault = matrix.GetValueOrDefault();
			bool flag2 = valueOrDefault.B != 0.0 || valueOrDefault.C != 0.0;
			xElement.Add(new XElement("matrix", new XAttribute("type", "MATRIX"), new XAttribute("hasRotate", flag2 ? "true" : "false"), new XAttribute("hasScale", "true"), new XAttribute("nRotateBits", "0"), new XAttribute("nScaleBits", "0"), new XAttribute("nTranslateBits", "0"), new XAttribute("rotateSkew0", F(valueOrDefault.B)), new XAttribute("rotateSkew1", F(valueOrDefault.C)), new XAttribute("scaleX", F(valueOrDefault.A)), new XAttribute("scaleY", F(valueOrDefault.D)), new XAttribute("translateX", valueOrDefault.Tx), new XAttribute("translateY", valueOrDefault.Ty)));
		}
		if (alpha.HasValue)
		{
			int valueOrDefault2 = alpha.GetValueOrDefault();
			valueOrDefault2 = Math.Clamp(valueOrDefault2, 0, 256);
			xElement.Add(new XElement("colorTransform", new XAttribute("type", "CXFORMWITHALPHA"), new XAttribute("alphaAddTerm", "0"), new XAttribute("alphaMultTerm", valueOrDefault2), new XAttribute("blueAddTerm", "0"), new XAttribute("blueMultTerm", "256"), new XAttribute("greenAddTerm", "0"), new XAttribute("greenMultTerm", "256"), new XAttribute("hasAddTerms", "false"), new XAttribute("hasMultTerms", "true"), new XAttribute("nbits", SignedBits(256L)), new XAttribute("redAddTerm", "0"), new XAttribute("redMultTerm", "256")));
		}
		return xElement;
		static string F(double v)
		{
			return v.ToString("0.0###", CultureInfo.InvariantCulture);
		}
	}

	internal static string PatchScript(string s, FxKillSignPart part, double stageW, double stageH, string? stamp = null)
	{
		s = RemoveFunction(s, "function MG_KILL_SIGN(");
		s = RemoveFunction(s, "function MG_KS_STAMP(");
		if (stamp != null && !StampRx.IsMatch(stamp))
		{
			throw new FxException("killSignScript");
		}
		string text = ((stamp == null) ? "" : ("function MG_KS_STAMP()\n   {\n      return \"" + stamp + "\";\n   }\n   "));
		double sizeStage = SizeOnStage(part.Size, stageH);
		string text2 = F(CenterX(part, stageW, stageH));
		double v;
		if (part.X.HasValue)
		{
			int? y = part.Y;
			if (y.HasValue)
			{
				int valueOrDefault = y.GetValueOrDefault();
				v = stageH / 2.0 + (double)valueOrDefault * stageH / 1080.0;
				goto IL_00cb;
			}
		}
		v = CenterY(part.Place, sizeStage, stageH);
		goto IL_00cb;
		IL_00cb:
		string text3 = F(v);
		string text4 = "function MG_KILL_SIGN(params)\n   {\n      var _mgH = this._HUD;\n      if(_mgH == undefined)\n      {\n         return undefined;\n      }\n      var _mgT = this.TIMELINE;\n      if(_mgT == undefined)\n      {\n         _mgT = this.CONTENT._parent;\n      }\n      var _mgP = {x:" + text2 + ",y:" + text3 + "};\n      _mgT.localToGlobal(_mgP);\n      var _mgQ = {x:" + text2 + " + 100,y:" + text3 + "};\n      _mgT.localToGlobal(_mgQ);\n      _mgH.MG_KS_SHOW(_mgP.x,_mgP.y,_mgQ.x - _mgP.x," + F(stageH) + ");\n   }\n   ";
		Match match = Regex.Match(s, "function SHOW_HITMARKER\\((\\w*)\\)");
		if (match.Success)
		{
			var (num, num2) = FnBody(s, match.Index);
			if (num < 0)
			{
				throw new FxException("killSignScript");
			}
			string text5 = ((match.Groups[1].Value.Length > 0) ? match.Groups[1].Value : "params");
			string text6 = s.Substring(num, num2 - num + 1);
			Match match2 = Regex.Match(text6, "this\\.MG_HIT_FX\\([^;\\r\\n]*\\);");
			string text7 = "";
			if (!s.Contains("function MG_HM_ORIG(", StringComparison.Ordinal))
			{
				bool flag = text6.Contains("this.MG_KILL_SIGN(", StringComparison.Ordinal);
				string text8 = (flag ? "{\n      if(params[0] == 1)\n      {\n         this.hitmarker.gotoAndPlay(\"playHitmarkerKill\");\n      }\n      else if(params[0] == 2)\n      {\n         this.hitmarker.gotoAndPlay(\"playHitmarkerShot\");\n      }\n   }" : Regex.Replace(text6, "[ \\t]*this\\.MG_HIT_FX\\([^;\\r\\n]*\\);[ \\t]*\\r?\\n?", ""));
				text7 = "function MG_HM_ORIG(" + (flag ? "params" : text5) + ")\n   " + text8 + "\n   ";
			}
			s = s.Substring(0, num) + DispatchBody(text5, match2.Success ? match2.Value : null, part.GameCross) + s.Substring(num2 + 1);
			s = s.Substring(0, match.Index) + text4 + text7 + text + s.Substring(match.Index);
			return s;
		}
		int num3 = s.LastIndexOf('}');
		if (num3 < 0 || !s.Contains("class ", StringComparison.Ordinal))
		{
			throw new FxException("killSignScript");
		}
		string text9 = "   " + text4 + "function MG_HM_ORIG(params)\n   {\n   }\n   " + text + "function SHOW_HITMARKER(params)\n   " + DispatchBody("params", null, part.GameCross) + "\n";
		return s.Substring(0, num3) + text9 + s.Substring(num3);
		static string F(double value)
		{
			return Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture);
		}
	}

	internal static string DispatchBody(string arg, string? keep, bool gameCross)
	{
		string text = "{\n" + ((keep != null) ? ("      " + keep + "\n") : "") + "      if(" + arg + "[0] == 1)\n      {\n         this.MG_KILL_SIGN(" + arg + ");\n      }\n";
		if (!gameCross)
		{
			return text + "      else\n      {\n         this.MG_HM_ORIG(" + arg + ");\n      }\n   }";
		}
		return text + "      this.MG_HM_ORIG(" + arg + ");\n   }";
	}

	internal static string StripScript(string s)
	{
		Match match = Regex.Match(s, "function SHOW_HITMARKER\\((\\w*)\\)");
		int num2;
		bool flag;
		string text2;
		string text3;
		if (match.Success)
		{
			int num;
			(num, num2) = FnBody(s, match.Index);
			if (num < 0)
			{
				throw new FxException("killSignScript");
			}
			string text = ((match.Groups[1].Value.Length > 0) ? match.Groups[1].Value : "params");
			flag = Regex.IsMatch(s.Substring(num, num2 - num + 1), "this\\.MG_HIT_FX\\(");
			Match match2 = Regex.Match(s, "function MG_HM_ORIG\\((\\w*)\\)");
			if (match2.Success)
			{
				var (num3, num4) = FnBody(s, match2.Index);
				if (num3 >= 0)
				{
					text2 = ((match2.Groups[1].Value.Length > 0) ? match2.Groups[1].Value : "params");
					text3 = s.Substring(num3, num4 - num3 + 1);
					goto IL_012b;
				}
			}
			text2 = text;
			text3 = "{\n      if(params[0] == 1)\n      {\n         this.hitmarker.gotoAndPlay(\"playHitmarkerKill\");\n      }\n      else if(params[0] == 2)\n      {\n         this.hitmarker.gotoAndPlay(\"playHitmarkerShot\");\n      }\n   }".Replace("params[0]", text + "[0]", StringComparison.Ordinal);
			goto IL_012b;
		}
		goto IL_018b;
		IL_012b:
		if (flag)
		{
			text3 = "{\n      this.MG_HIT_FX(" + text2 + ");" + text3.Substring(1);
		}
		s = s.Substring(0, match.Index) + "function SHOW_HITMARKER(" + text2 + ")\n   " + text3 + s.Substring(num2 + 1);
		goto IL_018b;
		IL_018b:
		s = RemoveFunction(s, "function MG_HM_ORIG(");
		s = RemoveFunction(s, "function MG_KILL_SIGN(");
		s = RemoveFunction(s, "function MG_KS_STAMP(");
		return s;
	}

	internal static string PatchHudScript(string s, double stageH, double fps, FxKillSignPart? part = null)
	{
		s = StripHudScript(s);
		int num = s.LastIndexOf('}');
		if (num < 0 || !s.Contains("class ", StringComparison.Ordinal))
		{
			throw new FxException("killSignScript");
		}
		if (double.IsNaN(fps) || fps <= 1.0)
		{
			fps = 30.0;
		}
		string text = "   function MG_KS_SHOW(gx, gy, gk, rh)\n   {\n      var _mgT = this.TIMELINE;\n      if(_mgT == undefined)\n      {\n         return undefined;\n      }\n      var _mgK = _mgT.mgKillSign;\n      if(_mgK == undefined)\n      {\n         _mgK = _mgT.attachMovie(\"mgKillSign\",\"mgKillSign\"," + 1048001 + ");\n      }\n      var _mgP = {x:gx,y:gy};\n      _mgT.globalToLocal(_mgP);\n      var _mgQ = {x:gx + gk,y:gy};\n      _mgT.globalToLocal(_mgQ);\n      var _mgS = (_mgQ.x - _mgP.x) * rh / " + F(stageH) + ";\n      if(isNaN(_mgS) || _mgS <= 0)\n      {\n         _mgS = 100;\n      }\n" + StreakLines(part) + "      _mgK._x = _mgP.x;\n      _mgK._y = _mgP.y;\n      _mgK._xscale = _mgS;\n      _mgK._yscale = _mgS;\n      _mgK.gotoAndStop(1);\n      _mgK.gotoAndStop(2);\n      _mgK._visible = true;\n      _mgK.mgAt = getTimer();\n      _mgK.onEnterFrame = function()\n      {\n         var _mgF = 2 + Math.floor((getTimer() - this.mgAt) * " + F(fps) + " / 1000);\n         if(_mgF >= 2 && _mgF < this._totalframes)\n         {\n            if(_mgF != this._currentframe)\n            {\n               this.gotoAndStop(_mgF);\n            }\n         }\n         else\n         {\n            this.gotoAndStop(1);\n            this._visible = false;\n            delete this.onEnterFrame;\n         }\n      };\n   }\n";
		return s.Substring(0, num) + text + s.Substring(num);
		static string F(double v)
		{
			return Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
		}
	}

	internal static string StreakLines(FxKillSignPart? part)
	{
		FxSignStreak fxSignStreak = part?.Streak;
		if (fxSignStreak == null || fxSignStreak.WindowMs <= 0 || !(fxSignStreak.Boost > 0.0))
		{
			return "";
		}
		return "      var _mgN = getTimer();\n      if(this.mgKsLast != undefined && _mgN - this.mgKsLast <= " + fxSignStreak.WindowMs.ToString(CultureInfo.InvariantCulture) + ")\n      {\n         this.mgKsRun = Math.min(this.mgKsRun + 1,3);\n      }\n      else\n      {\n         this.mgKsRun = 1;\n      }\n      this.mgKsLast = _mgN;\n      _mgS = _mgS * (1 + " + F(fxSignStreak.Boost) + " * (this.mgKsRun - 1));\n";
		static string F(double v)
		{
			return Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
		}
	}

	internal static string StripHudScript(string s)
	{
		return RemoveFunction(s, "function MG_KS_SHOW(");
	}

	private static string RemoveFunction(string s, string signature)
	{
		for (int i = 0; i < 4; i++)
		{
			int num = s.IndexOf(signature, StringComparison.Ordinal);
			if (num < 0)
			{
				return s;
			}
			int item = FnBody(s, num).End;
			if (item < 0)
			{
				return s;
			}
			int num2 = num;
			while (num2 > 0 && (s[num2 - 1] == ' ' || s[num2 - 1] == '\t'))
			{
				num2--;
			}
			int j;
			for (j = item + 1; j < s.Length && (s[j] == '\r' || s[j] == '\n'); j++)
			{
			}
			s = s.Substring(0, num2) + s.Substring(j);
		}
		return s;
	}

	private static (int Start, int End) FnBody(string s, int from)
	{
		int num = s.IndexOf('{', from);
		if (num < 0)
		{
			return (Start: -1, End: -1);
		}
		int num2 = 0;
		for (int i = num; i < s.Length; i++)
		{
			if (s[i] == '{')
			{
				num2++;
			}
			else if (s[i] == '}' && --num2 == 0)
			{
				return (Start: num, End: i);
			}
		}
		return (Start: -1, End: -1);
	}
}
