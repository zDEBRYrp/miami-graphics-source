using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MiamiGraphics.Core.Services;

public static class PerGunTracerCodec
{
	public static string Encode(IEnumerable<(string weapon, string channel, float sp, float mp)> items)
	{
		return string.Join(";", from i in items
			where !string.IsNullOrWhiteSpace(i.weapon)
			select $"{i.weapon}={i.channel}:{i.sp.ToString(CultureInfo.InvariantCulture)}:{i.mp.ToString(CultureInfo.InvariantCulture)}");
	}

	public static List<(string weapon, string channel, float sp, float mp)> Decode(string? packed)
	{
		List<(string, string, float, float)> list = new List<(string, string, float, float)>();
		if (string.IsNullOrWhiteSpace(packed))
		{
			return list;
		}
		string[] array = packed.Split(';', StringSplitOptions.RemoveEmptyEntries);
		foreach (string text in array)
		{
			int num = text.IndexOf('=');
			if (num > 0)
			{
				string text2 = text.Substring(0, num).Trim();
				if (text2.Length != 0)
				{
					string[] array2 = text.Substring(num + 1).Split(':');
					string item = ((array2.Length != 0) ? array2[0].Trim() : "");
					float item2 = ((array2.Length > 1 && float.TryParse(array2[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var result)) ? result : 0.15f);
					float item3 = ((array2.Length > 2 && float.TryParse(array2[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var result2)) ? result2 : 0.75f);
					list.Add((text2, item, item2, item3));
				}
			}
		}
		return list;
	}
}
