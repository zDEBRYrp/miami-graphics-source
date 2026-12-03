using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.Billboards;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services;

public static class MinimapGpsService
{
	public const string VanillaWaypointHex = "#A44CF2";

	public const string HudColourPath = "common/data/ui/hudcolor.dat";

	public const string SheetName = "blips_texturesheet_ng";

	public static readonly string[] MarkerYtdPaths = new string[2] { "x64/patch/data/cdimages/scaleform_minimap.rpf/minimap.ytd", "x64/data/cdimages/scaleform_minimap.rpf/minimap.ytd" };

	public const int Cell = 64;

	public const int DistanceMaxChars = 16;

	public static readonly string[] Icons = new string[9] { "stock", "pin", "flag", "star", "cross", "heart", "diamond", "target", "custom" };

	private static readonly Regex WaypointLine = new Regex("^(?<name>HUD_COLOUR_WAYPOINT(?<kind>LIGHT|DARK)?)(?<sep>[ \\t]+)(?<rest>[^\\r\\n]*)", RegexOptions.Multiline | RegexOptions.CultureInvariant);

	public static string? NormHex(string? hex)
	{
		if (string.IsNullOrWhiteSpace(hex))
		{
			return null;
		}
		string text = hex.Trim();
		if (!text.StartsWith('#'))
		{
			text = "#" + text;
		}
		if (!Regex.IsMatch(text, "^#[0-9a-fA-F]{6}$"))
		{
			return null;
		}
		return text.ToUpperInvariant();
	}

	public static string? NormWord(string? s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return null;
		}
		StringBuilder stringBuilder = new StringBuilder();
		string text = s.Trim();
		foreach (char c in text)
		{
			bool flag = char.IsControl(c);
			if (!flag)
			{
				bool flag2;
				switch (c)
				{
				case '"':
				case '<':
				case '>':
				case '\\':
				case '~':
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = flag2;
			}
			if (!flag)
			{
				stringBuilder.Append(c);
				if (stringBuilder.Length >= 16)
				{
					break;
				}
			}
		}
		string text2 = stringBuilder.ToString().Trim();
		if (text2.Length != 0)
		{
			return text2;
		}
		return null;
	}

	public static MinimapGps? Normalize(MinimapGps? g)
	{
		if ((object)g == null)
		{
			return null;
		}
		string text = (Enumerable.Contains(Icons, g.MarkerIcon ?? "stock") ? g.MarkerIcon : "stock");
		string text2 = (string.IsNullOrWhiteSpace(g.MarkerPngPath) ? null : g.MarkerPngPath);
		if (text == "custom" && text2 == null)
		{
			text = "stock";
		}
		if (text != "custom")
		{
			text2 = null;
		}
		string text3 = NormHex(g.LineColor);
		string text4 = ((g.LineColorMode == "custom" && text3 != null) ? "custom" : "marker");
		if (text4 != "custom")
		{
			text3 = null;
		}
		double lineWidth = (double.IsFinite(g.LineWidth) ? Math.Clamp(Math.Round(g.LineWidth * 20.0) / 20.0, 0.5, 3.0) : 1.0);
		MinimapGps minimapGps = new MinimapGps(NormHex(g.MarkerColor), text, text2, text4, text3, lineWidth, NormWord(g.DistanceBig), NormWord(g.DistanceSmall), (g.RouteMode == "short") ? "short" : "stock", g.RouteKeepClosed);
		if (!(minimapGps with
		{
			RouteKeepClosed = true
		} == new MinimapGps()))
		{
			return minimapGps;
		}
		return null;
	}

	public static bool GfxRequested(MinimapGps? g)
	{
		MinimapGps minimapGps = Normalize(g);
		if ((object)minimapGps != null)
		{
			if (minimapGps.DistanceBig == null && minimapGps.DistanceSmall == null)
			{
				return LineRequested(minimapGps);
			}
			return true;
		}
		return false;
	}

	public static bool LineRequested(MinimapGps? n)
	{
		if ((object)n != null)
		{
			if (!(n.LineColorMode == "custom"))
			{
				return Math.Abs(n.LineWidth - 1.0) > 0.001;
			}
			return true;
		}
		return false;
	}

	public static bool FilesRequested(MinimapGps? g)
	{
		MinimapGps minimapGps = Normalize(g);
		if ((object)minimapGps != null)
		{
			if (minimapGps.MarkerColor == null && !(minimapGps.MarkerIcon != "stock"))
			{
				return minimapGps.RouteMode == "short";
			}
			return true;
		}
		return false;
	}

