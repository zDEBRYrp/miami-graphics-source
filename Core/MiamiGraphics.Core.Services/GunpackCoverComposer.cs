using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ImageMagick;
using ImageMagick.Drawing;

namespace MiamiGraphics.Core.Services;

public static class GunpackCoverComposer
{
	public sealed record GunPreview(string BaseName, string Category, string PreviewPath);

	public sealed record Candidate(string BaseName, string Category, bool IsFlat);

	public const int Width = 1920;

	public const int Height = 1080;

	private static readonly (string[] Names, string Category)[] HeroSlots = new (string[], string)[3]
	{
		(new string[8] { "assaultshotgun", "assaultshotgun_mk2", "heavyshotgun", "pumpshotgun_mk2", "pumpshotgun", "bullpupshotgun", "combatshotgun", "autoshotgun" }, "shotgun"),
		(new string[14]
		{
			"specialcarbinemk2", "specialcarbine", "carbineriflemk2", "carbinerifle", "assaultriflemk2", "assaultrifle", "bullpupriflemk2", "bullpuprifle", "advancedrifle", "heavyrifleh",
			"heavyrifle", "militaryrifle", "compactrifle", "tacticalrifle"
		}, "assault"),
		(new string[5] { "combatmgmk2", "combatmg", "mg", "gusenberg", "minigun" }, "mg")
	};

