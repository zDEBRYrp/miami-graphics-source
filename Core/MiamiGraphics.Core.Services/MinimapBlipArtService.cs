using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public static class MinimapBlipArtService
{
	public static readonly string[] PlayerArrowExports = new string[2] { "radar_centre_stroke", "radar_centre" };

	public static readonly string[] GpsBlipExports = new string[2] { "radar_waypoint_stroke", "radar_waypoint" };

	public static byte[]? ReplaceBlipArt(byte[] gfxBytes, IReadOnlyList<string> exportNames, int width, int height, byte[] rgba, out string? error, out int replaced, int pad = 0)
	{
		error = null;
		replaced = 0;
		if (gfxBytes == null || gfxBytes.Length < 32)
		{
			error = Loc.T("error.gfxEmpty");
			return null;
		}
		if (gfxBytes[0] != 71 || gfxBytes[1] != 70 || gfxBytes[2] != 88)
		{
			error = Loc.T("error.gfxExpectedUncompressed");
			return null;
		}
		if (width <= 0 || height <= 0 || rgba == null || rgba.Length != width * height * 4)
		{
			error = Loc.T("error.imagePixelsInvalid");
			return null;
		}
		if (width > 1024 || height > 1024)
		{
			error = Loc.T("error.imageTooBig1024Lower");
			return gfxBytes;
		}
		if (pad < 0 || width - 2 * pad < 1 || height - 2 * pad < 1)
		{
			error = Loc.T("error.imagePixelsInvalid");
			return null;
		}
		try
		{
			List<MgSwf.Tag> list = MgSwf.WalkTop(gfxBytes, out var _);
			if (list.Count == 0)
			{
				error = Loc.T("error.tagStreamEmpty");
				return null;
			}
			HashSet<int> wantedIds = new HashSet<int>();
			foreach (MgSwf.Tag item2 in list)
			{
				if (item2.Code != 56)
				{
					continue;
				}
				int bodyStart = item2.BodyStart;
				int num = MgSwf.U16(gfxBytes, bodyStart);
				bodyStart += 2;
				for (int i = 0; i < num; i++)
				{
					if (bodyStart >= item2.BodyEnd)
					{
						break;
					}
					int item = MgSwf.U16(gfxBytes, bodyStart);
					bodyStart += 2;
					int num2 = bodyStart;
					for (; bodyStart < item2.BodyEnd && gfxBytes[bodyStart] != 0; bodyStart++)
					{
					}
					string text = Encoding.ASCII.GetString(gfxBytes, num2, bodyStart - num2);
					bodyStart++;
					foreach (string exportName in exportNames)
					{
						if (text.Equals(exportName, StringComparison.OrdinalIgnoreCase))
						{
							wantedIds.Add(item);
							break;
						}
					}
				}
			}
			if (wantedIds.Count == 0)
			{
				error = Loc.T("error.linkageNotFound", ("names", string.Join("/", exportNames)));
				return gfxBytes;
			}
			List<MgSwf.Tag> list2 = (from t in list
				where t.Code == 39 && t.BodyEnd - t.BodyStart >= 4 && wantedIds.Contains(t.SpriteId(gfxBytes))
				orderby t.Start
				select t).ToList();
			if (list2.Count == 0)
			{
				error = Loc.T("error.linkageWithoutSprite");
				return gfxBytes;
			}
			int num3 = 0;
			foreach (MgSwf.Tag item3 in list)
			{
				if (item3.Code == 39 || MgSwf.IsDefineWithId(item3.Code))
				{
					int num4 = MgSwf.U16(gfxBytes, item3.BodyStart);
					if (num4 < 65535 && num4 > num3)
					{
						num3 = num4;
					}
				}
			}
			Dictionary<int, (int, int, int, int)> shapeBounds = MgSwf.IndexShapeBounds(gfxBytes, list);
			Dictionary<int, MgSwf.Tag> sprites = MgSwf.IndexSprites(gfxBytes, list);
			Dictionary<int, (int, int, int, int)?> memo = new Dictionary<int, (int, int, int, int)?>();
			int num5 = num3 + 1;
			byte[] array = MinimapHitBitmapService.BuildDefineBitsLossless2(num5, width, height, rgba);
			using MemoryStream memoryStream = new MemoryStream();
			int num6 = 0;
			bool flag = false;
			for (int num7 = 0; num7 < list2.Count; num7++)
			{
				MgSwf.Tag sprite = list2[num7];
				(int, int, int, int) tuple = MgSwf.SpriteContentRect(gfxBytes, sprite, shapeBounds, sprites, memo, 0) ?? (-160, -160, 160, 160);
				double num8 = (double)(tuple.Item1 + tuple.Item3) / 2.0;
				double num9 = (double)(tuple.Item2 + tuple.Item4) / 2.0;
				double num10 = Math.Max(20, tuple.Item3 - tuple.Item1);
				double num11 = Math.Min(val2: (double)Math.Max(20, tuple.Item4 - tuple.Item2) / (double)(height - 2 * pad), val1: num10 / (double)(width - 2 * pad));
				double num12 = (double)width * num11 / 2.0;
				double num13 = (double)height * num11 / 2.0;
				(int, int, int, int) rect = ((int)Math.Round(num8 - num12), (int)Math.Round(num9 - num13), (int)Math.Round(num8 + num12), (int)Math.Round(num9 + num13));
				memoryStream.Write(gfxBytes, num6, sprite.Start - num6);
				if (!flag)
				{
					memoryStream.Write(array, 0, array.Length);
					flag = true;
				}
				int shapeId = num5 + 1 + num7;
				byte[] array2 = MinimapHitBitmapService.BuildBitmapRectShape(shapeId, num5, rect, width, height);
				memoryStream.Write(array2, 0, array2.Length);
				byte[] array3 = MinimapHitBitmapService.BuildHitSprite(sprite.SpriteId(gfxBytes), shapeId);
				memoryStream.Write(array3, 0, array3.Length);
				num6 = sprite.End;
			}
			memoryStream.Write(gfxBytes, num6, gfxBytes.Length - num6);
			byte[] array4 = memoryStream.ToArray();
			BitConverter.GetBytes((uint)array4.Length).CopyTo(array4, 4);
			replaced = list2.Count;
			return array4;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return null;
		}
	}
}