	public static (int R, int G, int B) Rgb(string hex)
	{
		string text = hex.TrimStart('#');
		return (R: Convert.ToInt32(text.Substring(0, 2), 16), G: Convert.ToInt32(text.Substring(2, 2), 16), B: Convert.ToInt32(text.Substring(4, 2), 16));
	}

	public static byte[] PatchHudColour(byte[] dat, string hex, out int lines)
	{
		(int, int, int) tuple = Rgb(hex);
		int r = tuple.Item1;
		int g = tuple.Item2;
		int b = tuple.Item3;
		string input = Encoding.Latin1.GetString(dat);
		int count = 0;
		string s = WaypointLine.Replace(input, (Match m) =>
		{
			count++;
			string value = m.Groups["kind"].Value;
			int value2 = r;
			int value3 = g;
			int value4 = b;
			if (value == "LIGHT")
			{
				value2 = (r + 255) / 2;
				value3 = (g + 255) / 2;
				value4 = (b + 255) / 2;
			}
			else if (value == "DARK")
			{
				value2 = r / 2;
				value3 = g / 2;
				value4 = b / 2;
			}
			int value5 = 255;
			List<int> list = (from x in Regex.Matches(m.Groups["rest"].Value, "\\d+")
				select int.Parse(x.Value, CultureInfo.InvariantCulture)).ToList();
			if (m.Groups["rest"].Value.TrimStart().StartsWith("RGBA", StringComparison.OrdinalIgnoreCase) && list.Count >= 4)
			{
				value5 = Math.Clamp(list[3], 0, 255);
			}
			return $"{m.Groups["name"].Value}{m.Groups["sep"].Value}RGBA\t{value2}\t{value3}\t{value4}\t{value5}";
		});
		lines = count;
		return Encoding.Latin1.GetBytes(s);
	}

	public static string? ReadWaypointHex(byte[] dat)
	{
		foreach (Match item in WaypointLine.Matches(Encoding.Latin1.GetString(dat)))
		{
			if (!item.Groups["kind"].Success || item.Groups["kind"].Value.Length <= 0)
			{
				List<int> list = (from x in Regex.Matches(item.Groups["rest"].Value, "\\d+")
					select int.Parse(x.Value, CultureInfo.InvariantCulture)).ToList();
				if (list.Count >= 3)
				{
					return $"#{Math.Clamp(list[0], 0, 255):X2}{Math.Clamp(list[1], 0, 255):X2}{Math.Clamp(list[2], 0, 255):X2}";
				}
				return null;
			}
		}
		return null;
	}

