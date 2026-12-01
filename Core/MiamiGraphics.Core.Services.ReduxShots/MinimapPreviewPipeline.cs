using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Xml.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services.ReduxShots;

public static class MinimapPreviewPipeline
{
	public sealed record Inputs(string Gfx, string? Ytd, IReadOnlyList<string> FontLibs);

	public sealed class Output
	{
		public required string Main { get; init; }

		public required Dictionary<string, string> Variants { get; init; }

		public required List<string> Notes { get; init; }

		public bool NoDigits { get; init; }

		public bool RedStub { get; init; }
	}

	public sealed record HudShot(byte[] Png, MinimapPreviewRenderer.Rect Canvas, List<string> Notes);

	public const double DefaultCardWashMax = 20.0;

	public static Output Run(FfdecCli ff, string template, Inputs inp, string outDir, Action<string>? progress = null, double cardWashMax = 20.0, bool windowStd = true, double bigPad = 0.0)
	{
		Directory.CreateDirectory(outDir);
		List<string> notes = new List<string>();
		string text = Path.Combine(outDir, "minimap.gfx");
		File.Copy(inp.Gfx, text, overwrite: true);
		string text2 = Path.Combine(outDir, "minimap.xml");
		ff.Run("-swf2xml", text, text2);
		string text3 = File.ReadAllText(text2);
		HashSet<string> hashSet = MinimapPreviewRenderer.ImportsOf(XDocument.Parse(text3).Root.Element("tags"));
		string uri = Path.Combine(template, "fontlib_efigs.xml");
		string ttfDir = Path.Combine(template, "ttf_efigs");
		string text4 = null;
		foreach (string fontLib in inp.FontLibs)
		{
			string text5 = Path.Combine(outDir, Path.GetFileName(fontLib));
			File.Copy(fontLib, text5, overwrite: true);
			string text6 = Path.ChangeExtension(text5, ".xml");
			ff.Run("-swf2xml", text5, text6);
			Dictionary<string, string> dictionary = MinimapPreviewRenderer.ExportsOf(XDocument.Load(text6).Root.Element("tags"));
			if (hashSet.IsSubsetOf(dictionary.Keys))
			{
				string text7 = Path.Combine(outDir, "ttf");
				if (Directory.Exists(text7))
				{
					Directory.Delete(text7, recursive: true);
				}
				ff.Run("-format", "font:ttf", "-export", "font", text7, text5);
				text4 = text5;
				ttfDir = text7;
				uri = text6;
				break;
			}
		}
		Step("шрифты: " + string.Join(", ", hashSet.OrderBy((string x) => x, StringComparer.Ordinal)) + " -> " + ((text4 == null) ? "ванильные (шаблон)" : Path.GetFileName(text4)));
		string text8 = Path.Combine(outDir, "as");
		if (Directory.Exists(text8))
		{
			Directory.Delete(text8, recursive: true);
		}
		ff.Run("-selectclass", "com.rockstargames.gtav.minimap.MINIMAP", "-export", "script", text8, text);
		string text9 = Directory.EnumerateFiles(text8, "MINIMAP.as", SearchOption.AllDirectories).FirstOrDefault();
		string asText = ((text9 != null) ? File.ReadAllText(text9) : "");
		List<string> list = new List<string> { Path.Combine(template, "ytd") };
		if (inp.Ytd != null)
		{
			string text10 = Path.Combine(outDir, "ytd");
			if (Directory.Exists(text10))
			{
				Directory.Delete(text10, recursive: true);
			}
			Directory.CreateDirectory(text10);
			List<string> values = DumpYtd(File.ReadAllBytes(inp.Ytd), text10);
			list.Add(text10);
			Step("своя minimap.ytd: " + string.Join(", ", values));
		}
		MinimapPreviewRenderer.Source src = new MinimapPreviewRenderer.Source
		{
			GfxXml = text3,
			AsText = asText,
			FontLib = XDocument.Load(uri),
			TtfDir = ttfDir,
			TexDirs = list,
			RadarPng = Path.Combine(template, "radar_vex.png")
		};
		progress?.Invoke("рендер: основное");
		MinimapPreviewRenderer.Options options = new MinimapPreviewRenderer.Options
		{
			Hp = 75,
			Ar = 0,
			LoopAuto = true,
			AutoCanvas = true,
			WindowStd = windowStd
		};
		Stopwatch stopwatch = Stopwatch.StartNew();
		MinimapPreviewRenderer.Result stHp = MinimapPreviewRenderer.Render(ff, src, Path.Combine(outDir, "st_hp"), Path.Combine(outDir, "w_st_hp"), options);
		MinimapShotShadow.Variant("st_hp", inp, template, options, stHp, null, stopwatch.ElapsedMilliseconds);
		notes.AddRange(stHp.Notes);
		if (stHp.NoDigits || stHp.RedStub)
		{
			return new Output
			{
				Main = "",
				Variants = new Dictionary<string, string>(),
				Notes = notes,
				NoDigits = stHp.NoDigits,
				RedStub = stHp.RedStub
			};
		}
		MinimapPreviewRenderer.Rect canvas = stHp.Canvas;
		progress?.Invoke("рендер: броня и попадания");
		(string Name, MinimapPreviewRenderer.Options Opt)[] jobs = new (string, MinimapPreviewRenderer.Options)[3]
		{
			("st_armour", new MinimapPreviewRenderer.Options
			{
				Hp = 75,
				Ar = 74,
				LoopAuto = true,
				Canvas = canvas,
				WindowStd = windowStd
			}),
			("anim_hp", new MinimapPreviewRenderer.Options
			{
				Anim = true,
				Hp = 75,
				Ar = 0,
				Canvas = canvas,
				WindowStd = windowStd
			}),
			("anim_armour", new MinimapPreviewRenderer.Options
			{
				Anim = true,
				Hp = 75,
				Ar = 75,
				Canvas = canvas,
				WindowStd = windowStd
			})
		};
		MinimapPreviewRenderer.Result[] res = new MinimapPreviewRenderer.Result[jobs.Length];
		long[] ms = new long[jobs.Length];
		Parallel.For(0, jobs.Length, (int i) =>
		{
			Stopwatch stopwatch3 = Stopwatch.StartNew();
			res[i] = MinimapPreviewRenderer.Render(ff, src, Path.Combine(outDir, jobs[i].Name), Path.Combine(outDir, "w_" + jobs[i].Name), jobs[i].Opt);
			ms[i] = stopwatch3.ElapsedMilliseconds;
		});
		for (int num = 0; num < jobs.Length; num++)
		{
			MinimapShotShadow.Variant(jobs[num].Name, inp, template, jobs[num].Opt, res[num], null, ms[num]);
		}
		MinimapPreviewRenderer.Result result = res[0];
		MinimapPreviewRenderer.Result result2 = res[1];
		MinimapPreviewRenderer.Result result3 = res[2];
		MinimapPreviewRenderer.Result animAr = result3;
		MinimapPreviewRenderer.Result animHp = result2;
		MinimapPreviewRenderer.Result stAr = result;
		string text11 = Path.Combine(template, "radar_vex_big.png");
		MinimapPreviewRenderer.Result[] array = null;
		if (File.Exists(text11))
		{
			progress?.Invoke("рендер: двойной Z");
			MinimapPreviewRenderer.Source srcBig = new MinimapPreviewRenderer.Source
			{
				GfxXml = src.GfxXml,
				AsText = src.AsText,
				FontLib = src.FontLib,
				TtfDir = src.TtfDir,
				TexDirs = src.TexDirs,
				RadarPng = text11
			};
			MinimapPreviewRenderer.Options options2 = new MinimapPreviewRenderer.Options
			{
				Big = true,
				Hp = 75,
				Ar = 0,
				LoopAuto = true,
				AutoCanvas = true,
				WindowStd = windowStd,
				BigPad = bigPad
			};
			Stopwatch stopwatch2 = Stopwatch.StartNew();
			MinimapPreviewRenderer.Result result4 = MinimapPreviewRenderer.Render(ff, srcBig, Path.Combine(outDir, "big_st_hp"), Path.Combine(outDir, "w_big_st_hp"), options2);
			MinimapShotShadow.Variant("big_st_hp", inp, template, options2, result4, null, stopwatch2.ElapsedMilliseconds);
			MinimapPreviewRenderer.Rect canvas2 = result4.Canvas;
			(string Name, MinimapPreviewRenderer.Options Opt)[] bjobs = new (string, MinimapPreviewRenderer.Options)[3]
			{
				("big_st_armour", new MinimapPreviewRenderer.Options
				{
					Big = true,
					Hp = 75,
					Ar = 74,
					LoopAuto = true,
					Canvas = canvas2,
					WindowStd = windowStd,
					BigPad = bigPad
				}),
				("big_anim_hp", new MinimapPreviewRenderer.Options
				{
					Big = true,
					Anim = true,
					Hp = 75,
					Ar = 0,
					Canvas = canvas2,
					WindowStd = windowStd,
					BigPad = bigPad
				}),
				("big_anim_armour", new MinimapPreviewRenderer.Options
				{
					Big = true,
					Anim = true,
					Hp = 75,
					Ar = 75,
					Canvas = canvas2,
					WindowStd = windowStd,
					BigPad = bigPad
				})
			};
			MinimapPreviewRenderer.Result[] bres = new MinimapPreviewRenderer.Result[bjobs.Length];
			long[] bms = new long[bjobs.Length];
			Parallel.For(0, bjobs.Length, (int i) =>
			{
				Stopwatch stopwatch3 = Stopwatch.StartNew();
				bres[i] = MinimapPreviewRenderer.Render(ff, srcBig, Path.Combine(outDir, bjobs[i].Name), Path.Combine(outDir, "w_" + bjobs[i].Name), bjobs[i].Opt);
				bms[i] = stopwatch3.ElapsedMilliseconds;
			});
			for (int num2 = 0; num2 < bjobs.Length; num2++)
			{
				MinimapShotShadow.Variant(bjobs[num2].Name, inp, template, bjobs[num2].Opt, bres[num2], null, bms[num2]);
			}
			array = new MinimapPreviewRenderer.Result[4]
			{
				result4,
				bres[0],
				bres[1],
				bres[2]
			};
			if (result4.RedStub)
			{
				Step("двойной Z: красная заглушка - варианты не делаю");
				array = null;
			}
		}
		else
		{
			Step("двойной Z: в шаблоне нет radar_vex_big.png - варианты не делаю");
		}
		progress?.Invoke("карточки и видео");
		string cards = Path.Combine(outDir, "cards");
		if (Directory.Exists(cards))
		{
			Directory.Delete(cards, recursive: true);
		}
		Directory.CreateDirectory(cards);
		MinimapCard card = new MinimapCard(Path.Combine(template, "backdrop_vex.png"));
		List<Action> list2 = new List<Action>
		{
			() =>
			{
				card.Video(animHp.Out, animHp.Frames, animHp.Fps, C("minimap_hit.mp4"));
			},
			() =>
			{
				card.Video(animAr.Out, animAr.Frames, animAr.Fps, C("minimap_armour_hit.mp4"));
			}
		};
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>
		{
			["hit"] = C("minimap_hit.mp4"),
			["armour_hit"] = C("minimap_armour_hit.mp4")
		};
		if (stHp.Multi)
		{
			list2.Add(() =>
			{
				card.Still(Path.Combine(stHp.Out, "f0000.png"), C("minimap.webp"));
			});
			list2.Add(() =>
			{
				card.Video(stHp.Out, stHp.Frames, stHp.Fps, C("minimap_base.mp4"));
			});
			dictionary2["base"] = C("minimap_base.mp4");
		}
		else
		{
			list2.Add(() =>
			{
				card.Still(stHp.Out, C("minimap.webp"));
			});
		}
		if (stAr.Multi)
		{
			list2.Add(() =>
			{
				card.Video(stAr.Out, stAr.Frames, stAr.Fps, C("minimap_armour.mp4"));
			});
			dictionary2["armour"] = C("minimap_armour.mp4");
		}
		else
		{
			list2.Add(() =>
			{
				card.Still(stAr.Out, C("minimap_armour.webp"));
			});
			dictionary2["armour"] = C("minimap_armour.webp");
		}
		if (animAr.Events.Count > 0)
		{
			List<MinimapPreviewRenderer.HitFx> list3 = ((animAr.Hits.Ar.Count > 0) ? animAr.Hits.Ar : animAr.Hits.Hp);
			double num3 = ((list3.Count > 0) ? list3.Max((MinimapPreviewRenderer.HitFx x) => x.Delay) : 0.2);
			int value = Math.Min(animAr.Frames - 1, (int)Math.Round((animAr.Events[0].T + num3 / 2.0) * animAr.Fps));
			string peakPng = Path.Combine(animAr.Out, $"f{value:0000}.png");
			MinimapPreviewRenderer.Rect radar = stHp.Radar;
			double wash = MapWash(radar: new MinimapPreviewRenderer.Rect(Math.Round(radar.X0, 1), Math.Round(radar.Y0, 1), Math.Round(radar.X1, 1), Math.Round(radar.Y1, 1)), framePng: peakPng, restPng: Path.Combine(animAr.Out, "f0000.png"), canvas: canvas);
			double num4 = ((animAr.Hits.Ar.Count > 0) ? animAr.Hits.Ar.Max((MinimapPreviewRenderer.HitFx x) => x.Alpha) : 0.75);
			notes.Add("обложка: центр карты на пике хит-маркера светлее на " + wash.ToString("F0", CultureInfo.InvariantCulture));
			double? softAlpha = ((cardWashMax > 0.0 && wash > cardWashMax && animAr.Hits.Ar.Count > 0) ? new double?(Math.Round(num4 * cardWashMax / wash, 3)) : ((double?)null));
			list2.Add(() =>
			{
				string mmPng = peakPng;
				if (softAlpha.HasValue)
				{
					double valueOrDefault = softAlpha.GetValueOrDefault();
					try
					{
						mmPng = MinimapPreviewRenderer.Render(ff, src, Path.Combine(outDir, "card_soft.png"), Path.Combine(outDir, "w_card_soft"), new MinimapPreviewRenderer.Options
						{
							Hp = 75,
							Ar = 60,
							HitAlpha = valueOrDefault,
							Canvas = canvas,
							WindowStd = windowStd
						}).Out;
						lock (notes)
						{
							notes.Add($"обложка: хит-маркер заливает карту (+{wash.ToString("F0", CultureInfo.InvariantCulture)} к яркости центра) - кадр на затухании, альфа {valueOrDefault.ToString(CultureInfo.InvariantCulture)}");
						}
					}
					catch (Exception ex)
					{
						lock (notes)
						{
							notes.Add("обложка: кадр на затухании не отрисовался, беру кадр пика - " + ex.Message);
						}
					}
				}
				card.Still(mmPng, C("minimap_card.webp"));
			});
			dictionary2["card"] = C("minimap_card.webp");
		}
		if (array != null)
		{
			MinimapPreviewRenderer.Result[] array2 = new MinimapPreviewRenderer.Result[4] { stHp, stAr, animHp, animAr };
			string[] array3 = new string[4] { "big", "big_armour", "big_hit", "big_armour_hit" };
			for (int num5 = 0; num5 < array3.Length; num5++)
			{
				result3 = array2[num5];
				result2 = array[num5];
				string text12 = array3[num5];
				string key = text12;
				MinimapPreviewRenderer.Result b = result2;
				MinimapPreviewRenderer.Result s = result3;
				dictionary2[key] = C("minimap_" + key + ((s.Multi || b.Multi) ? ".mp4" : ".webp"));
				list2.Add(() =>
				{
					card.Pair(s, b, C("minimap_" + key));
				});
			}
		}
		Parallel.Invoke(new ParallelOptions
		{
			MaxDegreeOfParallelism = 3
		}, list2.ToArray());
		return new Output
		{
			Main = C("minimap.webp"),
			Variants = dictionary2,
			Notes = notes
		};
		string C(string f)
		{
			return Path.Combine(cards, f);
		}
		void Step(string text13)
		{
			notes.Add(text13);
			progress?.Invoke(text13);
		}
	}

