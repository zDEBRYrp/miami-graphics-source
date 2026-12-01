using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MiamiGraphics.Core.Services.TracerPreview;

public static class TracerClipRegions
{
	public sealed class Grid
	{
		public long N;

		public long M;

		public List<object?> Regions = new List<object>();
	}

	private static readonly HashSet<char> PyWs = new HashSet<char>(" \t\n\v\f\r\u001c\u001d\u001e\u001f\u0085\u00a0");

	private static List<string> PySplit(string s)
	{
		List<string> list = new List<string>();
		int i = 0;
		while (i < s.Length)
		{
			for (; i < s.Length && PyWs.Contains(s[i]); i++)
			{
			}
			int num = i;
			for (; i < s.Length && !PyWs.Contains(s[i]); i++)
			{
			}
			if (i > num)
			{
				int num2 = num;
				list.Add(s.Substring(num2, i - num2));
			}
		}
		return list;
	}

	public static Dictionary<string, Grid> Load(byte[] data)
	{
		Dictionary<string, Grid> dictionary = new Dictionary<string, Grid>(StringComparer.Ordinal);
		foreach (string item in Encoding.Latin1.GetString(data).Replace("\r\n", "\n").Split('\n')
			.Skip(2))
		{
			List<string> list = PySplit(item);
			if (list.Count < 3)
			{
				continue;
			}
			try
			{
				long num = TracerEffectExport.PyInt(list[1]);
				long num2 = TracerEffectExport.PyInt(list[2]);
				if (!list[1].StartsWith("0x") && !list[2].StartsWith("0x"))
				{
					long num3 = 3 + num * num2 * 4;
					long num4 = list.Count;
					if (num3 < 0)
					{
						num3 = Math.Max(0L, num3 + num4);
					}
					num3 = Math.Min(num3, num4);
					List<double> list2 = new List<double>();
					for (long num5 = 3L; num5 < num3; num5++)
					{
						list2.Add(TracerEffectExport.PyFloat(list[(int)num5]));
					}
					Grid grid = new Grid
					{
						N = num,
						M = num2
					};
					for (int i = 0; i < list2.Count; i += 4)
					{
						grid.Regions.Add(list2.Skip(i).Take(4).ToArray());
					}
					dictionary[list[0].ToLowerInvariant()] = grid;
				}
			}
			catch (FormatException)
			{
			}
			catch (OverflowException)
			{
			}
		}
		return dictionary;
	}
}
