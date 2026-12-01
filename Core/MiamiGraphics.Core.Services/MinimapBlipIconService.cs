using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public static class MinimapBlipIconService
{
	public static readonly HashSet<string> Protected = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"radar_higher", "radar_level", "radar_lower", "radar_level_inside", "radar_police_ped", "radar_wanted_radius", "radar_area_blip", "radar_area_outline_blip", "radar_radius_blip", "radar_radius_outline_blip",
		"radar_centre", "radar_centre_stroke", "radar_centre_red", "radar_centre_red_stroke", "radar_north", "radar_waypoint", "radar_waypoint_stroke", "radar_pointer", "radar_weapon_higher", "radar_weapon_lower",
		"radar_higher_ai", "radar_lower_ai", "radar_edge_pointer", "radar_edge_crosstheline"
	};

	public static readonly HashSet<string> KeepOnHideAll = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "radar_overlay_missing_supplies" };

	private static readonly Regex ExportRx = new Regex("^radar_[A-Za-z0-9_]{1,64}$", RegexOptions.CultureInvariant);

	private const int MaxItems = 1200;

	public const int BlipCellTwips = 320;

	public const double MinScale = 0.25;

	public const double MaxScale = 2.5;

	public const double MaxOffset = 1.5;

	public static bool IsEditable(string? export)
	{
		if (export != null && ExportRx.IsMatch(export))
		{
			return !Protected.Contains(export);
		}
		return false;
	}

	private static double Clamp(double v, double lo, double hi)
	{
		if (!double.IsFinite(v))
		{
			return (lo + hi) / 2.0;
		}
		return Math.Clamp(v, lo, hi);
	}

	public static bool HasPlacement(BlipIconEdit it)
	{
		if (!(Math.Abs(it.Scale - 1.0) > 0.005) && !(Math.Abs(it.OffsetX) > 0.005))
		{
			return Math.Abs(it.OffsetY) > 0.005;
		}
		return true;
	}

	public static MinimapBlipIcons? Normalize(MinimapBlipIcons? m)
	{
		if ((object)m == null)
		{
			return null;
		}
		Dictionary<string, BlipIconEdit> dictionary = new Dictionary<string, BlipIconEdit>(StringComparer.OrdinalIgnoreCase);
		foreach (BlipIconEdit item in (m.Items ?? new List<BlipIconEdit>()).Take(1200))
		{
			if ((object)item == null || !IsEditable(item.Export))
			{
				continue;
			}
			string text = (string.IsNullOrWhiteSpace(item.PngPath) ? null : item.PngPath);
			object obj;
			if (text == null)
			{
				string fromExport = item.FromExport;
				if (fromExport != null && ExportRx.IsMatch(fromExport) && !fromExport.Equals(item.Export, StringComparison.OrdinalIgnoreCase))
				{
					obj = fromExport;
					goto IL_009c;
				}
			}
			obj = null;
			goto IL_009c;
			IL_009c:
			string fromExport2 = (string)obj;
			double scale = Math.Round(Clamp(item.Scale, 0.25, 2.5), 3);
			double offsetX = Math.Round(Clamp(item.OffsetX, -1.5, 1.5), 3);
			double offsetY = Math.Round(Clamp(item.OffsetY, -1.5, 1.5), 3);
			BlipIconEdit blipIconEdit = (item.Hidden ? new BlipIconEdit(item.Export, Hidden: true) : new BlipIconEdit(item.Export, Hidden: false, fromExport2, text, scale, offsetX, offsetY));
			if (!blipIconEdit.Hidden && !HasPlacement(blipIconEdit))
			{
				blipIconEdit = blipIconEdit with
				{
					Scale = 1.0,
					OffsetX = 0.0,
					OffsetY = 0.0
				};
			}
			if (!blipIconEdit.Hidden && blipIconEdit.FromExport == null && blipIconEdit.PngPath == null && !HasPlacement(blipIconEdit) && !m.HideAll)
			{
				dictionary.Remove(item.Export);
			}
			else
			{
				dictionary[item.Export] = blipIconEdit;
			}
		}
		if (!m.HideAll && dictionary.Count == 0)
		{
			return null;
		}
		List<BlipIconEdit> items = dictionary.Values.OrderBy((BlipIconEdit i) => i.Export, StringComparer.OrdinalIgnoreCase).ToList();
		return new MinimapBlipIcons(1, m.HideAll, items);
	}

	public static bool Requested(MinimapBlipIcons? m)
	{
		return (object)Normalize(m) != null;
	}

	public static byte[] Apply(byte[] gfx, MinimapBlipIcons? cfg, List<string> notes)
	{
		MinimapBlipIcons minimapBlipIcons = Normalize(cfg);
		if ((object)minimapBlipIcons == null || gfx == null || gfx.Length < 32 || gfx[0] != 71 || gfx[1] != 70 || gfx[2] != 88)
		{
			return gfx;
		}
		Dictionary<string, (string Name, int Id)> names = SpriteExports(gfx);
		byte[] src = gfx;
		byte[] array = gfx;
		List<BlipIconEdit> source = minimapBlipIcons.Items ?? new List<BlipIconEdit>();
		foreach (BlipIconEdit item in source.Where((BlipIconEdit i) => !i.Hidden && (i.PngPath != null || i.FromExport != null)))
		{
			string target = Real(item.Export);
			if (target == null)
			{
				continue;
			}
			if (item.PngPath != null)
			{
				(int, int, byte[])? tuple = MinimapMarkerService.LoadImage(item.PngPath, notes);
				if (tuple.HasValue)
				{
					(int W, int H, byte[] Rgba) im = tuple.GetValueOrDefault();
					array = MinimapMarkerService.Step(array, notes, target + ": своя картинка", (byte[] x) =>
					{
						byte[]? array2 = MinimapBlipArtService.ReplaceBlipArt(x, new string[1] { target }, im.W, im.H, im.Rgba, out string error, out int replaced);
						if (array2 == null || replaced == 0)
						{
							throw new InvalidOperationException(error ?? Loc.T("error.minimap.linkageNotFound"));
						}
						return array2;
					});
				}
				else
				{
					notes.Add(target + ": своя картинка не прочиталась");
				}
				continue;
			}
			string from = Real(item.FromExport);
			if (from == null)
			{
				notes.Add(target + ": в миникарте нет иконки " + item.FromExport);
				continue;
			}
			array = MinimapMarkerService.Step(array, notes, target + ": иконка " + from, (byte[] x) => MinimapMarkerService.Transplant(x, new string[1] { target }, src, from));
		}
		foreach (BlipIconEdit it in source.Where((BlipIconEdit i) => !i.Hidden && HasPlacement(i)))
		{
			string target2 = Real(it.Export);
			if (target2 != null)
			{
				array = MinimapMarkerService.Step(array, notes, target2 + ": размер и положение", (byte[] x) => Place(x, target2, it.Scale, it.OffsetX, it.OffsetY));
			}
		}
		HashSet<string> hashSet = new HashSet<string>(from i in source
			where !i.Hidden
			select i.Export, StringComparer.OrdinalIgnoreCase);
		HashSet<string> hide = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (minimapBlipIcons.HideAll)
		{
			foreach (var (text2, tuple3) in names)
			{
				if (text2.StartsWith("radar_", StringComparison.OrdinalIgnoreCase) && !Protected.Contains(text2) && !KeepOnHideAll.Contains(text2) && !hashSet.Contains(text2))
				{
					hide.Add(tuple3.Item1);
				}
			}
		}
		foreach (BlipIconEdit item2 in source.Where((BlipIconEdit i) => i.Hidden))
		{
			string text3 = Real(item2.Export);
			if (text3 != null)
			{
				hide.Add(text3);
			}
		}
		if (hide.Count > 0)
		{
			array = MinimapMarkerService.Step(array, notes, $"скрыть {hide.Count} иконок", (byte[] x) => EmptySprites(x, hide));
		}
		return array;
		string? Real(string e)
		{
			if (!names.TryGetValue(e, out (string, int) value))
			{
				return null;
			}
			return value.Item1;
		}
	}

	internal static byte[] Place(byte[] d, string export, double k, double ox, double oy)
	{
		(double, double)? tuple = MinimapMarkerService.SymbolContentCenter(d, export);
		if (!tuple.HasValue)
		{
			return d;
		}
		double num = ox * 320.0;
		double num2 = oy * 320.0;
		MinimapMarkerService.Affine a = new MinimapMarkerService.Affine(k, 0.0, 0.0, k, tuple.Value.Item1 + num - k * tuple.Value.Item1, tuple.Value.Item2 + num2 - k * tuple.Value.Item2);
		return MinimapMarkerService.RewriteSymbol(d, export, a, null);
	}

	internal static byte[] EmptySprites(byte[] d, IEnumerable<string> exports)
	{
		List<MgSwf.Tag> list = MgSwf.WalkTop(d, out var _);
		HashSet<int> hashSet = new HashSet<int>();
		Dictionary<string, (string, int)> dictionary = SpriteExports(d, list);
		foreach (string export in exports)
		{
			if (dictionary.TryGetValue(export, out var value))
			{
				hashSet.Add(value.Item2);
			}
		}
		List<(int, int, byte[])> list2 = new List<(int, int, byte[])>();
		HashSet<int> hashSet2 = new HashSet<int>();
		foreach (MgSwf.Tag item in list)
		{
			if (item.Code != 39 || item.BodyEnd - item.BodyStart < 4)
			{
				continue;
			}
			int num = item.SpriteId(d);
			if (hashSet.Contains(num) && hashSet2.Add(num))
			{
				int num2 = Math.Max(1, (int)MgSwf.U16(d, item.BodyStart + 2));
				byte[] array = new byte[num2 * 2 + 2];
				for (int i = 0; i < num2; i++)
				{
					array[i * 2] = 64;
					array[i * 2 + 1] = 0;
				}
				list2.Add((item.Start, item.End, MinimapMarkerService.SpriteTag(num, num2, array)));
			}
		}
		if (list2.Count != 0)
		{
			return MinimapMarkerService.Splice(d, list2);
		}
		return d;
	}

	internal static Dictionary<string, (string Name, int Id)> SpriteExports(byte[] d, List<MgSwf.Tag>? top = null)
	{
		if (top == null)
		{
			top = MgSwf.WalkTop(d, out var _);
		}
		HashSet<int> hashSet = new HashSet<int>();
		foreach (MgSwf.Tag item in top)
		{
			if (item.Code == 39 && item.BodyEnd - item.BodyStart >= 4)
			{
				hashSet.Add(item.SpriteId(d));
			}
		}
		Dictionary<string, (string, int)> dictionary = new Dictionary<string, (string, int)>(StringComparer.OrdinalIgnoreCase);
		foreach (MgSwf.Tag item2 in top)
		{
			if (item2.Code != 56)
			{
				continue;
			}
			int bodyStart = item2.BodyStart;
			int num = MgSwf.U16(d, bodyStart);
			bodyStart += 2;
			for (int i = 0; i < num; i++)
			{
				if (bodyStart + 2 > item2.BodyEnd)
				{
					break;
				}
				int num2 = MgSwf.U16(d, bodyStart);
				bodyStart += 2;
				int num3 = bodyStart;
				for (; bodyStart < item2.BodyEnd && d[bodyStart] != 0; bodyStart++)
				{
				}
				string text = Encoding.ASCII.GetString(d, num3, bodyStart - num3);
				bodyStart++;
				if (hashSet.Contains(num2) && !dictionary.ContainsKey(text))
				{
					dictionary[text] = (text, num2);
				}
			}
		}
		return dictionary;
	}
}