	private static readonly HashSet<string> NotHero = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "sniper", "melee", "throwable", "pistol", "heavy" };

	private const double FlatThreshold = 18.0;

	private static string? _fontPath;

	private static double CategoryScale(string category)
	{
		return category?.ToLowerInvariant() switch
		{
			"pistol" => 0.58, 
			"smg" => 0.74, 
			"melee" => 0.5, 
			"throwable" => 0.42, 
			_ => 1.0, 
		};
	}

	public static string CoverTitle(string packName, string? variantName)
	{
		string text = (packName ?? "").Trim();
		string text2 = (variantName ?? "").Trim();
		if (text2.Length == 0)
		{
			return text;
		}
		if (text.Length == 0)
		{
			return text2;
		}
		if (!string.Equals(FirstWord(text), FirstWord(text2), StringComparison.OrdinalIgnoreCase))
		{
			return text + " " + text2;
		}
		return text2;
		static string FirstWord(string s)
		{
			int num = s.IndexOfAny(new char[3] { ' ', '-', '_' });
			return ((num < 0) ? s : s.Substring(0, num)).Trim();
		}
	}

	public static (List<Candidate> Heroes, List<Candidate> Others) SelectLayout(IReadOnlyList<Candidate> guns)
	{
		Dictionary<string, Candidate> dictionary = new Dictionary<string, Candidate>(StringComparer.OrdinalIgnoreCase);
		foreach (Candidate gun in guns)
		{
			if (!dictionary.ContainsKey(gun.BaseName))
			{
				dictionary[gun.BaseName] = gun;
			}
		}
		HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<Candidate> list = new List<Candidate>();
		(string[], string)[] heroSlots = HeroSlots;
		for (int i = 0; i < heroSlots.Length; i++)
		{
			(string[], string) tuple = heroSlots[i];
			string[] item = tuple.Item1;
			string category = tuple.Item2;
			Candidate candidate = null;
			string[] array = item;
			foreach (string text in array)
			{
				if (dictionary.TryGetValue(text, out var value) && !used.Contains(text) && !value.IsFlat)
				{
					candidate = value;
					break;
				}
			}
			if ((object)candidate == null)
			{
				candidate = guns.FirstOrDefault((Candidate c) => !used.Contains(c.BaseName) && !c.IsFlat && string.Equals(c.Category, category, StringComparison.OrdinalIgnoreCase));
			}
			list.Add(candidate);
			if ((object)candidate != null)
			{
				used.Add(candidate.BaseName);
			}
		}
		for (int num = 0; num < list.Count; num++)
		{
			if ((object)list[num] != null)
			{
				continue;
			}
			List<Candidate> list2 = guns.Where((Candidate c) => !used.Contains(c.BaseName) && !NotHero.Contains(c.Category)).ToList();
			if (list2.Count == 0)
			{
				list2 = guns.Where((Candidate c) => !used.Contains(c.BaseName) && !string.Equals(c.Category, "sniper", StringComparison.OrdinalIgnoreCase)).ToList();
			}
			if (list2.Count == 0)
			{
				list2 = guns.Where((Candidate c) => !used.Contains(c.BaseName)).ToList();
			}
			if (list2.Count != 0)
			{
				Candidate candidate2 = (list[num] = list2.OrderBy((Candidate c) => c.IsFlat).First());
				used.Add(candidate2.BaseName);
			}
		}
		List<Candidate> list3 = (from h in list
			where (object)h != null
			select (h)).ToList();
		List<Candidate> list4 = guns.Where((Candidate c) => !used.Contains(c.BaseName)).ToList();
		if (list4.Count <= 1)
		{
			list3.AddRange(list4);
			list4.Clear();
		}
		return (Heroes: list3, Others: list4);
	}

	public static bool TryBuild(IReadOnlyList<GunPreview> guns, string packName, string outWebpPath, List<string>? notes = null)
	{
		if (guns == null || guns.Count == 0)
		{
			return false;
		}
		List<(Candidate, MagickImage)> list = new List<(Candidate, MagickImage)>();
		try
		{
			foreach (GunPreview gun in guns)
			{
				if (!string.IsNullOrWhiteSpace(gun.PreviewPath) && File.Exists(gun.PreviewPath))
				{
					MagickImage magickImage;
					try
					{
						magickImage = new MagickImage(gun.PreviewPath);
						magickImage.Alpha(AlphaOption.Set);
						magickImage.ColorSpace = ColorSpace.sRGB;
						magickImage.Trim();
						magickImage.ResetPage();
					}
					catch (Exception ex)
					{
						notes?.Add("превью '" + gun.BaseName + "' не читается: " + ex.Message);
						continue;
					}
					if (magickImage.Width < 8 || magickImage.Height < 8)
					{
						magickImage.Dispose();
					}
					else
					{
						list.Add((new Candidate(gun.BaseName, gun.Category ?? "", Detail(magickImage) < 18.0), magickImage));
					}
				}
			}
			if (list.Count == 0)
			{
				return false;
			}
			Dictionary<string, MagickImage> byName = list.ToDictionary(((Candidate Cand, MagickImage Image) t) => t.Cand.BaseName, ((Candidate Cand, MagickImage Image) t) => t.Image, StringComparer.OrdinalIgnoreCase);
			(List<Candidate> Heroes, List<Candidate> Others) tuple = SelectLayout(list.Select(((Candidate Cand, MagickImage Image) t) => t.Cand).ToList());
			List<Candidate> item = tuple.Heroes;
			List<Candidate> item2 = tuple.Others;
			MagickColor tint = PackTint(item.Select((Candidate h) => byName[h.BaseName]).ToList());
			using MagickImage magickImage2 = BuildCanvas(packName, tint, notes);
			DrawRest(magickImage2, item2, byName, out var leftWidth);
			DrawHeroes(magickImage2, item, byName, tint, leftWidth);
			ApplyVignette(magickImage2);
			Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outWebpPath)));
			magickImage2.Alpha(AlphaOption.Off);
			magickImage2.Quality = 88u;
			magickImage2.Write(outWebpPath, MagickFormat.WebP);
			notes?.Add($"обложка: герои {string.Join(", ", item.Select((Candidate h) => h.BaseName))}; в сетке {item2.Count}");
			return File.Exists(outWebpPath);
		}
		finally
		{
			foreach (var item3 in list)
			{
				item3.Item2.Dispose();
			}
		}
	}

	private static MagickImage BuildCanvas(string packName, MagickColor tint, List<string>? notes)
	{
		MagickImage magickImage = new MagickImage(MagickColors.Black, 1920u, 1080u);
		using (MagickImage image = new MagickImage("gradient:#181822-#0e0e14", 1920u, 1080u))
		{
			magickImage.Composite(image, CompositeOperator.Over);
		}
		using (MagickImage mask = Mask((IDrawables<ushort> d) =>
		{
			d.Polygon(new PointD(864.0, -200.0), new PointD(2220.0, -200.0), new PointD(2220.0, 972.0));
		}, 160.0))
		{
			using MagickImage image2 = Tinted(MagickColors.White, mask, 0.1);
			magickImage.Composite(image2, CompositeOperator.Over);
		}
		using (MagickImage mask2 = Mask((IDrawables<ushort> d) =>
		{
			d.Ellipse(1411.2, 540.0, 604.8, 486.0, 0.0, 360.0);
		}, 260.0))
		{
			using MagickImage image3 = Tinted(tint, mask2, 0.18);
			magickImage.Composite(image3, CompositeOperator.Over);
		}
		using (MagickImage image4 = new MagickImage(MagickColors.Transparent, 1920u, 1080u))
		{
			IDrawables<ushort> drawables = new Drawables().FillColor(MagickColor.FromRgba(byte.MaxValue, byte.MaxValue, byte.MaxValue, 14));
			for (int num = 40; num < 1080; num += 48)
			{
				for (int num2 = 40; num2 < 1920; num2 += 48)
				{
					drawables.Point(num2, num);
				}
			}
			drawables.Draw(image4);
			magickImage.Composite(image4, CompositeOperator.Over);
		}
		DrawWatermark(magickImage, packName, notes);
		return magickImage;
	}

	private static void DrawWatermark(MagickImage canvas, string packName, List<string>? notes)
	{
		string text = (packName ?? "").Trim().ToUpperInvariant();
		if (text.Length == 0)
		{
			return;
		}
		string text2 = EnsureFont();
		if (text2 == null)
		{
			notes?.Add("водяной знак: шрифт Unbounded не распакован, пропущен");
			return;
		}
		canvas.Settings.Font = text2;
		double num = 300.0;
		double num2 = 0.0;
		while (num > 60.0)
		{
			canvas.Settings.FontPointsize = num;
			num2 = canvas.FontTypeMetrics(text)?.TextWidth ?? 0.0;
			if ((num2 > 0.0 && num2 <= 1720.0) || num2 <= 0.0)
			{
				break;
			}
			num -= 8.0;
		}
		if (num2 <= 0.0)
		{
			notes?.Add("водяной знак: метрики шрифта не читаются, пропущен");
			return;
		}
		double y = 540.0 - num * 0.62 + (canvas.FontTypeMetrics(text)?.Ascent ?? (num * 0.75));
		new Drawables().Font(text2).FontPointSize(num).FillColor(MagickColor.FromRgba(byte.MaxValue, byte.MaxValue, byte.MaxValue, 15))
			.Text(1850.0 - num2, y, text)
			.Draw(canvas);
	}

	private static void DrawRest(MagickImage canvas, List<Candidate> rest, Dictionary<string, MagickImage> byName, out int leftWidth)
	{
		leftWidth = ((rest.Count != 0) ? ((rest.Count <= 4) ? 520 : ((rest.Count <= 12) ? 700 : 860)) : 0);
		if (rest.Count == 0)
		{
			return;
		}
		int num = leftWidth - 56 - 24;
		int num2 = 952;
		int num3 = 1;
		int num4;
		int num6;
		int num5;
		while (true)
		{
			num4 = num / num3;
			num5 = (int)((double)num4 / 2.1);
			num6 = (int)Math.Ceiling((double)rest.Count / (double)num3);
			if (num6 * num5 <= num2 || num3 >= 5)
			{
				break;
			}
			num3++;
		}
		num5 = Math.Min(num5, num2 / num6);
		int num7 = 64 + (num2 - num6 * num5) / 2;
		for (int i = 0; i < rest.Count; i++)
		{
			MagickImage src = byName[rest[i].BaseName];
			double num8 = CategoryScale(rest[i].Category);
			using MagickImage magickImage = Fit(src, (int)((double)(num4 - 18) * num8), (int)((double)(num5 - 14) * num8));
			int num9 = i % num3;
			int num10 = i / num3;
			int x = 56 + num9 * num4 + (num4 - (int)magickImage.Width) / 2;
			int y = num7 + num10 * num5 + (num5 - (int)magickImage.Height) / 2;
			ShadowPaste(canvas, magickImage, x, y, 10.0, 8, 120);
		}
		using MagickImage image = new MagickImage(MagickColors.Transparent, 2u, 920u);
		Drawables drawables = new Drawables();
		for (int j = 0; j < 920; j++)
		{
			byte alpha = (byte)(46.0 * Math.Sin(Math.PI * (double)j / 920.0));
			drawables.FillColor(MagickColor.FromRgba(byte.MaxValue, byte.MaxValue, byte.MaxValue, alpha)).Point(0.0, j).Point(1.0, j);
		}
		drawables.Draw(image);
		canvas.Composite(image, leftWidth - 6, 80, CompositeOperator.Over);
	}

	private static void DrawHeroes(MagickImage canvas, List<Candidate> heroes, Dictionary<string, MagickImage> byName, MagickColor tint, int leftWidth)
	{
		if (heroes.Count == 0)
		{
			return;
		}
		int num = leftWidth + 60;
		int num2 = 1860 - num;
		int num3 = 1040 / heroes.Count;
		int[] array = new int[3] { 30, -30, 10 };
		for (int i = 0; i < heroes.Count; i++)
		{
			using MagickImage magickImage = Fit(byName[heroes[i].BaseName], num2 - 40, num3 - 90);
			int num4 = num + (num2 - (int)magickImage.Width) / 2 + array[i % array.Length];
			int num5 = 20 + i * num3 + (num3 - (int)magickImage.Height) / 2 - 10;
			FloorLight(canvas, num4 + (int)magickImage.Width / 2, num5 + (int)magickImage.Height + 26, (int)((double)magickImage.Width * 0.85), tint);
			ShadowPaste(canvas, magickImage, num4, num5, 24.0, 24, 190);
		}
	}

	private static void FloorLight(MagickImage canvas, int cx, int cy, int w, MagickColor tint)
	{
		using MagickImage mask = Mask((IDrawables<ushort> d) =>
		{
			d.Ellipse(cx, cy, (double)w / 2.0, 14.0, 0.0, 360.0);
		}, 26.0);
		using MagickImage image = Tinted(tint, mask, 60.0 / 255.0);
		canvas.Composite(image, CompositeOperator.Over);
	}

	private static void ApplyVignette(MagickImage canvas)
	{
		using MagickImage image = Mask((IDrawables<ushort> d) =>
		{
			d.RoundRectangle(70.0, 70.0, 1850.0, 1010.0, 200.0, 200.0);
		}, 140.0);
		using MagickImage magickImage = new MagickImage(MagickColor.FromRgba(6, 6, 10, byte.MaxValue), 1920u, 1080u);
		using MagickImage magickImage2 = (MagickImage)canvas.Clone();
		magickImage2.Composite(image, CompositeOperator.CopyAlpha);
		magickImage.Composite(magickImage2, CompositeOperator.Over);
		canvas.Composite(magickImage, CompositeOperator.Copy);
	}

	private static MagickImage Mask(Action<IDrawables<ushort>> shape, double sigma)
	{
		double num = Math.Clamp(sigma / 8.0, 1.0, 10.0);
		MagickImage magickImage = new MagickImage(MagickColors.Transparent, 1920u, 1080u);
		magickImage.Alpha(AlphaOption.Set);
		IDrawables<ushort> drawables = new Drawables().FillColor(MagickColors.White);
		shape(drawables);
		drawables.Draw(magickImage);
		if (num > 1.0)
		{
			uint width = (uint)(1920.0 / num);
			uint height = (uint)(1080.0 / num);
			magickImage.Resize(new MagickGeometry(width, height)
			{
				IgnoreAspectRatio = true
			});
			magickImage.Blur(0.0, sigma / num);
			magickImage.Resize(new MagickGeometry(1920u, 1080u)
			{
				IgnoreAspectRatio = true
			});
		}
		else
		{
			magickImage.Blur(0.0, sigma);
		}
		return magickImage;
	}

	private static MagickImage Tinted(MagickColor color, MagickImage mask, double alpha)
	{
		MagickImage magickImage = (MagickImage)mask.Clone();
		using (MagickImage image = new MagickImage(color, magickImage.Width, magickImage.Height))
		{
			magickImage.Composite(image, CompositeOperator.Atop);
		}
		magickImage.Evaluate(Channels.Alpha, EvaluateOperator.Multiply, alpha);
		return magickImage;
	}

	private static MagickImage Fit(MagickImage src, int maxW, int maxH)
	{
		MagickImage magickImage = (MagickImage)src.Clone();
		double num = Math.Min((double)maxW / (double)src.Width, (double)maxH / (double)src.Height);
		uint width = (uint)Math.Max(1, (int)((double)src.Width * num));
		uint height = (uint)Math.Max(1, (int)((double)src.Height * num));
		magickImage.FilterType = FilterType.Lanczos;
		magickImage.Resize(new MagickGeometry(width, height)
		{
			IgnoreAspectRatio = true
		});
		return magickImage;
	}

	private static void ShadowPaste(MagickImage canvas, MagickImage im, int x, int y, double sigma, int offsetY, byte alpha)
	{
		using (MagickImage magickImage = new MagickImage(MagickColors.Black, im.Width, im.Height))
		{
			magickImage.Composite(im, CompositeOperator.CopyAlpha);
			magickImage.Evaluate(Channels.Alpha, EvaluateOperator.Multiply, (double)(int)alpha / 255.0);
			uint width = Math.Max(8u, im.Width / 4);
			uint height = Math.Max(8u, im.Height / 4);
			magickImage.Resize(new MagickGeometry(width, height)
			{
				IgnoreAspectRatio = true
			});
			magickImage.Blur(0.0, sigma / 4.0);
			magickImage.Resize(new MagickGeometry(im.Width, im.Height)
			{
				IgnoreAspectRatio = true
			});
			canvas.Composite(magickImage, x, y + offsetY, CompositeOperator.Over);
		}
		canvas.Composite(im, x, y, CompositeOperator.Over);
	}

	private static double Detail(MagickImage src)
	{
		List<double> list = new List<double>();
		foreach (var item in Pixels(src))
		{
			var (num, num2, num3, _) = item;
			if (item.A > 32)
			{
				list.Add((double)(num + num2 + num3) / 3.0);
			}
		}
		if (list.Count < 100)
		{
			return 0.0;
		}
		double mean = list.Average();
		return Math.Sqrt(list.Sum((double v) => (v - mean) * (v - mean)) / (double)list.Count);
	}

	private static MagickColor PackTint(List<MagickImage> heroes)
	{
		MagickColor result = MagickColor.FromRgba(203, 119, 239, byte.MaxValue);
		List<double> list = new List<double>();
		List<double> list2 = new List<double>();
		List<double> list3 = new List<double>();
		foreach (MagickImage hero in heroes)
		{
			using MagickImage magickImage = (MagickImage)hero.Clone();
			magickImage.Resize(new MagickGeometry(256u, 128u)
			{
				IgnoreAspectRatio = true
			});
			foreach (var item in Pixels(magickImage))
			{
				var (num, num2, num3, _) = item;
				if (item.A > 128)
				{
					double num4 = (double)Math.Max(num, Math.Max(num2, num3)) / 255.0;
					double num5 = (double)Math.Min(num, Math.Min(num2, num3)) / 255.0;
					if (!(num4 <= 0.25) && !((num4 - num5) / num4 <= 0.35))
					{
						list.Add(num);
						list2.Add(num2);
						list3.Add(num3);
					}
				}
			}
		}
		if (list.Count < 400)
		{
			return result;
		}
		double r = Median(list) / 255.0;
		double g = Median(list2) / 255.0;
		double b = Median(list3) / 255.0;
		var (h, num6, _) = ToHsv(r, g, b);
		var (num7, num8, num9) = FromHsv(h, Math.Min(1.0, num6 * 1.1), 0.9);
		return MagickColor.FromRgba((byte)(num7 * 255.0), (byte)(num8 * 255.0), (byte)(num9 * 255.0), byte.MaxValue);
	}

	private static IEnumerable<(int R, int G, int B, int A)> Pixels(MagickImage img)
	{
		using IPixelCollection<ushort> pc = img.GetPixels();
		ushort[] values = pc.GetValues();
		if (values != null)
		{
			uint channels = img.ChannelCount;
			double scale = 1.0 / 257.0;
			for (int i = 0; i + channels <= values.Length; i += (int)channels)
			{
				int num = (int)((double)(int)values[i] * scale);
				int item = ((channels > 2) ? ((int)((double)(int)values[i + 1] * scale)) : num);
				int item2 = ((channels > 2) ? ((int)((double)(int)values[i + 2] * scale)) : num);
				yield return (R: num, G: item, B: item2, A: channels switch
				{
					2u => (int)((double)(int)values[i + 1] * scale), 
					4u => (int)((double)(int)values[i + 3] * scale), 
					_ => 255, 
				});
			}
		}
	}

	private static double Median(List<double> v)
	{
		List<double> list = v.OrderBy((double x) => x).ToList();
		if (list.Count % 2 != 1)
		{
			return (list[list.Count / 2 - 1] + list[list.Count / 2]) / 2.0;
		}
		return list[list.Count / 2];
	}

	private static (double H, double S, double V) ToHsv(double r, double g, double b)
	{
		double num = Math.Max(r, Math.Max(g, b));
		double num2 = Math.Min(r, Math.Min(g, b));
		double num3 = num - num2;
		double num4 = 0.0;
		if (num3 > 1E-06)
		{
			if (num == r)
			{
				num4 = (g - b) / num3 % 6.0;
			}
			else
			{
				num4 = ((num != g) ? ((r - g) / num3 + 4.0) : ((b - r) / num3 + 2.0));
			}
			num4 /= 6.0;
			if (num4 < 0.0)
			{
				num4++;
			}
		}
		return (H: num4, S: (num <= 0.0) ? 0.0 : (num3 / num), V: num);
	}

	private static (double R, double G, double B) FromHsv(double h, double s, double v)
	{
		double num = Math.Floor(h * 6.0);
		double num2 = h * 6.0 - num;
		double num3 = v * (1.0 - s);
		double num4 = v * (1.0 - num2 * s);
		double num5 = v * (1.0 - (1.0 - num2) * s);
		return ((int)num % 6) switch
		{
			0 => (R: v, G: num5, B: num3), 
			1 => (R: num4, G: v, B: num3), 
			2 => (R: num3, G: v, B: num5), 
			3 => (R: num3, G: num4, B: v), 
			4 => (R: num5, G: num3, B: v), 
			_ => (R: v, G: num3, B: num4), 
		};
	}

	private static string? EnsureFont()
	{
		if (_fontPath != null && File.Exists(_fontPath))
		{
			return _fontPath;
		}
		try
		{
			Assembly executingAssembly = Assembly.GetExecutingAssembly();
			string text = executingAssembly.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith("Unbounded-800.ttf", StringComparison.OrdinalIgnoreCase));
			if (text == null)
			{
				return null;
			}
			string text2 = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "fonts");
			Directory.CreateDirectory(text2);
			string text3 = Path.Combine(text2, "Unbounded-800.ttf");
			if (!File.Exists(text3) || new FileInfo(text3).Length == 0L)
			{
				using Stream stream = executingAssembly.GetManifestResourceStream(text);
				using FileStream destination = File.Create(text3);
				stream.CopyTo(destination);
			}
			return _fontPath = text3;
		}
		catch
		{
			return null;
		}
	}
}