	public static double MapWash(string framePng, string restPng, MinimapPreviewRenderer.Rect radar, MinimapPreviewRenderer.Rect canvas, double z = 6.0)
	{
		double x = radar.X0;
		double y = radar.Y0;
		double x2 = radar.X1;
		double y2 = radar.Y1;
		double num = x + 0.15 * (x2 - x);
		double num2 = x2 - 0.15 * (x2 - x);
		double num3 = y + 0.3 * (y2 - y);
		double num4 = y2 - 0.1 * (y2 - y);
		int num5 = (int)Math.Round((num - canvas.X0) * z);
		int num6 = (int)Math.Round((num3 - canvas.Y0) * z);
		int num7 = (int)Math.Round((num2 - canvas.X0) * z);
		int num8 = (int)Math.Round((num4 - canvas.Y0) * z);
		int num9 = num7 - num5;
		int num10 = num8 - num6;
		if (num9 <= 0 || num10 <= 0)
		{
			return 0.0;
		}
		byte[] px = ShotImage.Load(framePng).Crop(num5, num6, num9, num10).Px;
		byte[] px2 = ShotImage.Load(restPng).Crop(num5, num6, num9, num10).Px;
		double num11 = 0.0;
		for (int i = 0; i < px.Length; i += 4)
		{
			num11 += (double)(int)px[i] * 0.299 + (double)(int)px[i + 1] * 0.587 + (double)(int)px[i + 2] * 0.114 - ((double)(int)px2[i] * 0.299 + (double)(int)px2[i + 1] * 0.587 + (double)(int)px2[i + 2] * 0.114);
		}
		return num11 / ((double)num9 * (double)num10);
	}

