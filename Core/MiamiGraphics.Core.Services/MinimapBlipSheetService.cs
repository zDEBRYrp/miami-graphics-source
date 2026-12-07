using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services;

public static class MinimapBlipSheetService
{
	public readonly record struct OutdatedSheet(string Name, int W, int H, int ToH);

	public static readonly IReadOnlyDictionary<string, (int W, int H)> VanillaSheets = new Dictionary<string, (int, int)>(StringComparer.OrdinalIgnoreCase)
	{
		["blips_texturesheet"] = (512, 256),
		["blips_texturesheet_NG"] = (1024, 1024),
		["blips_texturesheet_NG_2"] = (1024, 1024),
		["blips_texturesheet_NG_3"] = (1024, 448)
	};

	public static readonly IReadOnlyDictionary<string, (int W, int H)> MajesticSheets = new Dictionary<string, (int, int)>(StringComparer.OrdinalIgnoreCase)
	{
		["blips_texturesheet"] = (512, 256),
		["blips_texturesheet_NG"] = (1024, 1024),
		["blips_texturesheet_NG_2"] = (1024, 1024),
		["blips_texturesheet_NG_3"] = (1024, 512)
	};

	public static Dictionary<string, (int W, int H)>? SheetSizes(byte[]? ytd)
	{
		if (ytd == null || ytd.Length <= 16)
		{
			return null;
		}
		try
		{
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(ytd);
			Texture[] array = ytdFile.TextureDict?.Textures?.data_items;
			if (array == null)
			{
				return null;
			}
			Dictionary<string, (int, int)> dictionary = new Dictionary<string, (int, int)>(StringComparer.OrdinalIgnoreCase);
			Texture[] array2 = array;
			foreach (Texture texture in array2)
			{
				string text = texture?.Name;
				if (text != null && VanillaSheets.ContainsKey(text) && !dictionary.ContainsKey(text))
				{
					dictionary[text] = (texture.Width, texture.Height);
				}
			}
			return dictionary;
		}
		catch
		{
			return null;
		}
	}

	internal static int NextPow2(int v)
	{
		int num = 1;
		while (num < v && num < 65536)
		{
			num <<= 1;
		}
		return num;
	}

	private static int? Target(string name, int w, int h, IReadOnlyDictionary<string, (int W, int H)>? sheets)
	{
		if (!VanillaSheets.TryGetValue(name, out (int, int) value) || h <= 0)
		{
			return null;
		}
		(int, int)? tuple = ((sheets == null) ? new (int, int)?((value.Item1, NextPow2(value.Item2))) : (((int, int)?)null));
		if (sheets != null)
		{
			foreach (var (a, value2) in sheets)
			{
				if (string.Equals(a, name, StringComparison.OrdinalIgnoreCase))
				{
					tuple = value2;
					break;
				}
			}
		}
		if (tuple.HasValue)
		{
			(int, int) valueOrDefault = tuple.GetValueOrDefault();
			if (valueOrDefault.Item1 == w && NextPow2(h) < valueOrDefault.Item2)
			{
				return (NextPow2(value.Item2) == valueOrDefault.Item2) ? value.Item2 : valueOrDefault.Item2;
			}
		}
		return null;
	}

	private static List<(int HeightOffset, OutdatedSheet Sheet)> Find(byte[] d, IReadOnlyDictionary<string, (int W, int H)>? sheets)
	{
		List<(int, OutdatedSheet)> list = new List<(int, OutdatedSheet)>();
		if (d == null || d.Length <= 32 || d[0] != 71 || d[1] != 70 || d[2] != 88)
		{
			return list;
		}
		int tagStart;
		foreach (MgSwf.Tag item in MgSwf.WalkTop(d, out tagStart))
		{
			if (item.Code != 1009 || item.BodyEnd - item.BodyStart < 11)
			{
				continue;
			}
			int num = d[item.BodyStart + 10];
			if (item.BodyStart + 11 + num > item.BodyEnd)
			{
				continue;
			}
			string name = Encoding.ASCII.GetString(d, item.BodyStart + 11, num);
			int w = MgSwf.U16(d, item.BodyStart + 6);
			int h = MgSwf.U16(d, item.BodyStart + 8);
			int? num2 = Target(name, w, h, sheets);
			if (num2.HasValue)
			{
				int valueOrDefault = num2.GetValueOrDefault();
				if (valueOrDefault <= 65535)
				{
					list.Add((item.BodyStart + 8, new OutdatedSheet(name, w, h, valueOrDefault)));
				}
			}
		}
		return list;
	}

	public static List<OutdatedSheet> Outdated(byte[] gfx, IReadOnlyDictionary<string, (int W, int H)>? sheets = null)
	{
		List<OutdatedSheet> list = new List<OutdatedSheet>();
		try
		{
			foreach (var item2 in Find(MinimapMarkerService.Decompress(gfx), sheets))
			{
				OutdatedSheet item = item2.Sheet;
				list.Add(item);
			}
		}
		catch
		{
		}
		return list;
	}

	public static byte[] Heal(byte[] gfx, IReadOnlyDictionary<string, (int W, int H)>? sheets = null, List<string>? notes = null)
	{
		if (gfx == null)
		{
			return gfx;
		}
		MinimapPartsCore.Call call = null;
		if (gfx.Length > 3 && gfx[0] == 71 && gfx[1] == 70 && gfx[2] == 88)
		{
			call = MinimapPartsCore.Run("blip_sheet", MinimapPartsCore.Input.Gfx, gfx, new Dictionary<string, object> { ["sheets"] = ((sheets != null) ? sheets.ToDictionary((KeyValuePair<string, (int W, int H)> kv) => kv.Key, (KeyValuePair<string, (int W, int H)> kv) => new int[2]
			{
				kv.Value.W,
				kv.Value.H
			}) : null) });
			if (call.Done)
			{
				if (!call.Bool("changed"))
				{
					return gfx;
				}
				string text = (call.Result.TryGetProperty("healed", out var value) ? value.ToString() : "");
				notes?.Add(((sheets == null) ? "листы значков со старой игры (лист игры, ядро): " : "листы значков со старой игры (по minimap.ytd, ядро): ") + text);
				return call.Bytes;
			}
		}
		byte[] array = HealCs(gfx, sheets, notes);
		call?.Finish(array);
		return array;
	}

	private static byte[] HealCs(byte[] gfx, IReadOnlyDictionary<string, (int W, int H)>? sheets, List<string>? notes)
	{
		try
		{
			byte[] array = MinimapMarkerService.Decompress(gfx);
			List<(int, OutdatedSheet)> list = Find(array, sheets);
			if (list.Count == 0)
			{
				return gfx;
			}
			byte[] array2 = ((array == gfx) ? ((byte[])gfx.Clone()) : array);
			List<string> list2 = new List<string>();
			foreach (var (index, outdatedSheet) in list)
			{
				BitConverter.GetBytes((ushort)outdatedSheet.ToH).CopyTo(array2, index);
				list2.Add($"{outdatedSheet.Name} {outdatedSheet.W}x{outdatedSheet.H} -> {outdatedSheet.W}x{outdatedSheet.ToH}");
			}
			notes?.Add(((sheets == null) ? "листы значков со старой игры (лист игры): " : "листы значков со старой игры (по minimap.ytd): ") + string.Join(", ", list2));
			return array2;
		}
		catch
		{
			return gfx;
		}
	}
}
