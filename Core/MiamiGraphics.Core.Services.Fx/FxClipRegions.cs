using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxClipRegions
{
	private sealed class Line
	{
		public string Text = "";

		public string Eol = "";
	}

	public const string VanillaTracerRow = "ptfx_bullet_tracer 4 1 0.09375 0.96875 0.0195313 0.984375 0.09375 0.96875 0.0195313 0.980469 0.09375 1 0.015625 0.96875 0.09375 0.875 0 1 ";

	public static string Decode(byte[] b)
	{
		return Encoding.Latin1.GetString(b);
	}

	public static byte[] Encode(string s)
	{
		return Encoding.Latin1.GetBytes(s);
	}

	private static List<Line> Lines(string text)
	{
		List<Line> list = new List<Line>();
		int num = 0;
		while (num < text.Length)
		{
			int num2 = text.IndexOf('\n', num);
			if (num2 < 0)
			{
				Line line = new Line();
				int num3 = num;
				line.Text = text.Substring(num3, text.Length - num3);
				list.Add(line);
				break;
			}
			bool flag = num2 > num && text[num2 - 1] == '\r';
			list.Add(new Line
			{
				Text = text.Substring(num, (flag ? (num2 - 1) : num2) - num),
				Eol = (flag ? "\r\n" : "\n")
			});
			num = num2 + 1;
		}
		return list;
	}

	public static string NameOf(string row)
	{
		string text = row.TrimStart();
		int num = text.IndexOfAny(new char[2] { ' ', '\t' });
		if (num >= 0)
		{
			return text.Substring(0, num);
		}
		return text;
	}

	private static long Frames(string row)
	{
		string[] array = row.Split(new char[2] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
		if (array.Length <= 2 || !int.TryParse(array[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) || !int.TryParse(array[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2))
		{
			return 0L;
		}
		return (long)result * (long)result2;
	}

	public static string? RowOf(string text, string name)
	{
		foreach (Line item in Lines(text).Skip(2))
		{
			if (item.Text.Trim().Length > 0 && string.Equals(NameOf(item.Text), name, StringComparison.OrdinalIgnoreCase))
			{
				return item.Text;
			}
		}
		return null;
	}

	public static string Build(string baseText, string? vanillaText, bool wantSlotTexture)
	{
		return Build(baseText, vanillaText, (!wantSlotTexture) ? Array.Empty<string>() : new string[1] { "ptfx_bullet_tracer" });
	}

	public static string Build(string baseText, string? vanillaText, IReadOnlyList<string> sourceTextures)
	{
		bool flag = sourceTextures.Count > 0;
		List<Line> list = Lines(baseText);
		if (list.Count < 2)
		{
			throw new FxException("clipUnreadable");
		}
		string text = ((list[0].Eol.Length > 0) ? list[0].Eol : "\r\n");
		List<Line> list2 = list.Take(2).ToList();
		List<Line> list3 = (from l in list.Skip(2)
			where l.Text.Trim().Length <= 0 || !FxSlotBuilder.IsSlotEntry(NameOf(l.Text))
			select l).ToList();
		if (!flag && list3.Count == list.Count - 2)
		{
			return baseText;
		}
		foreach (string sourceTexture in sourceTextures)
		{
			string text2 = FxControls.SlotTextureOf(sourceTexture);
			if (text2 == null)
			{
				continue;
			}
			string text3 = ((vanillaText != null) ? RowOf(vanillaText, sourceTexture) : null) ?? RowOf(baseText, sourceTexture) ?? (string.Equals(sourceTexture, "ptfx_bullet_tracer", StringComparison.OrdinalIgnoreCase) ? "ptfx_bullet_tracer 4 1 0.09375 0.96875 0.0195313 0.984375 0.09375 0.96875 0.0195313 0.980469 0.09375 1 0.015625 0.96875 0.09375 0.875 0 1 " : null);
			if (text3 != null)
			{
				string text4 = text3.TrimStart();
				int length = NameOf(text3).Length;
				string text5 = text2 + text4.Substring(length, text4.Length - length);
				int num = list3.Count;
				while (num > 0 && list3[num - 1].Text.Trim().Length == 0)
				{
					num--;
				}
				if (num > 0 && list3[num - 1].Eol.Length == 0)
				{
					list3[num - 1].Eol = text;
				}
				list3.Insert(num, new Line
				{
					Text = text5,
					Eol = text
				});
			}
		}
		List<Line> list4 = list3.Where((Line l) => l.Text.Trim().Length > 0).ToList();
		long num2 = list4.Sum((Line l) => Frames(l.Text));
		list2[0] = new Line
		{
			Text = Rewrite(list2[0].Text, list4.Count.ToString(CultureInfo.InvariantCulture)),
			Eol = list2[0].Eol
		};
		list2[1] = new Line
		{
			Text = Rewrite(list2[1].Text, num2.ToString(CultureInfo.InvariantCulture)),
			Eol = ((list2[1].Eol.Length > 0) ? list2[1].Eol : text)
		};
		StringBuilder stringBuilder = new StringBuilder(baseText.Length + 256);
		foreach (Line item in list2.Concat(list3))
		{
			stringBuilder.Append(item.Text).Append(item.Eol);
		}
		return stringBuilder.ToString();
	}

	public static string BuildCopies(string baseText, string? vanillaText, Func<string, bool> isOurs, IReadOnlyDictionary<string, string> copies)
	{
		List<Line> list = Lines(baseText);
		if (list.Count < 2)
		{
			throw new FxException("clipUnreadable");
		}
		string text = ((list[0].Eol.Length > 0) ? list[0].Eol : "\r\n");
		List<Line> list2 = list.Take(2).ToList();
		List<Line> list3 = (from l in list.Skip(2)
			where l.Text.Trim().Length <= 0 || !isOurs(NameOf(l.Text))
			select l).ToList();
		List<string> list4 = new List<string>();
		foreach (KeyValuePair<string, string> item in copies.OrderBy((KeyValuePair<string, string> kv) => kv.Key, StringComparer.Ordinal))
		{
			item.Deconstruct(out var key, out var value);
			string text2 = key;
			string name = value;
			string text3 = RowOf(baseText, name) ?? ((vanillaText != null) ? RowOf(vanillaText, name) : null);
			if (text3 != null)
			{
				value = text3.TrimStart();
				int length = NameOf(text3).Length;
				list4.Add(text2 + value.Substring(length, value.Length - length));
			}
		}
		if (list4.Count == 0 && list3.Count == list.Count - 2)
		{
			return baseText;
		}
		foreach (string item2 in list4)
		{
			int num = list3.Count;
			while (num > 0 && list3[num - 1].Text.Trim().Length == 0)
			{
				num--;
			}
			if (num > 0 && list3[num - 1].Eol.Length == 0)
			{
				list3[num - 1].Eol = text;
			}
			list3.Insert(num, new Line
			{
				Text = item2,
				Eol = text
			});
		}
		List<Line> list5 = list3.Where((Line l) => l.Text.Trim().Length > 0).ToList();
		long num2 = list5.Sum((Line l) => Frames(l.Text));
		list2[0] = new Line
		{
			Text = Rewrite(list2[0].Text, list5.Count.ToString(CultureInfo.InvariantCulture)),
			Eol = list2[0].Eol
		};
		list2[1] = new Line
		{
			Text = Rewrite(list2[1].Text, num2.ToString(CultureInfo.InvariantCulture)),
			Eol = ((list2[1].Eol.Length > 0) ? list2[1].Eol : text)
		};
		StringBuilder stringBuilder = new StringBuilder(baseText.Length + 256);
		foreach (Line item3 in list2.Concat(list3))
		{
			stringBuilder.Append(item3.Text).Append(item3.Eol);
		}
		return stringBuilder.ToString();
	}

	public static HashSet<string> OurRows(string text, Func<string, bool> isOurs)
	{
		return new HashSet<string>((from l in Lines(text).Skip(2)
			where l.Text.Trim().Length > 0
			select NameOf(l.Text)).Where(isOurs), StringComparer.OrdinalIgnoreCase);
	}

	private static string Rewrite(string headLine, string value)
	{
		int i;
		for (i = 0; i < headLine.Length && char.IsWhiteSpace(headLine[i]); i++)
		{
		}
		int j;
		for (j = i; j < headLine.Length && !char.IsWhiteSpace(headLine[j]); j++)
		{
		}
		string text = headLine.Substring(0, i);
		int num = j;
		return text + value + headLine.Substring(num, headLine.Length - num);
	}

	public static bool Check(string text, bool wantSlotTexture, out string why)
	{
		List<Line> list = Lines(text);
		if (list.Count < 2)
		{
			why = "нет заголовка";
			return false;
		}
		List<Line> list2 = (from l in list.Skip(2)
			where l.Text.Trim().Length > 0
			select l).ToList();
		if (!long.TryParse(list[0].Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) || result != list2.Count)
		{
			why = $"записей {list2.Count}, в заголовке {list[0].Text.Trim()}";
			return false;
		}
		long num = list2.Sum((Line l) => Frames(l.Text));
		if (!long.TryParse(list[1].Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2) || result2 < num)
		{
			why = $"кадров {num}, в заголовке {list[1].Text.Trim()}";
			return false;
		}
		int num2 = Enumerable.Count(list2, (Line l) => string.Equals(NameOf(l.Text), "mg_tracer_tex", StringComparison.OrdinalIgnoreCase));
		if (num2 != (wantSlotTexture ? 1 : 0))
		{
			why = $"строк {"mg_tracer_tex"}: {num2}";
			return false;
		}
		IGrouping<string, string> grouping = list2.Select((Line l) => NameOf(l.Text)).Where(FxSlotBuilder.IsSlotEntry).GroupBy((string n) => n, StringComparer.OrdinalIgnoreCase)
			.FirstOrDefault((IGrouping<string, string> g) => g.Count() > 1);
		if (grouping != null)
		{
			why = $"строк {grouping.Key}: {grouping.Count()}";
			return false;
		}
		why = "";
		return true;
	}
}