	public static Inputs? ResolveInputs(string workDir, string scratch)
	{
		ComponentFiles componentFiles = ComponentFiles.Open(workDir, "minimap", "minimap.gfx", scratch);
		if (componentFiles == null)
		{
			return null;
		}
		string ytd = componentFiles.Find("minimap.ytd", "x64/patch/data/cdimages/scaleform_minimap.rpf/minimap.ytd");
		List<string> list = new List<string>();
		(string, string)[] array = new (string, string)[2]
		{
			("font_lib_efigs_pc.gfx", "x64/data/cdimages/scaleform_platform_pc.rpf/font_lib_efigs_pc.gfx"),
			("font_lib_efigs.gfx", "x64/data/cdimages/scaleform_generic.rpf/font_lib_efigs.gfx")
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, string) tuple = array[i];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			string text = componentFiles.Find(item, item2);
			if (text != null)
			{
				list.Add(text);
			}
		}
		return new Inputs(componentFiles.Main, ytd, list);
	}

	public static HudShot RenderHud(FfdecCli ff, byte[] gfx, byte[]? ytd, byte[]? fontLib, string? fontCache, string work, int hp, int ar, double zoom = 6.0)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		HudShot hudShot = null;
		string mgError = null;
		try
		{
			List<string> notes = new List<string>();
			MinimapPreviewRenderer.Source src = HudSource(ff, gfx, ytd, fontLib, fontCache, work, notes);
			hudShot = HudFrame(ff, src, work, "hud", big: false, hp, ar, zoom, notes);
			return hudShot;
		}
		catch (Exception ex)
		{
			mgError = ex.Message;
			throw;
		}
		finally
		{
			MinimapShotShadow.Hud(gfx, ytd, fontLib, hp, ar, zoom, big: false, hudShot, mgError, stopwatch.ElapsedMilliseconds);
		}
	}

	public static (HudShot Small, HudShot? Big) RenderHudPair(FfdecCli ff, byte[] gfx, byte[]? ytd, byte[]? fontLib, string? fontCache, string work, int hp, int ar, double zoom = 6.0)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		List<string> list = new List<string>();
		MinimapPreviewRenderer.Source src = HudSource(ff, gfx, ytd, fontLib, fontCache, work, list);
		HudShot hudShot = HudFrame(ff, src, work, "hud", big: false, hp, ar, zoom, new List<string>(list));
		long elapsedMilliseconds = stopwatch.ElapsedMilliseconds;
		MinimapShotShadow.Hud(gfx, ytd, fontLib, hp, ar, zoom, big: false, hudShot with
		{
			Notes = new List<string>(hudShot.Notes)
		}, null, elapsedMilliseconds);
		HudShot hudShot2 = null;
		string mgError = null;
		stopwatch.Restart();
		try
		{
			hudShot2 = HudFrame(ff, src, work, "hud_big", big: true, hp, ar, zoom, new List<string>(list));
		}
		catch (Exception ex)
		{
			hudShot.Notes.Add("большая карта: " + ex.Message);
			mgError = ex.Message;
		}
		MinimapShotShadow.Hud(gfx, ytd, fontLib, hp, ar, zoom, big: true, hudShot2, mgError, stopwatch.ElapsedMilliseconds);
		return (Small: hudShot, Big: hudShot2);
	}

	public static HudShot? TryRenderHudCore(byte[] gfx, byte[]? ytd, byte[]? fontLib, int hp, int ar, double zoom = 6.0)
	{
		return MinimapShotShadow.TryHudPrimary(gfx, ytd, fontLib, hp, ar, zoom, big: false);
	}

	public static (HudShot Small, HudShot? Big)? TryRenderHudPairCore(byte[] gfx, byte[]? ytd, byte[]? fontLib, int hp, int ar, double zoom = 6.0)
	{
		HudShot hudShot = MinimapShotShadow.TryHudPrimary(gfx, ytd, fontLib, hp, ar, zoom, big: false);
		if ((object)hudShot == null)
		{
			return null;
		}
		HudShot hudShot2 = MinimapShotShadow.TryHudPrimary(gfx, ytd, fontLib, hp, ar, zoom, big: true);
		if ((object)hudShot2 == null)
		{
			return null;
		}
		return (hudShot, hudShot2);
	}

	private static HudShot HudFrame(FfdecCli ff, MinimapPreviewRenderer.Source src, string work, string name, bool big, int hp, int ar, double zoom, List<string> notes)
	{
		MinimapPreviewRenderer.Result result = MinimapPreviewRenderer.Render(ff, src, Path.Combine(work, name + ".png"), Path.Combine(work, "w_" + name), new MinimapPreviewRenderer.Options
		{
			Hp = hp,
			Ar = ar,
			Zoom = zoom,
			ArrowScale = 0.0,
			Big = big,
			Canvas = new MinimapPreviewRenderer.Rect(0.0, 0.0, 191.0, 136.0)
		});
		notes.AddRange(result.Notes);
		return new HudShot(File.ReadAllBytes(result.Multi ? Path.Combine(result.Out, "f0000.png") : result.Out), result.Canvas, notes);
	}

	private static MinimapPreviewRenderer.Source HudSource(FfdecCli ff, byte[] gfx, byte[]? ytd, byte[]? fontLib, string? fontCache, string work, List<string> notes)
	{
		Directory.CreateDirectory(work);
		string text = Path.Combine(work, "minimap.gfx");
		File.WriteAllBytes(text, gfx);
		string text2 = Path.Combine(work, "minimap.xml");
		ff.Run("-swf2xml", text, text2);
		string text3 = File.ReadAllText(text2);
		HashSet<string> hashSet = MinimapPreviewRenderer.ImportsOf(XDocument.Parse(text3).Root.Element("tags"));
		XDocument fontLib2 = new XDocument(new XElement("swf", new XElement("tags")));
		string ttfDir = null;
		if (fontLib != null && hashSet.Count > 0)
		{
			try
			{
				string text4 = Convert.ToHexString(SHA1.HashData(fontLib)).Substring(0, 16);
				string text5 = Path.Combine(fontCache ?? work, "fontlib_" + text4);
				if (!File.Exists(Path.Combine(text5, ".ok")))
				{
					string text6 = text5 + ".tmp";
					if (Directory.Exists(text6))
					{
						Directory.Delete(text6, recursive: true);
					}
					Directory.CreateDirectory(text6);
					string text7 = Path.Combine(text6, "fontlib.gfx");
					File.WriteAllBytes(text7, fontLib);
					ff.Run("-swf2xml", text7, Path.Combine(text6, "fontlib.xml"));
					ff.Run("-format", "font:ttf", "-export", "font", Path.Combine(text6, "ttf"), text7);
					File.Delete(text7);
					File.WriteAllText(Path.Combine(text6, ".ok"), "");
					if (Directory.Exists(text5))
					{
						Directory.Delete(text5, recursive: true);
					}
					Directory.Move(text6, text5);
				}
				XDocument xDocument = XDocument.Load(Path.Combine(text5, "fontlib.xml"));
				Dictionary<string, string> ex = MinimapPreviewRenderer.ExportsOf(xDocument.Root.Element("tags"));
				if (hashSet.IsSubsetOf(ex.Keys))
				{
					ttfDir = Path.Combine(text5, "ttf");
					fontLib2 = xDocument;
				}
				else
				{
					notes.Add("шрифты: в библиотеке игры нет " + string.Join(", ", hashSet.Where((string n) => !ex.ContainsKey(n))));
				}
			}
			catch (Exception ex2)
			{
				notes.Add("шрифты: " + ex2.Message);
			}
		}
		string text8 = Path.Combine(work, "as");
		ff.Run("-selectclass", "com.rockstargames.gtav.minimap.MINIMAP", "-export", "script", text8, text);
		string text9 = (Directory.Exists(text8) ? Directory.EnumerateFiles(text8, "MINIMAP.as", SearchOption.AllDirectories).FirstOrDefault() : null);
		string asText = ((text9 != null) ? File.ReadAllText(text9) : "");
		List<string> list = new List<string>();
		if (ytd != null)
		{
			try
			{
				string text10 = Path.Combine(work, "ytd");
				Directory.CreateDirectory(text10);
				DumpYtd(ytd, text10);
				list.Add(text10);
			}
			catch (Exception ex3)
			{
				notes.Add("minimap.ytd: " + ex3.Message);
			}
		}
		return new MinimapPreviewRenderer.Source
		{
			GfxXml = text3,
			AsText = asText,
			FontLib = fontLib2,
			TtfDir = ttfDir,
			TexDirs = list,
			RadarPng = null
		};
	}

	public static List<string> DumpYtd(byte[] ytdBytes, string dir)
	{
		byte[] data = ytdBytes;
		RpfResourceFileEntry entry = RpfFile.CreateResourceFileEntry(ref data, 0u);
		try
		{
			data = ResourceBuilder.Decompress(data);
		}
		catch (InvalidDataException)
		{
		}
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(data, entry);
		List<string> list = new List<string>();
		Texture[] array = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
		foreach (Texture texture in array)
		{
			byte[] array2 = YdrToGltfConverter.DecodeTexturePng(texture);
			if (array2 != null && !string.IsNullOrWhiteSpace(texture.Name))
			{
				string text = texture.Name.ToLowerInvariant();
				File.WriteAllBytes(Path.Combine(dir, text + ".png"), array2);
				list.Add(text);
			}
		}
		return list;
	}
}
