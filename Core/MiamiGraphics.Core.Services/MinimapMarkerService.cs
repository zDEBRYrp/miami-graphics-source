using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.Flags;
using MiamiGraphics.Core.Services.ReduxShots;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public static class MinimapMarkerService
{
	internal readonly record struct Affine(double A, double B, double C, double D, double Tx, double Ty)
	{
		public static Affine Identity => new Affine(1.0, 0.0, 0.0, 1.0, 0.0, 0.0);

		public bool IsIdentity
		{
			get
			{
				if (Math.Abs(A - 1.0) < 1E-09 && Math.Abs(D - 1.0) < 1E-09 && Math.Abs(B) < 1E-09 && Math.Abs(C) < 1E-09 && Math.Abs(Tx) < 0.5)
				{
					return Math.Abs(Ty) < 0.5;
				}
				return false;
			}
		}

		public static Affine Scale(double k)
		{
			return new Affine(k, 0.0, 0.0, k, 0.0, 0.0);
		}

		public static Affine Translate(double x, double y)
		{
			return new Affine(1.0, 0.0, 0.0, 1.0, x, y);
		}

		public Affine Then(Affine m)
		{
			return new Affine(A * m.A + C * m.B, B * m.A + D * m.B, A * m.C + C * m.D, B * m.C + D * m.D, A * m.Tx + C * m.Ty + Tx, B * m.Tx + D * m.Ty + Ty);
		}
	}

	internal sealed record CxOperation(int[] Mult, int[] Add);

	internal sealed class Place
	{
		public int Code;

		public int F1;

		public int F2;

		public int Depth;

		public int CharId = -1;

		public byte[]? ClassName;

		public Affine? M;

		public int[]? CxMult;

		public int[]? CxAdd;

		public int? Ratio;

		public int? ClipDepth;

		public byte[]? Name;

		public byte[] Tail = Array.Empty<byte>();

		public int CharOffset = -1;

		public bool Move => (F1 & 1) != 0;

		public bool HasChar => (F1 & 2) != 0;

		public bool HasFilters
		{
			get
			{
				if (Code == 70)
				{
					return (F2 & 1) != 0;
				}
				return false;
			}
		}
	}

	private static readonly Dictionary<char, string[]> Glyphs = new Dictionary<char, string[]>
	{
		['0'] = new string[7] { "01110", "10001", "10011", "10101", "11001", "10001", "01110" },
		['1'] = new string[7] { "00100", "01100", "00100", "00100", "00100", "00100", "01110" },
		['2'] = new string[7] { "01110", "10001", "00001", "00010", "00100", "01000", "11111" },
		['C'] = new string[7] { "01110", "10001", "10000", "10000", "10000", "10001", "01110" },
		['S'] = new string[7] { "01111", "10000", "10000", "01110", "00001", "00001", "11110" },
		['F'] = new string[7] { "11111", "10000", "10000", "11110", "10000", "10000", "10000" },
		['M'] = new string[7] { "10001", "11011", "10101", "10101", "10001", "10001", "10001" },
		['A'] = new string[7] { "01110", "10001", "10001", "11111", "10001", "10001", "10001" }
	};

	private static readonly string[] PreviewExports = new string[7] { "radar_centre", "radar_centre_stroke", "radar_level", "radar_higher", "radar_lower", "radar_pointer", "radar_north" };

	public static readonly string[] ArrowExports = new string[2] { "radar_centre", "radar_centre_stroke" };

	public static readonly string[] GroupExports = new string[3] { "radar_level", "radar_higher", "radar_lower" };

	public const string PointerExport = "radar_pointer";

	public const string NorthExport = "radar_north";

	public const string VanillaPresetId = "mmk_vanilla";

	public const int OutlineDirs = 16;

	public const int OutlineInnerDirs = 8;

	public const double OutlineInnerFrom = 1.2;

	public const int ArrowGlowLayers = 4;

	public const int ArrowGlowDirs = 16;

	public const int GroupGlowLayers = 6;

	public const double GroupGlowRadius = 6.5;

	public static string PresetCacheDir => AppDataRoot.Dir("minimap_markers", "presets");

	public static Func<string, byte[]?> PresetSource { get; set; } = DefaultPresetSource;

	private static byte[] ApplyDiagnostic(byte[] gfx, List<string> notes)
	{
		byte[] d = gfx;
		(int, int, int) disk = (255, 255, 255);
		d = Step(d, notes, "проверка: radar_centre", (byte[] x) => Blip(x, "radar_centre", LabelImage('C', (R: 255, G: 140, B: 0), band: false)));
		d = Step(d, notes, "проверка: radar_centre_stroke", (byte[] x) => Blip(x, "radar_centre_stroke", LabelImage('S', (R: 0, G: 200, B: 255), band: false)));
		(string, char)[] array = new (string, char)[3]
		{
			("radar_level", '1'),
			("radar_higher", '0'),
			("radar_lower", '2')
		};
		for (int num = 0; num < array.Length; num++)
		{
			(string, char) tuple = array[num];
			string e = tuple.Item1;
			char item = tuple.Item2;
			(int W, int H, byte[] Rgba) img = LabelImage(item, disk, band: true);
			d = Step(d, notes, "проверка: " + e, (byte[] x) => (!HasExport(x, e)) ? x : ReplaceChildArt(x, e, img.W, img.H, img.Rgba, 1.25, dropOthers: true));
		}
		d = Step(d, notes, "проверка: radar_pointer", (byte[] x) => Blip(x, "radar_pointer", Solid(40, 32, (R: 255, G: 0, B: 255))));
		d = Step(d, notes, "проверка: radar_friend", (byte[] x) => Blip(x, "radar_friend", LabelImage('F', (R: 120, G: 255, B: 120), band: false)));
		d = Step(d, notes, "проверка: radar_mp_friend", (byte[] x) => Blip(x, "radar_mp_friend", LabelImage('M', (R: 255, G: 120, B: 255), band: false)));
		d = Step(d, notes, "проверка: radar_ai", (byte[] x) => Blip(x, "radar_ai", LabelImage('A', (R: 255, G: 255, B: 120), band: false)));
		d = Step(d, notes, "проверка: radar_mp_crew", (byte[] x) => Blip(x, "radar_mp_crew", Solid(32, 64, (R: 0, G: 220, B: 255))));
		return Step(d, notes, "проверка: radar_mp_friendlies", (byte[] x) => Blip(x, "radar_mp_friendlies", Solid(32, 64, (R: 255, G: 220, B: 0))));
		static byte[] Blip(byte[] x, string export, (int W, int H, byte[] Rgba) tuple2)
		{
			if (!HasExport(x, export))
			{
				return x;
			}
			string error;
			int replaced;
			return MinimapBlipArtService.ReplaceBlipArt(x, new string[1] { export }, tuple2.W, tuple2.H, tuple2.Rgba, out error, out replaced) ?? throw new InvalidOperationException(error ?? export);
		}
	}

	internal static (int W, int H, byte[] Rgba) LabelImage(char ch, (int R, int G, int B) disk, bool band)
	{
		byte[] px = new byte[16384];
		for (int i = 0; i < 64; i++)
		{
			for (int j = 0; j < 64; j++)
			{
				double num = Math.Sqrt(((double)j - 31.5) * ((double)j - 31.5) + ((double)i - 31.5) * ((double)i - 31.5));
				if (num <= 31.0)
				{
					Set(j, i, disk.R, disk.G, disk.B);
				}
				if (num > 28.0 && num <= 31.0)
				{
					Set(j, i, 0, 0, 0);
				}
			}
		}
		if (Glyphs.TryGetValue(ch, out string[] value))
		{
			int num2 = 20;
			int num3 = (band ? 8 : 14);
			for (int k = 0; k < 7; k++)
			{
				for (int l = 0; l < 5; l++)
				{
					if (value[k][l] != '1')
					{
						continue;
					}
					for (int m = 0; m < 5; m++)
					{
						for (int n = 0; n < 5; n++)
						{
							Set(num2 + l * 5 + n, num3 + k * 5 + m, 0, 0, 0);
						}
					}
				}
			}
		}
		if (band)
		{
			for (int num4 = 46; num4 < 56; num4++)
			{
				for (int num5 = 10; num5 < 54; num5++)
				{
					if (num5 < 32)
					{
						Set(num5, num4, 128, 128, 128);
					}
					else
					{
						Set(num5, num4, 255, 0, 0);
					}
				}
			}
		}
		return (W: 64, H: 64, Rgba: px);
		void Set(int x, int y, int r, int g, int b)
		{
			if (x >= 0 && y >= 0 && x < 64 && y < 64)
			{
				int num6 = (y * 64 + x) * 4;
				px[num6] = (byte)r;
				px[num6 + 1] = (byte)g;
				px[num6 + 2] = (byte)b;
				px[num6 + 3] = byte.MaxValue;
			}
		}
	}

	private static (int W, int H, byte[] Rgba) Solid(int w, int h, (int R, int G, int B) c)
	{
		byte[] array = new byte[w * h * 4];
		for (int i = 0; i < w * h; i++)
		{
			array[i * 4] = (byte)c.R;
			array[i * 4 + 1] = (byte)c.G;
			array[i * 4 + 2] = (byte)c.B;
			array[i * 4 + 3] = byte.MaxValue;
		}
		return (W: w, H: h, Rgba: array);
	}

	public static MinimapMarkers? ArtOnly(MinimapMarkers? m)
	{
		MinimapMarkers minimapMarkers = Normalize(m);
		if ((object)minimapMarkers == null)
		{
			return null;
		}
		PlayerArrowSettings arrow = (((object)minimapMarkers.Arrow == null) ? null : minimapMarkers.Arrow with
		{
			Fx = null
		});
		GroupMarkerSettings groupMarkerSettings = (((object)minimapMarkers.Group == null) ? null : minimapMarkers.Group with
		{
			Fx = null,
			HeadingSize = 1.0
		});
		return Normalize(new MinimapMarkers(1, arrow, groupMarkerSettings, minimapMarkers.Diagnostic));
	}

	public static MarkerArtSet RenderArt(byte[] gfx, FfdecCli ff, string workDir, double zoom = 8.0)
	{
		Directory.CreateDirectory(workDir);
		byte[] d = ExtractBundle(gfx, PreviewExports) ?? throw new InvalidOperationException(Loc.T("error.minimap.noArrowSymbols"));
		List<MgSwf.Tag> list = MgSwf.WalkTop(d, out var _);
		int num = MaxId(d, list) + 1;
		int num2 = num++;
		Dictionary<string, int> wrappers;
		string outDir;
		using (MemoryStream memoryStream = new MemoryStream())
		{
			memoryStream.Write(MinimapBarShadowService.BuildSolidRectShape3(num2, (X0: -480, Y0: -480, X1: -460, Y1: -460), byte.MaxValue, 0, byte.MaxValue, byte.MaxValue));
			wrappers = new Dictionary<string, int>();
			string[] previewExports = PreviewExports;
			foreach (string text in previewExports)
			{
				int? num3 = MgSwf.ExportId(d, list, text);
				if (num3.HasValue)
				{
					int num4 = num++;
					wrappers[text] = num4;
					using MemoryStream memoryStream2 = new MemoryStream();
					memoryStream2.Write(PlaceNew(1, num2));
					memoryStream2.Write(PlaceNew(2, num3.Value));
					memoryStream2.Write(new byte[4] { 64, 0, 0, 0 });
					memoryStream.Write(SpriteTag(num4, 1, memoryStream2.ToArray()));
				}
			}
			MgSwf.Tag tag = list.First((MgSwf.Tag t) => t.Code == 56);
			byte[] bytes = Splice(d, new List<(int, int, byte[])> { (tag.Start, tag.Start, memoryStream.ToArray()) });
			string text2 = Path.Combine(workDir, "markers.gfx");
			File.WriteAllBytes(text2, bytes);
			outDir = Path.Combine(workDir, "spr");
			if (Directory.Exists(outDir))
			{
				Directory.Delete(outDir, recursive: true);
			}
			ff.Run("-format", "sprite:png", "-zoom", zoom.ToString("R", CultureInfo.InvariantCulture), "-selectid", string.Join(",", wrappers.Values), "-export", "sprite", outDir, text2);
			return new MarkerArtSet(Frame("radar_centre") ?? Frame("radar_centre_stroke"), Frame("radar_level"), Frame("radar_higher"), Frame("radar_lower"), Frame("radar_pointer"), Frame("radar_north"));
		}
		MarkerArtFrame? Frame(string e)
		{
			if (!wrappers.TryGetValue(e, out var wid))
			{
				return null;
			}
			string text3 = (Directory.Exists(outDir) ? Directory.GetDirectories(outDir).FirstOrDefault((string p) => Path.GetFileName(p).Equals($"DefineSprite_{wid}", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(p).StartsWith($"DefineSprite_{wid}_", StringComparison.OrdinalIgnoreCase)) : null);
			string text4 = ((text3 == null) ? null : Path.Combine(text3, "1.png"));
			if (text4 == null || !File.Exists(text4))
			{
				return null;
			}
			ShotImage shotImage = ShotImage.Load(text4);
			byte[] px = shotImage.Px;
			int num5 = -1;
			int num6 = -1;
			for (int num7 = 0; num7 < shotImage.Height; num7++)
			{
				if (num6 >= 0)
				{
					break;
				}
				for (int num8 = 0; num8 < shotImage.Width; num8++)
				{
					int num9 = (num7 * shotImage.Width + num8) * 4;
					if (px[num9] > 200 && px[num9 + 1] < 70 && px[num9 + 2] > 200 && px[num9 + 3] > 150)
					{
						num5 = num8;
						num6 = num7;
						break;
					}
				}
			}
			if (num5 < 0)
			{
				return null;
			}
			int num10 = (int)Math.Ceiling(zoom);
			for (int num11 = Math.Max(0, num6 - 3); num11 < Math.Min(shotImage.Height, num6 + num10 + 3); num11++)
			{
				for (int num12 = Math.Max(0, num5 - 3); num12 < Math.Min(shotImage.Width, num5 + num10 + 3); num12++)
				{
					int num13 = (num11 * shotImage.Width + num12) * 4;
					if (px[num13] > 120 && px[num13 + 1] < 120 && px[num13 + 2] > 120)
					{
						px[num13] = (px[num13 + 1] = (px[num13 + 2] = (px[num13 + 3] = 0)));
					}
				}
			}
			double num14 = (double)num5 + 24.0 * zoom;
			double num15 = (double)num6 + 24.0 * zoom;
			(int, int, int, int)? tuple = shotImage.BBox();
			if (!tuple.HasValue)
			{
				return null;
			}
			(int, int, int, int) value = tuple.Value;
			int item = value.Item1;
			int item2 = value.Item2;
			int item3 = value.Item3;
			int item4 = value.Item4;
			ShotImage shotImage2 = shotImage.Crop(item, item2, item3 - item, item4 - item2);
			return new MarkerArtFrame(FlagCodec.ToPng(shotImage2.Px, shotImage2.Width, shotImage2.Height), shotImage2.Width, shotImage2.Height, num14 - (double)item, num15 - (double)item2, 1.0 / zoom);
		}
	}

	private static byte[] PlaceNew(int depth, int charId)
	{
		byte[] array = new byte[6] { 6, 0, 0, 0, 0, 0 };
		BitConverter.GetBytes((ushort)depth).CopyTo(array, 1);
		BitConverter.GetBytes((ushort)charId).CopyTo(array, 3);
		array[5] = 0;
		return ShortTag(26, array);
	}

	public static string PresetCachePath(string id)
	{
		return Path.Combine(PresetCacheDir, SafeId(id) + ".gfx");
	}

	public static string SafeId(string id)
	{
		return Regex.Replace(id ?? "", "[^A-Za-z0-9_\\-]", "_");
	}

	private static byte[]? DefaultPresetSource(string id)
	{
		try
		{
			string path = PresetCachePath(id);
			return File.Exists(path) ? File.ReadAllBytes(path) : null;
		}
		catch
		{
			return null;
		}
	}

	private static string? Hex(string? h)
	{
		return MinimapGpsService.NormHex(h);
	}

	private static double Clamp(double v, double lo, double hi)
	{
		if (!double.IsFinite(v))
		{
			return lo;
		}
		return Math.Clamp(v, lo, hi);
	}

	public static MarkerFx? NormalizeFx(MarkerFx? f, bool allowTint)
	{
		if ((object)f == null)
		{
			return null;
		}
		MarkerFx markerFx = new MarkerFx(Clamp(f.Size, 0.5, 3.0), Clamp(f.Opacity, 0.2, 1.0), allowTint ? Hex(f.Tint) : null, (f.TintMode == "solid") ? "solid" : "multiply", Hex(f.OutlineColor), Clamp(f.OutlineWidth, 0.0, 3.0), Hex(f.GlowColor), Clamp(f.GlowStrength, 0.0, 1.0));
		if (markerFx.OutlineColor == null || markerFx.OutlineWidth < 0.05)
		{
			markerFx = markerFx with
			{
				OutlineColor = null,
				OutlineWidth = 0.0
			};
		}
		if (markerFx.GlowColor == null || markerFx.GlowStrength < 0.02)
		{
			markerFx = markerFx with
			{
				GlowColor = null,
				GlowStrength = 0.0
			};
		}
		if (!FxIsStock(markerFx))
		{
			return markerFx;
		}
		return null;
	}

	public static bool FxIsStock(MarkerFx? f)
	{
		if ((object)f != null)
		{
			if (Math.Abs(f.Size - 1.0) < 0.005 && Math.Abs(f.Opacity - 1.0) < 0.005 && f.Tint == null && f.OutlineColor == null)
			{
				return f.GlowColor == null;
			}
			return false;
		}
		return true;
	}

	public static MinimapMarkers? Normalize(MinimapMarkers? m)
	{
		if ((object)m == null)
		{
			return null;
		}
		PlayerArrowSettings playerArrowSettings = null;
		PlayerArrowSettings arrow = m.Arrow;
		if ((object)arrow != null)
		{
			bool flag;
			switch (arrow.Source)
			{
			case "preset":
			case "custom":
			case "hidden":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			string text = (flag ? arrow.Source : "native");
			if (text == "preset" && string.IsNullOrWhiteSpace(arrow.PresetId))
			{
				text = "native";
			}
			if (text == "custom" && string.IsNullOrWhiteSpace(arrow.PngPath))
			{
				text = "native";
			}
			MarkerFx markerFx = ((text == "hidden") ? null : NormalizeFx(arrow.Fx, allowTint: true));
			if (text != "native" || (object)markerFx != null)
			{
				playerArrowSettings = new PlayerArrowSettings(text, (text == "preset") ? arrow.PresetId : null, (text == "custom") ? arrow.PngPath : null, markerFx);
			}
		}
		GroupMarkerSettings groupMarkerSettings = null;
		GroupMarkerSettings groupMarkerSettings2 = m.Group;
		if ((object)groupMarkerSettings2 != null)
		{
			string source = groupMarkerSettings2.Source;
			bool flag = ((source == "preset" || source == "custom") ? true : false);
			string text2 = (flag ? groupMarkerSettings2.Source : "native");
			if (text2 == "preset" && string.IsNullOrWhiteSpace(groupMarkerSettings2.PresetId))
			{
				text2 = "native";
			}
			if (text2 == "custom" && string.IsNullOrWhiteSpace(groupMarkerSettings2.PngPath))
			{
				text2 = "native";
			}
			MarkerFx markerFx2 = NormalizeFx(groupMarkerSettings2.Fx, allowTint: false);
			string text3;
			if (groupMarkerSettings2.Heading == "hidden")
			{
				text3 = "hidden";
			}
			else
			{
				text3 = ((groupMarkerSettings2.Heading == "preset" && text2 == "preset") ? "preset" : "native");
			}
			double num = ((text3 == "hidden") ? 1.0 : Clamp(groupMarkerSettings2.HeadingSize, 0.5, 2.0));
			if (text2 != "native" || (object)markerFx2 != null || text3 != "native" || Math.Abs(num - 1.0) > 0.005)
			{
				groupMarkerSettings = new GroupMarkerSettings(text2, (text2 == "preset") ? groupMarkerSettings2.PresetId : null, (text2 == "custom") ? groupMarkerSettings2.PngPath : null, markerFx2, text3, num, groupMarkerSettings2.SameForHigherLower);
			}
		}
		if (!m.Diagnostic && (object)playerArrowSettings == null && (object)groupMarkerSettings == null)
		{
			return null;
		}
		return new MinimapMarkers(1, playerArrowSettings, groupMarkerSettings, m.Diagnostic);
	}

	public static bool Requested(MinimapMarkers? m)
	{
		return (object)Normalize(m) != null;
	}

	public static byte[] Apply(byte[] gfx, MinimapMarkers? cfg, List<string> notes)
	{
		MinimapMarkers minimapMarkers = Normalize(cfg);
		if ((object)minimapMarkers == null || gfx == null || gfx.Length < 32 || gfx[0] != 71 || gfx[1] != 70 || gfx[2] != 88)
		{
			return gfx;
		}
		if (minimapMarkers.Diagnostic)
		{
			return ApplyDiagnostic(gfx, notes);
		}
		byte[] array = gfx;
		PlayerArrowSettings a = minimapMarkers.Arrow;
		if ((object)a != null)
		{
			string[] targets = ArrowExports;
			List<HaloCopy> halo = ((a.Source == "hidden") ? new List<HaloCopy>() : HaloCopies(a.Fx));
			bool flag = false;
			switch (a.Source)
			{
			case "hidden":
			{
				string[] array3 = targets;
				foreach (string e in array3)
				{
					array = Step(array, notes, "стрелка: скрыть", (byte[] x) => EmptySprite(x, e));
				}
				break;
			}
			case "preset":
			{
				byte[] ab = Bundle(a.PresetId);
				string srcExport = ((ab == null) ? null : FirstExport(ab, ArrowExports));
				if (ab != null && srcExport != null)
				{
					array = Step(array, notes, "стрелка: пресет", (byte[] x) => Transplant(x, targets, ab, srcExport));
				}
				break;
			}
			case "custom":
			{
				(int, int, byte[])? tuple = LoadImage(a.PngPath, notes);
				if (!tuple.HasValue)
				{
					break;
				}
				(int W, int H, byte[] Rgba) ai = tuple.GetValueOrDefault();
				byte[] array2 = array;
				array = Step(array, notes, "стрелка: своя картинка", (byte[] x) =>
				{
					if (halo.Count <= 0)
					{
						byte[]? array5 = MinimapBlipArtService.ReplaceBlipArt(x, targets, ai.W, ai.H, ai.Rgba, out string error, out int replaced);
						if (array5 == null || replaced == 0)
						{
							throw new InvalidOperationException(error ?? Loc.T("error.minimap.linkageNotFound"));
						}
						return array5;
					}
					return ReplaceArrowArtBaked(x, targets, ai, a.Fx);
				});
				flag = halo.Count > 0 && array2 != array;
				break;
			}
			}
			if (a.Source != "hidden")
			{
				MarkerFx afx = a.Fx;
				if ((object)afx != null)
				{
					CxOperation cx = CxOp(flag ? afx with
					{
						Tint = null
					} : afx, tint: true);
					string[] array3 = targets;
					foreach (string e2 in array3)
					{
						array = Step(array, notes, "стрелка: поправки", (byte[] x) => RewriteSymbol(x, e2, Affine.Scale(afx.Size), cx));
					}
					if (!flag && halo.Count > 0)
					{
						array3 = targets;
						foreach (string e3 in array3)
						{
							array = Step(array, notes, "стрелка: обводка и свечение", (byte[] x) => AddHalo(x, e3, halo, afx.Size));
						}
					}
				}
			}
		}
		double k = 1.0;
		byte[] gb = null;
		GroupMarkerSettings groupMarkerSettings = minimapMarkers.Group;
		if ((object)groupMarkerSettings != null)
		{
			string[] array4 = (groupMarkerSettings.SameForHigherLower ? GroupExports : new string[1] { "radar_level" });
			string source = groupMarkerSettings.Source;
			if (!(source == "preset"))
			{
				if (source == "custom")
				{
					(int, int, byte[])? tuple2 = LoadImage(groupMarkerSettings.PngPath, notes);
					if (tuple2.HasValue)
					{
						(int W, int H, byte[] Rgba) gi = tuple2.GetValueOrDefault();
						string[] array3 = array4;
						foreach (string e4 in array3)
						{
							array = Step(array, notes, "группа: своя картинка " + e4, (byte[] x) => ReplaceChildArt(x, e4, gi.W, gi.H, gi.Rgba, 1.0));
						}
					}
				}
			}
			else
			{
				gb = Bundle(groupMarkerSettings.PresetId);
				if (gb != null)
				{
					string[] array3 = array4;
					foreach (string e5 in array3)
					{
						if (HasExport(gb, e5))
						{
							array = Step(array, notes, "группа: пресет " + e5, (byte[] x) => Transplant(x, new string[1] { e5 }, gb, e5));
						}
					}
				}
			}
			MarkerFx gfx2 = groupMarkerSettings.Fx;
			if ((object)gfx2 != null)
			{
				k = gfx2.Size;
				string[] array3 = array4;
				foreach (string e6 in array3)
				{
					array = Step(array, notes, "группа: поправки " + e6, (byte[] x) => RewriteSymbol(x, e6, Affine.Scale(gfx2.Size), CxOp(gfx2, tint: false)));
				}
				List<HaloCopy> gh = HaloCopies(gfx2, group: true);
				if (gh.Count > 0)
				{
					array3 = array4;
					foreach (string e7 in array3)
					{
						array = Step(array, notes, "группа: обводка и свечение " + e7, (byte[] x) => AddHalo(x, e7, gh, gfx2.Size));
					}
				}
			}
			if (groupMarkerSettings.Heading == "hidden")
			{
				array = Step(array, notes, "указатель: скрыть", (byte[] x) => EmptySprite(x, "radar_pointer"));
			}
			else
			{
				if (groupMarkerSettings.Heading == "preset" && gb != null && HasExport(gb, "radar_pointer"))
				{
					array = Step(array, notes, "указатель: пресет", (byte[] x) => Transplant(x, new string[1] { "radar_pointer" }, gb, "radar_pointer"));
				}
				double p = groupMarkerSettings.HeadingSize;
				double op = groupMarkerSettings.Fx?.Opacity ?? 1.0;
				if (Math.Abs(p - 1.0) > 0.005 || Math.Abs(k - 1.0) > 0.005 || op < 0.995)
				{
					array = Step(array, notes, "указатель: размер", (byte[] x) =>
					{
						(double, double) tuple3 = SymbolContentCenter(x, "radar_pointer") ?? (0.0, -148.0);
						Affine a2 = new Affine(p, 0.0, 0.0, p, tuple3.Item1 * k - p * tuple3.Item1, tuple3.Item2 * k - p * tuple3.Item2);
						object cx2;
						if (!(op < 0.995))
						{
							cx2 = null;
						}
						else
						{
							int[] array5 = new int[4] { 256, 256, 256, 0 };
							array5[3] = (int)Math.Round(op * 256.0);
							cx2 = new CxOperation(array5, new int[4]);
						}
						return RewriteSymbol(x, "radar_pointer", a2, (CxOperation?)cx2);
					});
				}
			}
		}
		return array;
		byte[]? Bundle(string? id)
		{
			if (string.IsNullOrWhiteSpace(id))
			{
				return null;
			}
			byte[] array5 = null;
			try
			{
				array5 = PresetSource(id);
			}
			catch (Exception ex)
			{
				notes.Add("пресет " + id + ": " + ex.Message);
			}
			if (array5 == null)
			{
				notes.Add("пресет " + id + ": пакет не найден");
				return null;
			}
			return Decompress(array5);
		}
	}

	internal static byte[] Step(byte[] d, List<string> notes, string what, Func<byte[], byte[]> f)
	{
		try
		{
			byte[] array = f(d);
			if (array == null || array.Length < 32 || array[0] != 71 || array[1] != 70 || array[2] != 88)
			{
				throw new InvalidOperationException(Loc.T("error.minimap.emptyResult"));
			}
			Validate(array);
			return array;
		}
		catch (Exception ex)
		{
			notes.Add(what + ": " + ex.Message);
			return d;
		}
	}

	private static void Validate(byte[] d)
	{
		if (BitConverter.ToUInt32(d, 4) != (uint)d.Length)
		{
			throw new InvalidOperationException(Loc.T("error.minimap.lengthMismatch"));
		}
		List<MgSwf.Tag> list = MgSwf.WalkTop(d, out var _);
		if (list.Count != 0)
		{
			if (list[list.Count - 1].Code == 0)
			{
				HashSet<int> hashSet = new HashSet<int>();
				{
					foreach (MgSwf.Tag item in list)
					{
						if (item.Code == 39 || MgSwf.IsDefineWithId(item.Code))
						{
							int num = MgSwf.U16(d, item.BodyStart);
							if (!hashSet.Add(num))
							{
								throw new InvalidOperationException(Loc.T("error.minimap.duplicateId", ("id", num)));
							}
						}
					}
					return;
				}
			}
		}
		throw new InvalidOperationException(Loc.T("error.minimap.tagStreamCut"));
	}

	public static (int W, int H, byte[] Rgba)? LoadImage(string? path, List<string> notes)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
			{
				notes.Add("картинка не найдена");
				return null;
			}
			if (new FileInfo(path).Length > 8388608)
			{
				notes.Add("картинка больше 8 МБ");
				return null;
			}
			ShotImage shotImage = ShotImage.Load(path);
			int width = shotImage.Width;
			int height = shotImage.Height;
			if (width <= 0 || height <= 0)
			{
				return null;
			}
			if (width > 256 || height > 256)
			{
				double num = Math.Min(256.0 / (double)width, 256.0 / (double)height);
				shotImage = shotImage.Resize(Math.Max(1, (int)Math.Round((double)width * num)), Math.Max(1, (int)Math.Round((double)height * num)));
			}
			return (shotImage.Width, shotImage.Height, shotImage.Px);
		}
		catch (Exception ex)
		{
			notes.Add("картинка не читается: " + ex.Message);
			return null;
		}
	}

	public static byte[] Decompress(byte[] b)
	{
		if (b.Length < 8 || b[0] != 67 || (b[1] != 70 && b[1] != 87) || (b[2] != 88 && b[2] != 83))
		{
			return b;
		}
		using MemoryStream stream = new MemoryStream(b, 8, b.Length - 8);
		using ZLibStream zLibStream = new ZLibStream(stream, CompressionMode.Decompress);
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(new byte[4]
		{
			(byte)((b[1] == 70) ? 71u : 70u),
			(byte)((b[1] == 70) ? 70 : 87),
			(byte)((b[1] == 70) ? 88 : 83),
			b[3]
		});
		memoryStream.Write(new byte[4]);
		zLibStream.CopyTo(memoryStream);
		byte[] array = memoryStream.ToArray();
		BitConverter.GetBytes((uint)array.Length).CopyTo(array, 4);
		return array;
	}

	public static bool HasExport(byte[] d, string name)
	{
		try
		{
			int tagStart;
			return MgSwf.ExportId(d, MgSwf.WalkTop(d, out tagStart), name).HasValue;
		}
		catch
		{
			return false;
		}
	}

	public static string? FirstExport(byte[] d, IEnumerable<string> names)
	{
		foreach (string name in names)
		{
			if (HasExport(d, name))
			{
				return name;
			}
		}
		return null;
	}

	private static MgSwf.Tag SpriteByExport(byte[] d, List<MgSwf.Tag> top, string export)
	{
		int num = MgSwf.ExportId(d, top, export) ?? throw new InvalidOperationException(Loc.T("error.minimap.exportMissing", ("export", export)));
		foreach (MgSwf.Tag item in top)
		{
			if (item.Code == 39 && item.BodyEnd - item.BodyStart >= 4 && item.SpriteId(d) == num)
			{
				return item;
			}
		}
		throw new InvalidOperationException(Loc.T("error.minimap.exportNotSprite", ("export", export)));
	}

	public static (double X, double Y)? SymbolContentCenter(byte[] d, string export)
	{
		List<MgSwf.Tag> top = MgSwf.WalkTop(d, out var _);
		if (!MgSwf.ExportId(d, top, export).HasValue)
		{
			return null;
		}
		MgSwf.Tag sprite = SpriteByExport(d, top, export);
		(int, int, int, int)? tuple = MgSwf.SpriteContentRect(d, sprite, MgSwf.IndexShapeBounds(d, top), MgSwf.IndexSprites(d, top), new Dictionary<int, (int, int, int, int)?>(), 0);
		if (tuple.HasValue)
		{
			return ((double)(tuple.Value.Item1 + tuple.Value.Item3) / 2.0, (double)(tuple.Value.Item2 + tuple.Value.Item4) / 2.0);
		}
		return null;
	}

	private static int MaxId(byte[] d, List<MgSwf.Tag> top)
	{
		int num = 0;
		foreach (MgSwf.Tag item in top)
		{
			if (item.BodyEnd - item.BodyStart < 2)
			{
				continue;
			}
			bool flag = item.Code == 39 || MgSwf.IsDefineWithId(item.Code);
			if (!flag)
			{
				int code = item.Code;
				bool flag2 = ((code == 1001 || code == 1005 || (uint)(code - 1008) <= 1u) ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				int num2 = MgSwf.U16(d, item.BodyStart);
				if (num2 < 65535 && num2 > num)
				{
					num = num2;
				}
			}
		}
		return num;
	}

	internal static byte[] Splice(byte[] d, List<(int Start, int End, byte[] Bytes)> parts)
	{
		parts.Sort(((int Start, int End, byte[] Bytes) a, (int Start, int End, byte[] Bytes) b) => (a.Start == b.Start) ? a.End.CompareTo(b.End) : a.Start.CompareTo(b.Start));
		using MemoryStream memoryStream = new MemoryStream(d.Length + 4096);
		int num = 0;
		foreach (var (num2, num3, array) in parts)
		{
			if (num2 < num)
			{
				throw new InvalidOperationException(Loc.T("error.minimap.overlappingEdits"));
			}
			memoryStream.Write(d, num, num2 - num);
			memoryStream.Write(array, 0, array.Length);
			num = num3;
		}
		memoryStream.Write(d, num, d.Length - num);
		byte[] array2 = memoryStream.ToArray();
		BitConverter.GetBytes((uint)array2.Length).CopyTo(array2, 4);
		return array2;
	}

	internal static byte[] SpriteTag(int id, int frames, byte[] subTags)
	{
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(BitConverter.GetBytes((ushort)id));
		memoryStream.Write(BitConverter.GetBytes((ushort)frames));
		memoryStream.Write(subTags);
		byte[] array = memoryStream.ToArray();
		using MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(MgSwf.TagHeader(39, array.Length));
		memoryStream2.Write(array);
		return memoryStream2.ToArray();
	}

	private static byte[] ShortTag(int code, byte[] body)
	{
		if (body.Length < 63)
		{
			byte[] array = new byte[2 + body.Length];
			ushort num = (ushort)((code << 6) | body.Length);
			array[0] = (byte)num;
			array[1] = (byte)(num >> 8);
			body.CopyTo(array, 2);
			return array;
		}
		byte[] array2 = MgSwf.TagHeader(code, body.Length);
		byte[] array3 = new byte[array2.Length + body.Length];
		array2.CopyTo(array3, 0);
		body.CopyTo(array3, array2.Length);
		return array3;
	}

	public static byte[] EmptySprite(byte[] d, string export)
	{
		List<MgSwf.Tag> top = MgSwf.WalkTop(d, out var _);
		if (!MgSwf.ExportId(d, top, export).HasValue)
		{
			return d;
		}
		MgSwf.Tag tag = SpriteByExport(d, top, export);
		int num = Math.Max(1, (int)MgSwf.U16(d, tag.BodyStart + 2));
		byte[] array = new byte[num * 2 + 2];
		for (int i = 0; i < num; i++)
		{
			array[i * 2] = 64;
			array[i * 2 + 1] = 0;
		}
		return Splice(d, new List<(int, int, byte[])> { (tag.Start, tag.End, SpriteTag(tag.SpriteId(d), num, array)) });
	}

	private static CxOperation? CxOp(MarkerFx fx, bool tint)
	{
		int num = (int)Math.Round(Math.Clamp(fx.Opacity, 0.0, 1.0) * 256.0);
		int[] array = new int[4] { 256, 256, 256, 0 };
		array[3] = num;
		int[] array2 = array;
		int[] array3 = new int[4];
		if (tint)
		{
			string tint2 = fx.Tint;
			if (tint2 != null)
			{
				var (num2, num3, num4) = MinimapGpsService.Rgb(tint2);
				if (fx.TintMode == "solid")
				{
					array2[0] = (array2[1] = (array2[2] = 0));
					array3[0] = num2;
					array3[1] = num3;
					array3[2] = num4;
				}
				else
				{
					array2[0] = (int)Math.Round((double)(num2 * 256) / 255.0);
					array2[1] = (int)Math.Round((double)(num3 * 256) / 255.0);
					array2[2] = (int)Math.Round((double)(num4 * 256) / 255.0);
				}
			}
		}
		if (!array2.All((int v) => v == 256) || !array3.All((int v) => v == 0))
		{
			return new CxOperation(array2, array3);
		}
		return null;
	}

	internal static Place? ParsePlace(byte[] d, MgSwf.Tag t)
	{
		int code = t.Code;
		if ((code != 26 && code != 70) || 1 == 0)
		{
			return null;
		}
		int bodyStart = t.BodyStart;
		int bodyEnd = t.BodyEnd;
		Place place = new Place
		{
			Code = t.Code,
			F1 = d[bodyStart++]
		};
		if (t.Code == 70)
		{
			place.F2 = d[bodyStart++];
		}
		place.Depth = MgSwf.U16(d, bodyStart);
		bodyStart += 2;
		if (t.Code == 70 && ((place.F2 & 8) != 0 || ((place.F2 & 0x10) != 0 && place.HasChar)))
		{
			int num = bodyStart;
			for (; bodyStart < bodyEnd && d[bodyStart] != 0; bodyStart++)
			{
			}
			bodyStart++;
			place.ClassName = d[num..bodyStart];
		}
		if (place.HasChar)
		{
			place.CharOffset = bodyStart - t.BodyStart;
			place.CharId = MgSwf.U16(d, bodyStart);
			bodyStart += 2;
		}
		if ((place.F1 & 4) != 0)
		{
			MgSwf.BitReader bitReader = new MgSwf.BitReader(d, bodyStart);
			double a = 1.0;
			double d2 = 1.0;
			double b = 0.0;
			double c = 0.0;
			if (bitReader.ReadUB(1) == 1)
			{
				int n = bitReader.ReadUB(5);
				a = (double)bitReader.ReadSB(n) / 65536.0;
				d2 = (double)bitReader.ReadSB(n) / 65536.0;
			}
			if (bitReader.ReadUB(1) == 1)
			{
				int n2 = bitReader.ReadUB(5);
				b = (double)bitReader.ReadSB(n2) / 65536.0;
				c = (double)bitReader.ReadSB(n2) / 65536.0;
			}
			int n3 = bitReader.ReadUB(5);
			int num2 = bitReader.ReadSB(n3);
			int num3 = bitReader.ReadSB(n3);
			place.M = new Affine(a, b, c, d2, num2, num3);
			bodyStart = bitReader.AlignedPos;
		}
		if ((place.F1 & 8) != 0)
		{
			MgSwf.BitReader bitReader2 = new MgSwf.BitReader(d, bodyStart);
			int num4 = bitReader2.ReadUB(1);
			int num5 = bitReader2.ReadUB(1);
			int n4 = bitReader2.ReadUB(4);
			place.CxMult = new int[4] { 256, 256, 256, 256 };
			place.CxAdd = new int[4];
			if (num5 == 1)
			{
				for (int i = 0; i < 4; i++)
				{
					place.CxMult[i] = bitReader2.ReadSB(n4);
				}
			}
			if (num4 == 1)
			{
				for (int j = 0; j < 4; j++)
				{
					place.CxAdd[j] = bitReader2.ReadSB(n4);
				}
			}
			bodyStart = bitReader2.AlignedPos;
		}
		if ((place.F1 & 0x10) != 0)
		{
			place.Ratio = MgSwf.U16(d, bodyStart);
			bodyStart += 2;
		}
		if ((place.F1 & 0x20) != 0)
		{
			int num6 = bodyStart;
			for (; bodyStart < bodyEnd && d[bodyStart] != 0; bodyStart++)
			{
			}
			bodyStart++;
			place.Name = d[num6..bodyStart];
		}
		if ((place.F1 & 0x40) != 0)
		{
			place.ClipDepth = MgSwf.U16(d, bodyStart);
			bodyStart += 2;
		}
		if (bodyStart > bodyEnd)
		{
			throw new InvalidOperationException(Loc.T("error.minimap.placeObjectTruncated"));
		}
		place.Tail = d[bodyStart..bodyEnd];
		return place;
	}

	internal static byte[] WritePlace(Place pl)
	{
		int num = pl.F1 & 0x83;
		Affine? m = pl.M;
		if (m.HasValue)
		{
			num |= 4;
		}
		if (pl.CxMult != null)
		{
			num |= 8;
		}
		int? ratio = pl.Ratio;
		if (ratio.HasValue)
		{
			num |= 0x10;
		}
		if (pl.Name != null)
		{
			num |= 0x20;
		}
		ratio = pl.ClipDepth;
		if (ratio.HasValue)
		{
			num |= 0x40;
		}
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.WriteByte((byte)num);
		if (pl.Code == 70)
		{
			memoryStream.WriteByte((byte)pl.F2);
		}
		memoryStream.Write(BitConverter.GetBytes((ushort)pl.Depth));
		if (pl.Code == 70 && pl.ClassName != null)
		{
			memoryStream.Write(pl.ClassName);
		}
		if ((num & 2) != 0)
		{
			memoryStream.Write(BitConverter.GetBytes((ushort)pl.CharId));
		}
		m = pl.M;
		if (m.HasValue)
		{
			Affine valueOrDefault = m.GetValueOrDefault();
			memoryStream.Write(WriteMatrix(valueOrDefault));
		}
		if (pl.CxMult != null)
		{
			memoryStream.Write(WriteCx(pl.CxMult, pl.CxAdd));
		}
		ratio = pl.Ratio;
		if (ratio.HasValue)
		{
			int valueOrDefault2 = ratio.GetValueOrDefault();
			memoryStream.Write(BitConverter.GetBytes((ushort)valueOrDefault2));
		}
		if (pl.Name != null)
		{
			memoryStream.Write(pl.Name);
		}
		ratio = pl.ClipDepth;
		if (ratio.HasValue)
		{
			int valueOrDefault3 = ratio.GetValueOrDefault();
			memoryStream.Write(BitConverter.GetBytes((ushort)valueOrDefault3));
		}
		memoryStream.Write(pl.Tail);
		byte[] array = memoryStream.ToArray();
		using MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(MgSwf.TagHeader(pl.Code, array.Length));
		memoryStream2.Write(array);
		return memoryStream2.ToArray();
	}

	private static int Fx16(double v)
	{
		return (int)Math.Round(Math.Clamp(v, -32767.0, 32767.0) * 65536.0);
	}

	internal static byte[] WriteMatrix(Affine m)
	{
		MgSwf.BitWriter bitWriter = new MgSwf.BitWriter();
		int num = Fx16(m.A);
		int num2 = Fx16(m.D);
		int num3 = Fx16(m.B);
		int num4 = Fx16(m.C);
		bool flag = num != 65536 || num2 != 65536;
		bitWriter.WriteBits(flag ? 1 : 0, 1);
		if (flag)
		{
			int num5 = Math.Max(MgSwf.SignedBits(num), MgSwf.SignedBits(num2));
			bitWriter.WriteBits(num5, 5);
			bitWriter.WriteBits(num, num5);
			bitWriter.WriteBits(num2, num5);
		}
		bool flag2 = num3 != 0 || num4 != 0;
		bitWriter.WriteBits(flag2 ? 1 : 0, 1);
		if (flag2)
		{
			int num6 = Math.Max(MgSwf.SignedBits(num3), MgSwf.SignedBits(num4));
			bitWriter.WriteBits(num6, 5);
			bitWriter.WriteBits(num3, num6);
			bitWriter.WriteBits(num4, num6);
		}
		int num7 = (int)Math.Round(m.Tx);
		int num8 = (int)Math.Round(m.Ty);
		if (num7 == 0 && num8 == 0)
		{
			bitWriter.WriteBits(0, 5);
		}
		else
		{
			int num9 = Math.Max(MgSwf.SignedBits(num7), MgSwf.SignedBits(num8));
			bitWriter.WriteBits(num9, 5);
			bitWriter.WriteBits(num7, num9);
			bitWriter.WriteBits(num8, num9);
		}
		bitWriter.Align();
		return bitWriter.ToArray();
	}

	internal static byte[] WriteCx(int[] mult, int[] add)
	{
		bool flag = mult.Any((int v) => v != 256);
		bool flag2 = add.Any((int v) => v != 0);
		List<int> list = new List<int>();
		if (flag)
		{
			list.AddRange(mult);
		}
		if (flag2)
		{
			list.AddRange(add);
		}
		int num = ((list.Count == 0) ? 2 : Math.Min(15, ((IEnumerable<int>)list).Max((Func<int, int>)MgSwf.SignedBits)));
		MgSwf.BitWriter bitWriter = new MgSwf.BitWriter();
		bitWriter.WriteBits(flag2 ? 1 : 0, 1);
		bitWriter.WriteBits(flag ? 1 : 0, 1);
		bitWriter.WriteBits(num, 4);
		int num2 = (1 << num - 1) - 1;
		foreach (int item in list)
		{
			bitWriter.WriteBits(Math.Clamp(item, -num2 - 1, num2), num);
		}
		bitWriter.Align();
		return bitWriter.ToArray();
	}

	private static void ComposeCx(Place pl, CxOperation op)
	{
		int[] array = pl.CxMult ?? new int[4] { 256, 256, 256, 256 };
		int[] array2 = pl.CxAdd ?? new int[4];
		int[] array3 = new int[4];
		int[] array4 = new int[4];
		for (int i = 0; i < 4; i++)
		{
			array3[i] = (int)Math.Round((double)(array[i] * op.Mult[i]) / 256.0);
			array4[i] = (int)Math.Round((double)(array2[i] * op.Mult[i]) / 256.0) + op.Add[i];
		}
		if (array3.All((int v) => v == 256) && array4.All((int v) => v == 0))
		{
			pl.CxMult = null;
			pl.CxAdd = null;
		}
		else
		{
			pl.CxMult = array3;
			pl.CxAdd = array4;
		}
	}

	internal static byte[] RewriteSymbol(byte[] d, string export, Affine A, CxOperation? cx)
	{
		List<MgSwf.Tag> top = MgSwf.WalkTop(d, out var tagStart);
		if (!MgSwf.ExportId(d, top, export).HasValue)
		{
			return d;
		}
		if (A.IsIdentity && (object)cx == null)
		{
			return d;
		}
		MgSwf.Tag tag = SpriteByExport(d, top, export);
		using MemoryStream memoryStream = new MemoryStream();
		foreach (MgSwf.Tag item in MgSwf.Walk(d, tag.BodyStart + 4, tag.BodyEnd))
		{
			tagStart = item.Code;
			bool flag = ((tagStart == 26 || tagStart == 70) ? true : false);
			Place place = (flag ? ParsePlace(d, item) : null);
			if (place == null)
			{
				memoryStream.Write(d, item.Start, item.End - item.Start);
				continue;
			}
			bool flag2 = place.HasChar && !place.Move;
			Affine? m = place.M;
			if (m.HasValue)
			{
				Affine valueOrDefault = m.GetValueOrDefault();
				place.M = A.Then(valueOrDefault);
			}
			else if (flag2 && !A.IsIdentity)
			{
				place.M = A;
			}
			if ((object)cx != null && (flag2 || place.CxMult != null))
			{
				ComposeCx(place, cx);
			}
			memoryStream.Write(WritePlace(place));
		}
		int frames = MgSwf.U16(d, tag.BodyStart + 2);
		return Splice(d, new List<(int, int, byte[])> { (tag.Start, tag.End, SpriteTag(tag.SpriteId(d), frames, memoryStream.ToArray())) });
	}

	public static byte[] ReplaceChildArt(byte[] d, string export, int w, int h, byte[] rgba, double scale, bool dropOthers = false)
	{
		if (w <= 0 || h <= 0 || rgba.Length != w * h * 4)
		{
			throw new InvalidOperationException(Loc.T("error.minimap.imageEmpty"));
		}
		List<MgSwf.Tag> top = MgSwf.WalkTop(d, out var tagStart);
		if (!MgSwf.ExportId(d, top, export).HasValue)
		{
			return d;
		}
		MgSwf.Tag tag = SpriteByExport(d, top, export);
		List<MgSwf.Tag> list = MgSwf.Walk(d, tag.BodyStart + 4, tag.BodyEnd);
		int num = -1;
		int num2 = int.MaxValue;
		foreach (MgSwf.Tag item2 in list)
		{
			tagStart = item2.Code;
			bool flag = ((tagStart == 26 || tagStart == 70) ? true : false);
			Place place = (flag ? ParsePlace(d, item2) : null);
			if (place != null && place.HasChar && place.CharId > 0 && place.Depth < num2)
			{
				num2 = place.Depth;
				num = place.CharId;
			}
		}
		if (num < 0)
		{
			throw new InvalidOperationException(Loc.T("error.minimap.exportNoArt", ("export", export)));
		}
		Dictionary<int, (int, int, int, int)> dictionary = MgSwf.IndexShapeBounds(d, top);
		Dictionary<int, MgSwf.Tag> dictionary2 = MgSwf.IndexSprites(d, top);
		(int, int, int, int) tuple = (dictionary.TryGetValue(num, out var value) ? new (int, int, int, int)?(value) : (dictionary2.TryGetValue(num, out var value2) ? MgSwf.SpriteContentRect(d, value2, dictionary, dictionary2, new Dictionary<int, (int, int, int, int)?>(), 0) : (((int, int, int, int)?)null))) ?? (0, 0, 260, 260);
		double num3 = (double)(tuple.Item1 + tuple.Item3) / 2.0;
		double num4 = (double)(tuple.Item2 + tuple.Item4) / 2.0;
		double num5 = (double)Math.Max(20, tuple.Item3 - tuple.Item1) * scale;
		double num6 = Math.Min(val2: (double)Math.Max(20, tuple.Item4 - tuple.Item2) * scale / (double)h, val1: num5 / (double)w);
		(int, int, int, int) rect = ((int)Math.Round(num3 - (double)w * num6 / 2.0), (int)Math.Round(num4 - (double)h * num6 / 2.0), (int)Math.Round(num3 + (double)w * num6 / 2.0), (int)Math.Round(num4 + (double)h * num6 / 2.0));
		int num7 = MaxId(d, top);
		int num8 = num7 + 1;
		int shapeId = num7 + 2;
		int num9 = num7 + 3;
		if (num9 >= 65535)
		{
			throw new InvalidOperationException(Loc.T("error.minimap.outOfIds"));
		}
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(MinimapHitBitmapService.BuildDefineBitsLossless2(num8, w, h, rgba));
		memoryStream.Write(MinimapHitBitmapService.BuildBitmapRectShape(shapeId, num8, rect, w, h));
		memoryStream.Write(MinimapHitBitmapService.BuildHitSprite(num9, shapeId));
		using MemoryStream memoryStream2 = new MemoryStream();
		foreach (MgSwf.Tag item3 in list)
		{
			tagStart = item3.Code;
			bool flag = ((tagStart == 26 || tagStart == 70) ? true : false);
			Place place2 = (flag ? ParsePlace(d, item3) : null);
			if (place2 != null && place2.HasChar && place2.CharId == num)
			{
				byte[] subArray = d[item3.Start..item3.End];
				int num10 = item3.BodyStart - item3.Start;
				BitConverter.GetBytes((ushort)num9).CopyTo(subArray, num10 + place2.CharOffset);
				memoryStream2.Write(subArray);
			}
			else if (!dropOthers || place2 == null || !place2.HasChar)
			{
				memoryStream2.Write(d, item3.Start, item3.End - item3.Start);
			}
		}
		int frames = MgSwf.U16(d, tag.BodyStart + 2);
		byte[] item = SpriteTag(tag.SpriteId(d), frames, memoryStream2.ToArray());
		return Splice(d, new List<(int, int, byte[])>
		{
			(tag.Start, tag.Start, memoryStream.ToArray()),
			(tag.Start, tag.End, item)
		});
	}

	internal static List<int> ShapeBitmapRefs(byte[] d, MgSwf.Tag t)
	{
		int ver = t.Code switch
		{
			2 => 1, 
			22 => 2, 
			32 => 3, 
			83 => 4, 
			_ => 0, 
		};
		List<int> res = new List<int>();
		if (ver == 0)
		{
			return res;
		}
		int end = t.BodyEnd;
		int num = SkipRect(d, t.BodyStart + 2);
		if (ver == 4)
		{
			num = SkipRect(d, num);
			num++;
		}
		num = Styles(num);
		MgSwf.BitReader bitReader = new MgSwf.BitReader(d, num);
		int n = bitReader.ReadUB(4);
		int n2 = bitReader.ReadUB(4);
		while (bitReader.BytePos < end)
		{
			if (bitReader.ReadUB(1) == 0)
			{
				int num2 = bitReader.ReadUB(5);
				if (num2 == 0)
				{
					break;
				}
				if ((num2 & 1) != 0)
				{
					int n3 = bitReader.ReadUB(5);
					bitReader.ReadSB(n3);
					bitReader.ReadSB(n3);
				}
				if ((num2 & 2) != 0)
				{
					bitReader.ReadUB(n);
				}
				if ((num2 & 4) != 0)
				{
					bitReader.ReadUB(n);
				}
				if ((num2 & 8) != 0)
				{
					bitReader.ReadUB(n2);
				}
				if ((num2 & 0x10) != 0 && ver >= 2)
				{
					int pos = Styles(bitReader.AlignedPos);
					bitReader = new MgSwf.BitReader(d, pos);
					n = bitReader.ReadUB(4);
					n2 = bitReader.ReadUB(4);
				}
			}
			else if (bitReader.ReadUB(1) == 1)
			{
				int n4 = bitReader.ReadUB(4) + 2;
				if (bitReader.ReadUB(1) == 1)
				{
					bitReader.ReadSB(n4);
					bitReader.ReadSB(n4);
				}
				else
				{
					bitReader.ReadUB(1);
					bitReader.ReadSB(n4);
				}
			}
			else
			{
				int n5 = bitReader.ReadUB(4) + 2;
				bitReader.ReadSB(n5);
				bitReader.ReadSB(n5);
				bitReader.ReadSB(n5);
				bitReader.ReadSB(n5);
			}
		}
		return res;
		int Fill(int q)
		{
			int num3 = d[q++];
			bool flag;
			switch (num3)
			{
			case 0:
				return q + ((ver >= 3) ? 4 : 3);
			case 16:
			case 18:
			case 19:
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				q = MgSwf.SkipMatrix(d, q);
				int num4 = d[q++] & 0xF;
				q += num4 * ((ver >= 3) ? 5 : 4);
				if (num3 == 19)
				{
					q += 2;
				}
				return q;
			}
			if (num3 >= 64 && num3 <= 67)
			{
				res.Add(q);
				return MgSwf.SkipMatrix(d, q + 2);
			}
			throw new InvalidOperationException(Loc.T("error.minimap.unknownFillStyle", ("type", num3.ToString("X2"))));
		}
		int Styles(int q)
		{
			int num3 = d[q++];
			if (num3 == 255 && ver >= 2)
			{
				num3 = MgSwf.U16(d, q);
				q += 2;
			}
			for (int i = 0; i < num3; i++)
			{
				q = Fill(q);
			}
			int num4 = d[q++];
			if (num4 == 255 && ver >= 2)
			{
				num4 = MgSwf.U16(d, q);
				q += 2;
			}
			for (int j = 0; j < num4; j++)
			{
				if (ver <= 2)
				{
					q += 5;
				}
				else if (ver == 3)
				{
					q += 6;
				}
				else
				{
					q += 2;
					byte b = d[q];
					q += 2;
					int num5 = (b >> 4) & 3;
					bool flag = ((b >> 3) & 1) == 1;
					if (num5 == 2)
					{
						q += 2;
					}
					q = (flag ? Fill(q) : (q + 4));
				}
			}
			if (q > end)
			{
				throw new InvalidOperationException(Loc.T("error.minimap.shapeStylesPastTag"));
			}
			return q;
		}
	}

	private static int SkipRect(byte[] d, int p)
	{
		int num = d[p] >> 3;
		return p + (5 + 4 * num + 7) / 8;
	}

	private static int? DefId(byte[] d, MgSwf.Tag t)
	{
		if (t.BodyEnd - t.BodyStart < 2)
		{
			return null;
		}
		bool flag = t.Code == 39 || MgSwf.IsDefineWithId(t.Code);
		if (!flag)
		{
			int code = t.Code;
			bool flag2 = ((code == 1001 || (uint)(code - 1008) <= 1u) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return MgSwf.U16(d, t.BodyStart);
		}
		return null;
	}

	private static int EditTextFontOffset(byte[] d, MgSwf.Tag t)
	{
		int num = SkipRect(d, t.BodyStart + 2);
		byte b = d[num];
		num += 2;
		if ((b & 1) == 0)
		{
			return -1;
		}
		return num;
	}

	internal static List<MgSwf.Tag> Closure(byte[] d, List<MgSwf.Tag> top, int rootId)
	{
		Dictionary<int, MgSwf.Tag> byId = new Dictionary<int, MgSwf.Tag>();
		foreach (MgSwf.Tag item in top)
		{
			int? num = DefId(d, item);
			if (num.HasValue)
			{
				int valueOrDefault = num.GetValueOrDefault();
				if (!byId.ContainsKey(valueOrDefault))
				{
					byId[valueOrDefault] = item;
				}
			}
		}
		HashSet<int> need = new HashSet<int>();
		Queue<int> queue = new Queue<int>();
		queue.Enqueue(rootId);
		while (queue.Count > 0)
		{
			int num2 = queue.Dequeue();
			if (!need.Add(num2) || !byId.TryGetValue(num2, out var value))
			{
				continue;
			}
			int code = value.Code;
			if ((code == 11 || code == 33) ? true : false)
			{
				throw new InvalidOperationException(Loc.T("error.minimap.staticTextUnsupported"));
			}
			IEnumerable<int> enumerable = Enumerable.Empty<int>();
			if (value.Code == 39)
			{
				List<int> list = new List<int>();
				foreach (MgSwf.Tag item2 in MgSwf.Walk(d, value.BodyStart + 4, value.BodyEnd))
				{
					code = item2.Code;
					if ((code == 26 || code == 70) ? true : false)
					{
						Place place = ParsePlace(d, item2);
						if (place != null && place.HasChar && place.CharId > 0)
						{
							list.Add(place.CharId);
						}
					}
					else if (item2.Code == 4 && item2.BodyEnd - item2.BodyStart >= 2)
					{
						list.Add(MgSwf.U16(d, item2.BodyStart));
					}
				}
				enumerable = list;
			}
			else
			{
				bool flag;
				switch (value.Code)
				{
				case 2:
				case 22:
				case 32:
				case 83:
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				if (flag)
				{
					enumerable = from v in ((IEnumerable<int>)ShapeBitmapRefs(d, value)).Select((Func<int, int>)((int o) => MgSwf.U16(d, o)))
						where v != 65535
						select v;
				}
				else if (value.Code == 37)
				{
					int num3 = EditTextFontOffset(d, value);
					if (num3 > 0)
					{
						enumerable = new int[1] { MgSwf.U16(d, num3) };
					}
				}
				else if (value.Code == 1008 && value.BodyEnd - value.BodyStart >= 4)
				{
					enumerable = new int[1] { MgSwf.U16(d, value.BodyStart + 2) };
				}
			}
			foreach (int item3 in enumerable)
			{
				if (!need.Contains(item3))
				{
					queue.Enqueue(item3);
				}
			}
		}
		HashSet<int> fonts = need.Where((int id) =>
		{
			bool flag2 = byId.TryGetValue(id, out var value2);
			if (flag2)
			{
				int code2 = value2.Code;
				bool flag3 = ((code2 == 10 || code2 == 48 || code2 == 75) ? true : false);
				flag2 = flag3;
			}
			return flag2;
		}).ToHashSet();
		return top.Where((MgSwf.Tag t) =>
		{
			int? num4 = DefId(d, t);
			int num5;
			if (num4.HasValue)
			{
				int valueOrDefault2 = num4.GetValueOrDefault();
				if (need.Contains(valueOrDefault2))
				{
					num5 = ((byId[valueOrDefault2].Start == t.Start) ? 1 : 0);
					goto IL_0048;
				}
			}
			num5 = 0;
			goto IL_0048;
			IL_0048:
			bool flag2 = (byte)num5 != 0;
			if (!flag2)
			{
				bool flag3;
				switch (t.Code)
				{
				case 13:
				case 62:
				case 73:
				case 88:
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				flag2 = flag3 && t.BodyEnd - t.BodyStart >= 2 && fonts.Contains(MgSwf.U16(d, t.BodyStart));
			}
			return flag2;
		}).ToList();
	}

	private static string? ExternalImageName(byte[] d, MgSwf.Tag t)
	{
		if (t.Code != 1009 || t.BodyEnd - t.BodyStart < 11)
		{
			return null;
		}
		int num = t.BodyStart + 10;
		int num2 = d[num++];
		if (num + num2 > t.BodyEnd)
		{
			return null;
		}
		return Encoding.ASCII.GetString(d, num, num2);
	}

	private static byte[] RemapTag(byte[] src, MgSwf.Tag t, Func<int, int> map, int? forceId = null)
	{
		byte[] bytes = src[t.Start..t.End];
		int hdr = t.BodyStart - t.Start;
		bool flag;
		if (t.Code == 39)
		{
			using (MemoryStream memoryStream = new MemoryStream())
			{
				int id = forceId ?? map(t.SpriteId(src));
				foreach (MgSwf.Tag item in MgSwf.Walk(src, t.BodyStart + 4, t.BodyEnd))
				{
					byte[] subArray = src[item.Start..item.End];
					int num = item.BodyStart - item.Start;
					int code = item.Code;
					if ((code == 26 || code == 70) ? true : false)
					{
						Place place = ParsePlace(src, item);
						if (place != null && place.HasChar && place.CharOffset >= 0)
						{
							BitConverter.GetBytes((ushort)map(place.CharId)).CopyTo(subArray, num + place.CharOffset);
						}
					}
					else
					{
						code = item.Code;
						flag = (uint)(code - 4) <= 1u;
						if (flag && item.BodyEnd - item.BodyStart >= 2)
						{
							BitConverter.GetBytes((ushort)map(MgSwf.U16(src, item.BodyStart))).CopyTo(subArray, num);
						}
					}
					memoryStream.Write(subArray);
				}
				return SpriteTag(id, MgSwf.U16(src, t.BodyStart + 2), memoryStream.ToArray());
			}
		}
		if (t.Code == 1009)
		{
			int arg = (int)BitConverter.ToUInt32(src, t.BodyStart);
			BitConverter.GetBytes((uint)map(arg)).CopyTo(bytes, hdr);
			return bytes;
		}
		switch (t.Code)
		{
		case 13:
		case 62:
		case 73:
		case 88:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			W(0);
			return bytes;
		}
		if (DefId(src, t).HasValue)
		{
			W(0);
		}
		switch (t.Code)
		{
		case 2:
		case 22:
		case 32:
		case 83:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			foreach (int item2 in ShapeBitmapRefs(src, t))
			{
				int num2 = MgSwf.U16(src, item2);
				if (num2 != 65535)
				{
					BitConverter.GetBytes((ushort)map(num2)).CopyTo(bytes, hdr + (item2 - t.BodyStart));
				}
			}
		}
		if (t.Code == 37)
		{
			int num3 = EditTextFontOffset(src, t);
			if (num3 > 0)
			{
				W(num3 - t.BodyStart);
			}
		}
		if (t.Code == 1008)
		{
			W(2);
		}
		return bytes;
		void W(int off)
		{
			int arg2 = MgSwf.U16(src, t.BodyStart + off);
			BitConverter.GetBytes((ushort)map(arg2)).CopyTo(bytes, hdr + off);
		}
	}

	public static byte[] Transplant(byte[] d, IReadOnlyList<string> targetExports, byte[] src, string srcExport)
	{
		src = Decompress(src);
		List<MgSwf.Tag> list = MgSwf.WalkTop(d, out var tagStart);
		List<MgSwf.Tag> list2 = new List<MgSwf.Tag>();
		foreach (string targetExport in targetExports)
		{
			if (MgSwf.ExportId(d, list, targetExport).HasValue)
			{
				list2.Add(SpriteByExport(d, list, targetExport));
			}
		}
		if (list2.Count == 0)
		{
			return d;
		}
		List<MgSwf.Tag> top = MgSwf.WalkTop(src, out tagStart);
		int rootId = MgSwf.ExportId(src, top, srcExport) ?? throw new InvalidOperationException(Loc.T("error.minimap.packMissingExport", ("export", srcExport)));
		List<MgSwf.Tag> list3 = Closure(src, top, rootId);
		MgSwf.Tag t = list3.FirstOrDefault((MgSwf.Tag tag2) => tag2.Code == 39 && tag2.SpriteId(src) == rootId);
		if (t.End == 0)
		{
			throw new InvalidOperationException(Loc.T("error.minimap.packSymbolNotSprite"));
		}
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		foreach (MgSwf.Tag item in list)
		{
			string text = ExternalImageName(d, item);
			if (text != null && !dictionary.ContainsKey(text))
			{
				dictionary[text] = (int)BitConverter.ToUInt32(d, item.BodyStart);
			}
		}
		int num = MaxId(d, list) + 1;
		Dictionary<int, int> map = new Dictionary<int, int>();
		List<MgSwf.Tag> list4 = new List<MgSwf.Tag>();
		foreach (MgSwf.Tag item2 in list3)
		{
			if (item2.Start == t.Start)
			{
				continue;
			}
			bool flag;
			switch (item2.Code)
			{
			case 13:
			case 62:
			case 73:
			case 88:
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				list4.Add(item2);
				continue;
			}
			int value = DefId(src, item2).Value;
			if (item2.Code == 1009)
			{
				string text2 = ExternalImageName(src, item2);
				if (text2 != null && dictionary.TryGetValue(text2, out var value2))
				{
					map[value] = value2;
					continue;
				}
			}
			map[value] = num++;
			list4.Add(item2);
		}
		if (num >= 65535)
		{
			throw new InvalidOperationException(Loc.T("error.minimap.outOfIds"));
		}
		using (MemoryStream memoryStream = new MemoryStream())
		{
			foreach (MgSwf.Tag item3 in list4)
			{
				memoryStream.Write(RemapTag(src, item3, Map));
			}
			List<(int, int, byte[])> list5 = new List<(int, int, byte[])>();
			MgSwf.Tag tag = list2.OrderBy((MgSwf.Tag tag2) => tag2.Start).First();
			list5.Add((tag.Start, tag.Start, memoryStream.ToArray()));
			foreach (MgSwf.Tag item4 in from tag2 in list2
				group tag2 by tag2.Start into g
				select g.First())
			{
				list5.Add((item4.Start, item4.End, RemapTag(src, t, Map, item4.SpriteId(d))));
			}
			return Splice(d, list5);
		}
		int Map(int v)
		{
			if (!map.TryGetValue(v, out var value3))
			{
				return v;
			}
			return value3;
		}
	}

	public static byte[]? ExtractBundle(byte[] gfx, IEnumerable<string> exports)
	{
		byte[] array = Decompress(gfx);
		List<MgSwf.Tag> list = MgSwf.WalkTop(array, out var tagStart);
		SortedDictionary<int, MgSwf.Tag> sortedDictionary = new SortedDictionary<int, MgSwf.Tag>();
		List<(int, string)> list2 = new List<(int, string)>();
		foreach (string item in exports.Distinct())
		{
			int? num = MgSwf.ExportId(array, list, item);
			if (!num.HasValue)
			{
				continue;
			}
			list2.Add((num.Value, item));
			foreach (MgSwf.Tag item2 in Closure(array, list, num.Value))
			{
				sortedDictionary[item2.Start] = item2;
			}
		}
		if (list2.Count == 0)
		{
			return null;
		}
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(array, 0, tagStart);
		foreach (MgSwf.Tag item3 in list)
		{
			if (item3.Code == 1000)
			{
				memoryStream.Write(array, item3.Start, item3.End - item3.Start);
				break;
			}
		}
		foreach (MgSwf.Tag value in sortedDictionary.Values)
		{
			memoryStream.Write(array, value.Start, value.End - value.Start);
		}
		memoryStream.Write(ExportTag(list2));
		memoryStream.Write(new byte[4] { 64, 0, 0, 0 });
		byte[] array2 = memoryStream.ToArray();
		array2[0] = 71;
		array2[1] = 70;
		array2[2] = 88;
		BitConverter.GetBytes((uint)array2.Length).CopyTo(array2, 4);
		BitConverter.GetBytes((ushort)1).CopyTo(array2, tagStart - 2);
		return array2;
	}

	private static byte[] ExportTag(List<(int Id, string Name)> names)
	{
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(BitConverter.GetBytes((ushort)names.Count));
		foreach (var (num, s) in names)
		{
			memoryStream.Write(BitConverter.GetBytes((ushort)num));
			memoryStream.Write(Encoding.ASCII.GetBytes(s));
			memoryStream.WriteByte(0);
		}
		byte[] array = memoryStream.ToArray();
		using MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(MgSwf.TagHeader(56, array.Length));
		memoryStream2.Write(array);
		return memoryStream2.ToArray();
	}

	public static string? Fingerprint(byte[] gfx, string export)
	{
		try
		{
			byte[] d = Decompress(gfx);
			List<MgSwf.Tag> top = MgSwf.WalkTop(d, out var _);
			int? num = MgSwf.ExportId(d, top, export);
			if (!num.HasValue)
			{
				return null;
			}
			return FingerprintIn(d, top, num.Value);
		}
		catch
		{
			return null;
		}
	}

	internal static string? FingerprintIn(byte[] d, List<MgSwf.Tag> top, int id)
	{
		try
		{
			List<MgSwf.Tag> list = Closure(d, top, id);
			Dictionary<int, int> map = new Dictionary<int, int>();
			int num = 1;
			foreach (MgSwf.Tag item in list)
			{
				int? num2 = DefId(d, item);
				if (num2.HasValue)
				{
					int valueOrDefault = num2.GetValueOrDefault();
					if (!map.ContainsKey(valueOrDefault))
					{
						map[valueOrDefault] = num++;
					}
				}
			}
			using SHA1 sHA = SHA1.Create();
			using MemoryStream memoryStream = new MemoryStream();
			foreach (MgSwf.Tag item2 in list)
			{
				if (item2.Code == 1009)
				{
					memoryStream.Write(Encoding.ASCII.GetBytes("ext:" + ExternalImageName(d, item2)));
					continue;
				}
				memoryStream.Write(RemapTag(d, item2, (int v) => (!map.TryGetValue(v, out var value)) ? v : value));
			}
			return Convert.ToHexString(sHA.ComputeHash(memoryStream.ToArray())).ToLowerInvariant();
		}
		catch
		{
			return null;
		}
	}

	public static (string? Arrow, string? Group, string? Pointer) Fingerprints(byte[] gfx)
	{
		string? item = Fingerprint(gfx, "radar_centre") ?? Fingerprint(gfx, "radar_centre_stroke");
		List<string> source = GroupExports.Select((string e) => Fingerprint(gfx, e)).ToList();
		string item2 = (source.All((string p) => p == null) ? null : string.Join("|", source.Select((string p) => p ?? "-")));
		return (Arrow: item, Group: item2, Pointer: Fingerprint(gfx, "radar_pointer"));
	}

	public static string[] ExternalImagesUsed(byte[] gfx, IEnumerable<string> exports)
	{
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
		byte[] d = Decompress(gfx);
		List<MgSwf.Tag> top = MgSwf.WalkTop(d, out var _);
		foreach (string item in exports.Distinct())
		{
			int? num = MgSwf.ExportId(d, top, item);
			if (!num.HasValue)
			{
				continue;
			}
			List<MgSwf.Tag> list;
			try
			{
				list = Closure(d, top, num.Value);
			}
			catch
			{
				continue;
			}
			foreach (MgSwf.Tag item2 in list)
			{
				if (item2.Code == 1009)
				{
					sortedSet.Add(ExternalImageName(d, item2) ?? "?");
				}
			}
		}
		return sortedSet.ToArray();
	}

	internal static string F(double v)
	{
		return v.ToString("0.###", CultureInfo.InvariantCulture);
	}

	public static double GlowExtent(double g)
	{
		return 1.0 + 2.5 * Math.Clamp(g, 0.0, 1.0);
	}

	public static double ArrowGlowAlpha(double g)
	{
		return 0.012 + 0.045 * Math.Clamp(g, 0.0, 1.0);
	}

	public static double GroupGlowPeak(double g)
	{
		return 0.08 + 0.42 * Math.Clamp(g, 0.0, 1.0);
	}

	public static List<HaloCopy> HaloCopies(MarkerFx? fx, bool group = false)
	{
		List<HaloCopy> res = new List<HaloCopy>();
		if ((object)fx == null)
		{
			return res;
		}
		double num = ((fx.OutlineColor != null && fx.OutlineWidth > 0.05) ? Math.Min(3.0, fx.OutlineWidth) : 0.0);
		string glowColor = fx.GlowColor;
		if (glowColor != null && fx.GlowStrength > 0.02)
		{
			double g = Math.Clamp(fx.GlowStrength, 0.0, 1.0);
			double num2 = GlowExtent(g);
			if (group)
			{
				double num3 = GroupGlowPeak(g);
				for (int num4 = 6; num4 >= 1; num4--)
				{
					res.Add(new HaloCopy(0.0, 0.0, glowColor, num3 * (double)(6 - num4 + 1) / 6.0, 1.0 + (num + num2 * (double)num4 / 6.0) / 6.5));
				}
			}
			else
			{
				double alpha = ArrowGlowAlpha(g);
				for (int num5 = 4; num5 >= 1; num5--)
				{
					Ring(num + num2 * (double)num5 / 4.0, 16, (double)(num5 % 2) * 0.5, glowColor, alpha);
				}
			}
		}
		if (num > 0.0)
		{
			if (num > 1.2)
			{
				Ring(num / 2.0, 8, 0.5, fx.OutlineColor, 1.0);
			}
			Ring(num, 16, 0.0, fx.OutlineColor, 1.0);
		}
		return res;
		void Ring(double r, int dirs, double phase, string color, double alpha2)
		{
			for (int i = 0; i < dirs; i++)
			{
				double num6 = Math.PI * 2.0 * ((double)i + phase) / (double)dirs;
				res.Add(new HaloCopy(r * Math.Cos(num6), r * Math.Sin(num6), color, alpha2));
			}
		}
	}

	internal static double Reach(IReadOnlyList<HaloCopy> copies, double perUnit, double artRadius)
	{
		if (copies.Count != 0)
		{
			return copies.Max((HaloCopy c) => Math.Sqrt(c.Dx * c.Dx + c.Dy * c.Dy) * perUnit + Math.Max(0.0, c.Scale - 1.0) * artRadius);
		}
		return 0.0;
	}

	internal static byte[] TintPixels(byte[] rgba, string? tint, string tintMode)
	{
		byte[] array = (byte[])rgba.Clone();
		if (tint == null)
		{
			return array;
		}
		(int R, int G, int B) tuple = MinimapGpsService.Rgb(tint);
		int item = tuple.R;
		int item2 = tuple.G;
		int item3 = tuple.B;
		bool flag = tintMode == "solid";
		for (int i = 0; i < array.Length; i += 4)
		{
			if (flag)
			{
				array[i] = (byte)item;
				array[i + 1] = (byte)item2;
				array[i + 2] = (byte)item3;
			}
			else
			{
				array[i] = (byte)Math.Round((double)(array[i] * item) / 255.0);
				array[i + 1] = (byte)Math.Round((double)(array[i + 1] * item2) / 255.0);
				array[i + 2] = (byte)Math.Round((double)(array[i + 2] * item3) / 255.0);
			}
		}
		return array;
	}

	internal static (int W, int H, byte[] Rgba, int Pad) BakeHalo(int w, int h, byte[] rgba, MarkerFx fx, double pxPerUnit, double? originX = null, double? originY = null)
	{
		if (w <= 0 || h <= 0 || rgba.Length != w * h * 4)
		{
			throw new InvalidOperationException(Loc.T("error.minimap.imageEmpty"));
		}
		return BakeCopies(w, h, TintPixels(rgba, fx.Tint, fx.TintMode), HaloCopies(fx), pxPerUnit, originX ?? ((double)w / 2.0), originY ?? ((double)h / 2.0));
	}

	internal static (int W, int H, byte[] Rgba, int Pad) BakeCopies(int w, int h, byte[] art, IReadOnlyList<HaloCopy> copies, double pxPerUnit, double ox0, double oy0)
	{
		if (copies.Count == 0)
		{
			return (W: w, H: h, Rgba: art, Pad: 0);
		}
		if (!double.IsFinite(pxPerUnit) || pxPerUnit <= 0.0)
		{
			pxPerUnit = 1.0;
		}
		double num = Reach(copies, pxPerUnit, Corner(w, h, ox0, oy0));
		double num2 = 1.0;
		while (num2 > 0.05 && (double)Math.Max(w, h) * num2 + 2.0 * (num * num2 + 2.0) > 512.0)
		{
			num2 *= 0.85;
		}
		if (num2 < 1.0)
		{
			int num3 = Math.Max(1, (int)Math.Round((double)w * num2));
			int num4 = Math.Max(1, (int)Math.Round((double)h * num2));
			art = new ShotImage(w, h, art).Resize(num3, num4).Px;
			double num5 = (double)num3 / (double)w;
			double num6 = (double)num4 / (double)h;
			ox0 *= num5;
			oy0 *= num6;
			w = num3;
			h = num4;
			pxPerUnit *= Math.Min(num5, num6);
			num = Reach(copies, pxPerUnit, Corner(w, h, ox0, oy0));
		}
		int num7 = (int)Math.Ceiling(num) + 2;
		int num8 = w + 2 * num7;
		int num9 = h + 2 * num7;
		float[] array = new float[num8 * num9 * 4];
		foreach (HaloCopy copy in copies)
		{
			(int R, int G, int B) tuple = MinimapGpsService.Rgb(copy.Color);
			int item = tuple.R;
			int item2 = tuple.G;
			int item3 = tuple.B;
			float num10 = (float)item / 255f;
			float num11 = (float)item2 / 255f;
			float num12 = (float)item3 / 255f;
			float num13 = (float)Math.Clamp(copy.Alpha, 0.0, 1.0);
			double num14 = ((copy.Scale > 0.0) ? copy.Scale : 1.0);
			double num15 = (double)num7 + ox0 * (1.0 - num14) + copy.Dx * pxPerUnit;
			double num16 = (double)num7 + oy0 * (1.0 - num14) + copy.Dy * pxPerUnit;
			int num17 = Math.Max(0, (int)Math.Floor(num15) - 1);
			int num18 = Math.Min(num8, (int)Math.Ceiling(num15 + (double)w * num14) + 1);
			int num19 = Math.Max(0, (int)Math.Floor(num16) - 1);
			int num20 = Math.Min(num9, (int)Math.Ceiling(num16 + (double)h * num14) + 1);
			for (int i = num19; i < num20; i++)
			{
				for (int j = num17; j < num18; j++)
				{
					float num21 = A(((double)j + 0.5 - num15) / num14, ((double)i + 0.5 - num16) / num14) * num13;
					if (!(num21 <= 0f))
					{
						int num22 = (i * num8 + j) * 4;
						float num23 = 1f - num21;
						array[num22] = num10 * num21 + array[num22] * num23;
						array[num22 + 1] = num11 * num21 + array[num22 + 1] * num23;
						array[num22 + 2] = num12 * num21 + array[num22 + 2] * num23;
						array[num22 + 3] = num21 + array[num22 + 3] * num23;
					}
				}
			}
		}
		for (int k = 0; k < h; k++)
		{
			for (int l = 0; l < w; l++)
			{
				int num24 = (k * w + l) * 4;
				float num25 = (float)(int)art[num24 + 3] / 255f;
				if (!(num25 <= 0f))
				{
					int num26 = ((k + num7) * num8 + l + num7) * 4;
					float num27 = 1f - num25;
					array[num26] = (float)(int)art[num24] / 255f * num25 + array[num26] * num27;
					array[num26 + 1] = (float)(int)art[num24 + 1] / 255f * num25 + array[num26 + 1] * num27;
					array[num26 + 2] = (float)(int)art[num24 + 2] / 255f * num25 + array[num26 + 2] * num27;
					array[num26 + 3] = num25 + array[num26 + 3] * num27;
				}
			}
		}
		byte[] array2 = new byte[num8 * num9 * 4];
		for (int m = 0; m < array2.Length; m += 4)
		{
			float num28 = array[m + 3];
			if (!(num28 <= 0.0019607844f))
			{
				array2[m] = (byte)Math.Clamp(Math.Round(array[m] / num28 * 255f), 0.0, 255.0);
				array2[m + 1] = (byte)Math.Clamp(Math.Round(array[m + 1] / num28 * 255f), 0.0, 255.0);
				array2[m + 2] = (byte)Math.Clamp(Math.Round(array[m + 2] / num28 * 255f), 0.0, 255.0);
				array2[m + 3] = (byte)Math.Clamp(Math.Round(num28 * 255f), 0.0, 255.0);
			}
		}
		return (W: num8, H: num9, Rgba: array2, Pad: num7);
		float A(double x, double y)
		{
			x -= 0.5;
			y -= 0.5;
			int num29 = (int)Math.Floor(x);
			int num30 = (int)Math.Floor(y);
			double num31 = x - (double)num29;
			double num32 = y - (double)num30;
			return (float)(((double)At(num29, num30) * (1.0 - num31) + (double)At(num29 + 1, num30) * num31) * (1.0 - num32) + ((double)At(num29, num30 + 1) * (1.0 - num31) + (double)At(num29 + 1, num30 + 1) * num31) * num32);
		}
		float At(int xx, int yy)
		{
			if (xx >= 0 && yy >= 0 && xx < w && yy < h)
			{
				return (float)(int)art[(yy * w + xx) * 4 + 3] / 255f;
			}
			return 0f;
		}
		static double Corner(int ww, int hh, double num29, double num30)
		{
			return Math.Sqrt(Math.Pow(Math.Max(num29, (double)ww - num29), 2.0) + Math.Pow(Math.Max(num30, (double)hh - num30), 2.0));
		}
	}

	internal static byte[] ReplaceArrowArtBaked(byte[] d, IReadOnlyList<string> targets, (int W, int H, byte[] Rgba) img, MarkerFx fx)
	{
		List<MgSwf.Tag> top = MgSwf.WalkTop(d, out var _);
		MgSwf.Tag? tag = null;
		foreach (string target in targets)
		{
			if (MgSwf.ExportId(d, top, target).HasValue)
			{
				tag = SpriteByExport(d, top, target);
				break;
			}
		}
		if (!tag.HasValue)
		{
			throw new InvalidOperationException(Loc.T("error.minimap.linkageNotFound"));
		}
		(int, int, int, int) tuple = MgSwf.SpriteContentRect(d, tag.Value, MgSwf.IndexShapeBounds(d, top), MgSwf.IndexSprites(d, top), new Dictionary<int, (int, int, int, int)?>(), 0) ?? (-160, -160, 160, 160);
		double num = Math.Max(20, tuple.Item3 - tuple.Item1);
		double num2 = Math.Min(val2: (double)Math.Max(20, tuple.Item4 - tuple.Item2) / (double)img.H, val1: num / (double)img.W);
		double num3 = (double)(tuple.Item1 + tuple.Item3) / 2.0;
		double num4 = (double)(tuple.Item2 + tuple.Item4) / 2.0;
		(int, int, byte[], int) tuple2 = BakeHalo(img.W, img.H, img.Rgba, fx, 20.0 / num2, (double)img.W / 2.0 - num3 / num2, (double)img.H / 2.0 - num4 / num2);
		byte[]? array = MinimapBlipArtService.ReplaceBlipArt(d, targets, tuple2.Item1, tuple2.Item2, tuple2.Item3, out string error, out int replaced, tuple2.Item4);
		if (array == null || replaced == 0)
		{
			throw new InvalidOperationException(error ?? Loc.T("error.minimap.linkageNotFound"));
		}
		return array;
	}

	internal static byte[] AddHalo(byte[] d, string export, IReadOnlyList<HaloCopy> copies, double size)
	{
		if (copies.Count == 0)
		{
			return d;
		}
		List<MgSwf.Tag> top = MgSwf.WalkTop(d, out var tagStart);
		if (!MgSwf.ExportId(d, top, export).HasValue)
		{
			return d;
		}
		MgSwf.Tag tag = SpriteByExport(d, top, export);
		int frames = MgSwf.U16(d, tag.BodyStart + 2);
		List<MgSwf.Tag> list = MgSwf.Walk(d, tag.BodyStart + 4, tag.BodyEnd);
		int num = 0;
		foreach (MgSwf.Tag item4 in list)
		{
			int num2 = item4.BodyEnd - item4.BodyStart;
			tagStart = item4.Code;
			if ((tagStart == 26 || tagStart == 70) ? true : false)
			{
				Place place = ParsePlace(d, item4);
				if (place != null)
				{
					num = Math.Max(num, Math.Max(place.Depth, place.ClipDepth.GetValueOrDefault()));
					continue;
				}
			}
			tagStart = item4.Code;
			bool flag = (uint)(tagStart - 4) <= 1u;
			if (flag && num2 >= 4)
			{
				num = Math.Max(num, MgSwf.U16(d, item4.BodyStart + 2));
			}
			else if (item4.Code == 28 && num2 >= 2)
			{
				num = Math.Max(num, MgSwf.U16(d, item4.BodyStart));
			}
		}
		if (num == 0)
		{
			return d;
		}
		int count = copies.Count;
		int lift = count * num;
		if ((long)(count + 1) * (long)num > 65535)
		{
			throw new InvalidOperationException(Loc.T("error.minimap.outOfIds"));
		}
		Affine[] array = new Affine[count];
		(int, int, int, int)[] array2 = new (int, int, int, int)[count];
		for (int i = 0; i < count; i++)
		{
			HaloCopy haloCopy = copies[i];
			var (item, item2, item3) = MinimapGpsService.Rgb(haloCopy.Color);
			array[i] = Affine.Translate(Math.Round(haloCopy.Dx * size * 20.0), Math.Round(haloCopy.Dy * size * 20.0)).Then(Affine.Scale((haloCopy.Scale > 0.0) ? haloCopy.Scale : 1.0));
			array2[i] = (item, item2, item3, (int)Math.Round(Math.Clamp(haloCopy.Alpha, 0.0, 1.0) * 256.0));
		}
		using (MemoryStream memoryStream = new MemoryStream())
		{
			foreach (MgSwf.Tag item5 in list)
			{
				MgSwf.Tag st = item5;
				byte[] bytes = d[st.Start..st.End];
				int hb = st.BodyStart - st.Start;
				int len = st.BodyEnd - st.BodyStart;
				switch (st.Code)
				{
				case 26:
				case 70:
				{
					Place place2 = ParsePlace(d, st);
					if (place2 == null)
					{
						break;
					}
					bool flag2 = place2.HasChar && !place2.Move;
					bool flag3 = place2.HasChar || place2.Move;
					int num3 = 0;
					int? clipDepth;
					while (flag3 && num3 < count)
					{
						(int, int, int, int) tuple2 = array2[num3];
						Place place3 = new Place
						{
							Code = 26,
							F1 = (place2.F1 & 3),
							Depth = num3 * num + place2.Depth,
							CharId = place2.CharId,
							Ratio = place2.Ratio
						};
						clipDepth = place2.ClipDepth;
						int? clipDepth2;
						if (clipDepth.HasValue)
						{
							int valueOrDefault = clipDepth.GetValueOrDefault();
							clipDepth2 = num3 * num + valueOrDefault;
						}
						else
						{
							clipDepth2 = null;
						}
						place3.ClipDepth = clipDepth2;
						Place place4 = place3;
						Affine? m = place2.M;
						if (m.HasValue)
						{
							Affine valueOrDefault2 = m.GetValueOrDefault();
							place4.M = array[num3].Then(valueOrDefault2);
						}
						else if (flag2)
						{
							place4.M = array[num3];
						}
						int[] cxMult = place2.CxMult;
						if (cxMult != null)
						{
							place4.CxMult = new int[4]
							{
								0,
								0,
								0,
								(int)Math.Round((double)(cxMult[3] * tuple2.Item4) / 256.0)
							};
							place4.CxAdd = new int[4]
							{
								tuple2.Item1,
								tuple2.Item2,
								tuple2.Item3,
								(int)Math.Round((double)(place2.CxAdd[3] * tuple2.Item4) / 256.0)
							};
						}
						else if (flag2)
						{
							place4.CxMult = new int[4] { 0, 0, 0, tuple2.Item4 };
							place4.CxAdd = new int[4] { tuple2.Item1, tuple2.Item2, tuple2.Item3, 0 };
						}
						memoryStream.Write(WritePlace(place4));
						num3++;
					}
					clipDepth = place2.ClipDepth;
					if (clipDepth.HasValue)
					{
						int valueOrDefault3 = clipDepth.GetValueOrDefault();
						place2.Depth += lift;
						place2.ClipDepth = valueOrDefault3 + lift;
						bytes = WritePlace(place2);
					}
					else
					{
						Lift((st.Code != 70) ? 1 : 2);
					}
					break;
				}
				case 28:
					if (len >= 2)
					{
						for (int j = 0; j < count; j++)
						{
							memoryStream.Write(Remove(j * num + MgSwf.U16(d, st.BodyStart)));
						}
						Lift(0);
					}
					break;
				case 5:
					if (len >= 4)
					{
						for (int k = 0; k < count; k++)
						{
							memoryStream.Write(Remove(k * num + MgSwf.U16(d, st.BodyStart + 2)));
						}
						Lift(2);
					}
					break;
				case 4:
					if (len >= 4)
					{
						Lift(2);
					}
					break;
				}
				memoryStream.Write(bytes);
				void Lift(int off)
				{
					if (off + 2 <= len)
					{
						BitConverter.GetBytes((ushort)(MgSwf.U16(d, st.BodyStart + off) + lift)).CopyTo(bytes, hb + off);
					}
				}
			}
			return Splice(d, new List<(int, int, byte[])> { (tag.Start, tag.End, SpriteTag(tag.SpriteId(d), frames, memoryStream.ToArray())) });
		}
		static byte[] Remove(int depth)
		{
			return ShortTag(28, BitConverter.GetBytes((ushort)depth));
		}
	}
}