	public static byte[]? RenderMarkerCell(string icon, (int Width, int Height, byte[] Rgba)? picture)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		byte[] array = RenderMarkerCellMg(icon, picture);
		MapsShadow.GpsMarkerCell(icon, picture, array, stopwatch.ElapsedMilliseconds);
		return array;
	}

	private static byte[]? RenderMarkerCellMg(string icon, (int Width, int Height, byte[] Rgba)? picture)
	{
		float[] array;
		float ring;
		if (icon == "custom")
		{
			if (picture.HasValue)
			{
				(int, int, byte[]) valueOrDefault = picture.GetValueOrDefault();
				if (valueOrDefault.Item1 > 0 && valueOrDefault.Item2 > 0 && valueOrDefault.Item3 != null)
				{
					array = PictureCoverage(valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3);
					ring = 3f;
					goto IL_0158;
				}
			}
			return null;
		}
		Func<double, double, bool> func = ShapeOf(icon);
		if (func == null)
		{
			return null;
		}
		array = new float[4096];
		for (int i = 0; i < 64; i++)
		{
			for (int j = 0; j < 64; j++)
			{
				int num = 0;
				for (int k = 0; k < 4; k++)
				{
					for (int l = 0; l < 4; l++)
					{
						double arg = ((double)j + ((double)l + 0.5) / 4.0 - 32.0) / 26.0;
						double arg2 = ((double)i + ((double)k + 0.5) / 4.0 - 32.0) / 26.0;
						if (func(arg, arg2))
						{
							num++;
						}
					}
				}
				array[i * 64 + j] = (float)num / 16f;
			}
		}
		ring = 4f;
		goto IL_0158;
		IL_0158:
		return Outline(array, ring);
	}

	private static float[] PictureCoverage(int w, int h, byte[] rgba)
	{
		float[] array = new float[4096];
		double num = Math.Min(52.0 / (double)w, 52.0 / (double)h);
		double num2 = (double)w * num;
		double num3 = (double)h * num;
		double num4 = (64.0 - num2) / 2.0;
		double num5 = (64.0 - num3) / 2.0;
		for (int i = 0; i < 64; i++)
		{
			for (int j = 0; j < 64; j++)
			{
				float num6 = 0f;
				for (int k = 0; k < 3; k++)
				{
					for (int l = 0; l < 3; l++)
					{
						double num7 = ((double)j + ((double)l + 0.5) / 3.0 - num4) / num;
						double num8 = ((double)i + ((double)k + 0.5) / 3.0 - num5) / num;
						if (!(num7 < 0.0) && !(num8 < 0.0) && !(num7 >= (double)w) && !(num8 >= (double)h))
						{
							int num9 = rgba[((int)num8 * w + (int)num7) * 4 + 3];
							num6 += Math.Clamp((float)(num9 - 96) / 64f, 0f, 1f);
						}
					}
				}
				array[i * 64 + j] = num6 / 9f;
			}
		}
		return array;
	}

	private static byte[] Outline(float[] cov, float ring)
	{
		List<(int, int)> list = new List<(int, int)>();
		for (int i = 0; i < cov.Length; i++)
		{
			if (cov[i] >= 0.5f)
			{
				list.Add((i % 64, i / 64));
			}
		}
		byte[] array = new byte[16384];
		int num = (int)Math.Ceiling(ring) + 1;
		for (int j = 0; j < 64; j++)
		{
			for (int k = 0; k < 64; k++)
			{
				float num2 = cov[j * 64 + k];
				double num3 = double.MaxValue;
				for (int l = Math.Max(0, j - num); l <= Math.Min(63, j + num); l++)
				{
					if (!(num3 > 0.0))
					{
						break;
					}
					for (int m = Math.Max(0, k - num); m <= Math.Min(63, k + num); m++)
					{
						if (!(cov[l * 64 + m] < 0.5f))
						{
							double num4 = Math.Sqrt((m - k) * (m - k) + (l - j) * (l - j));
							if (num4 < num3)
							{
								num3 = num4;
							}
						}
					}
				}
				float val = ((num3 == double.MaxValue) ? 0f : ((float)Math.Clamp((double)ring + 0.5 - num3, 0.0, 1.0)));
				float num5 = Math.Max(num2, val);
				int num6 = (j * 64 + k) * 4;
				byte b = (byte)((num5 > 0f) ? ((byte)Math.Round(255f * Math.Clamp(num2 / num5, 0f, 1f))) : 0);
				array[num6] = b;
				array[num6 + 1] = b;
				array[num6 + 2] = b;
				array[num6 + 3] = (byte)Math.Round(255f * num5);
			}
		}
		return array;
	}

	private static Func<double, double, bool>? ShapeOf(string icon)
	{
		switch (icon)
		{
		case "pin":
			return (double u, double v) =>
			{
				double num4 = v + 0.32;
				double num5 = Math.Sqrt(u * u + num4 * num4);
				bool flag = num5 <= 0.62;
				bool flag2 = v >= -0.32 && v <= 0.96 && Math.Abs(u) <= 0.52 * (0.96 - v) / 1.28;
				return (flag | flag2) && num5 > 0.24;
			};
		case "flag":
			return (double u, double v) =>
			{
				bool num4 = u >= -0.78 && u <= -0.58 && v >= -0.96 && v <= 0.96;
				bool flag = u >= -0.58 && u <= 0.86 && v >= -0.92 && v <= 0.18;
				bool flag2 = u > 0.86 - 0.42 * (1.0 - Math.Abs(v + 0.37) / 0.55) && u <= 0.86;
				return num4 || (flag && !flag2);
			};
		case "star":
		{
			List<(double, double)> pts = new List<(double, double)>();
			for (int num = 0; num < 10; num++)
			{
				double num2 = -Math.PI / 2.0 + (double)num * Math.PI / 5.0;
				double num3 = ((num % 2 == 0) ? 1.0 : 0.42);
				pts.Add((Math.Cos(num2) * num3, Math.Sin(num2) * num3 + 0.06));
			}
			return (double u, double v) => InPoly(pts, u, v);
		}
		case "cross":
			return (double u, double v) => (Math.Abs(u) <= 0.21 && Math.Abs(v) <= 0.95) || (Math.Abs(v) <= 0.21 && Math.Abs(u) <= 0.95);
		case "heart":
			return (double u, double v) =>
			{
				double num4 = u * 1.18;
				double num5 = (0.0 - v) * 1.18 + 0.12;
				double num6 = num4 * num4 + num5 * num5 - 1.0;
				return num6 * num6 * num6 - num4 * num4 * num5 * num5 * num5 <= 0.0;
			};
		case "diamond":
			return (double u, double v) => Math.Abs(u) / 0.74 + Math.Abs(v) / 0.98 <= 1.0;
		case "target":
			return (double u, double v) =>
			{
				double num4 = Math.Sqrt(u * u + v * v);
				return (num4 <= 0.98 && num4 >= 0.76) || num4 <= 0.3;
			};
		default:
			return null;
		}
	}

	private static bool InPoly(List<(double X, double Y)> p, double x, double y)
	{
		bool flag = false;
		int num = 0;
		int index = p.Count - 1;
		while (num < p.Count)
		{
			if (p[num].Y > y != p[index].Y > y && x < (p[index].X - p[num].X) * (y - p[num].Y) / (p[index].Y - p[num].Y) + p[num].X)
			{
				flag = !flag;
			}
			index = num++;
		}
		return flag;
	}

	private static byte[] Half(byte[] rgba, int size)
	{
		int num = size / 2;
		byte[] array = new byte[num * num * 4];
		for (int i = 0; i < num; i++)
		{
			for (int j = 0; j < num; j++)
			{
				double num2 = 0.0;
				double num3 = 0.0;
				double num4 = 0.0;
				double num5 = 0.0;
				for (int k = 0; k < 4; k++)
				{
					int num6 = j * 2 + (k & 1);
					int num7 = ((i * 2 + (k >> 1)) * size + num6) * 4;
					double num8 = (double)(int)rgba[num7 + 3] / 255.0;
					num2 += (double)(int)rgba[num7] * num8;
					num3 += (double)(int)rgba[num7 + 1] * num8;
					num4 += (double)(int)rgba[num7 + 2] * num8;
					num5 += num8;
				}
				int num9 = (i * num + j) * 4;
				if (num5 > 0.0)
				{
					array[num9] = (byte)Math.Round(num2 / num5);
					array[num9 + 1] = (byte)Math.Round(num3 / num5);
					array[num9 + 2] = (byte)Math.Round(num4 / num5);
				}
				array[num9 + 3] = (byte)Math.Round(num5 / 4.0 * 255.0);
			}
		}
		return array;
	}

	public static byte[] PatchMarkerSheet(byte[] ytdRsc7, byte[] cell64)
	{
		ResourceEditor resourceEditor = ResourceEditor.Open(ytdRsc7, "minimap.ytd");
		ResTexture resTexture = resourceEditor.Find("blips_texturesheet_ng") ?? throw new InvalidOperationException(Loc.T("error.minimap.noIconSheet", ("sheet", "blips_texturesheet_ng")));
		int num = BlockCodec.BlockBytes(resTexture.Format);
		if (num == 0 || resTexture.LevelOffsets.Length == 0)
		{
			throw new InvalidOperationException(Loc.T("error.minimap.iconSheetFormat", ("format", resTexture.Format)));
		}
		byte[] array = resourceEditor.ReadPayload(resTexture);
		byte[] rgba = cell64;
		int num2 = 64;
		int num3 = 0;
		for (int i = 0; i < resTexture.Levels; i++)
		{
			if (num2 < 4)
			{
				break;
			}
			int num4 = Math.Max(1, resTexture.Width >> i);
			int num5 = Math.Max(1, resTexture.Height >> i);
			if (num4 < num2 || num5 < num2)
			{
				break;
			}
			int num6 = Math.Max(1, (num4 + 3) / 4);
			int num7 = num2 / 4;
			byte[] src = BlockCodec.Encode(resTexture.Format, rgba, num2, num2);
			for (int j = 0; j < num7; j++)
			{
				Buffer.BlockCopy(src, j * num7 * num, array, resTexture.LevelOffsets[i] + j * num6 * num, num7 * num);
			}
			num3++;
			if (num2 > 4)
			{
				rgba = Half(rgba, num2);
			}
			num2 /= 2;
		}
		if (num3 == 0)
		{
			throw new InvalidOperationException(Loc.T("error.minimap.iconSheetTooSmall"));
		}
		resourceEditor.PatchTexture(resTexture, array);
		return resourceEditor.Finish();
	}

	public static byte[]? ReadMarkerCell(byte[] ytdRsc7)
	{
		try
		{
			ResourceEditor resourceEditor = ResourceEditor.Open(ytdRsc7, "minimap.ytd");
			ResTexture resTexture = resourceEditor.Find("blips_texturesheet_ng");
			if (resTexture == null || resTexture.Format == ResTexFormat.Other)
			{
				return null;
			}
			(byte[] Rgba, int Width, int Height) tuple = resourceEditor.DecodeLevel(resTexture, 0);
			byte[] item = tuple.Rgba;
			int item2 = tuple.Width;
			byte[] array = new byte[16384];
			for (int i = 0; i < 64; i++)
			{
				Buffer.BlockCopy(item, i * item2 * 4, array, i * 64 * 4, 256);
			}
			return array;
		}
		catch
		{
			return null;
		}
	}
}
