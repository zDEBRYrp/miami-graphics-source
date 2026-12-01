using System;
using System.Collections.Generic;
using System.Text;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public static class MinimapNorthBlipService
{
	public static byte[]? HideNorth(byte[] gfxBytes, out string? error, out bool found)
	{
		error = null;
		found = false;
		try
		{
			byte[] array = (byte[])gfxBytes.Clone();
			List<MgSwf.Tag> list = MgSwf.WalkTop(array, out var _);
			int num = -1;
			foreach (MgSwf.Tag item in list)
			{
				if (item.Code != 56)
				{
					continue;
				}
				int bodyStart = item.BodyStart;
				int num2 = MgSwf.U16(array, bodyStart);
				bodyStart += 2;
				for (int i = 0; i < num2; i++)
				{
					if (bodyStart >= item.BodyEnd)
					{
						break;
					}
					int num3 = MgSwf.U16(array, bodyStart);
					bodyStart += 2;
					int num4 = bodyStart;
					for (; bodyStart < item.BodyEnd && array[bodyStart] != 0; bodyStart++)
					{
					}
					string text = Encoding.ASCII.GetString(array, num4, bodyStart - num4);
					bodyStart++;
					if (text.Equals("radar_north", StringComparison.OrdinalIgnoreCase))
					{
						num = num3;
						break;
					}
				}
				if (num >= 0)
				{
					break;
				}
			}
			if (num < 0)
			{
				error = Loc.T("error.radarNorthExportNotFound");
				return array;
			}
			foreach (MgSwf.Tag item2 in list)
			{
				if (item2.Code == 39 && item2.SpriteId(array) == num)
				{
					int val = MgSwf.U16(array, item2.BodyStart + 2);
					List<byte> list2 = new List<byte>
					{
						array[item2.BodyStart],
						array[item2.BodyStart + 1],
						array[item2.BodyStart + 2],
						array[item2.BodyStart + 3]
					};
					for (int j = 0; j < Math.Max(1, val); j++)
					{
						list2.Add(64);
						list2.Add(0);
					}
					list2.Add(0);
					list2.Add(0);
					List<byte> list3 = new List<byte>(array.Length);
					list3.AddRange(new ArraySegment<byte>(array, 0, item2.Start));
					list3.AddRange(MgSwf.TagHeader(39, list2.Count));
					list3.AddRange(list2);
					list3.AddRange(new ArraySegment<byte>(array, item2.End, array.Length - item2.End));
					byte[] array2 = list3.ToArray();
					BitConverter.GetBytes(array2.Length).CopyTo(array2, 4);
					found = true;
					return array2;
				}
			}
			error = Loc.T("error.radarNorthSpriteNotFound");
			return array;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return null;
		}
	}
}
