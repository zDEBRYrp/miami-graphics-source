using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public static class MinimapFontFallback
{
	private sealed record Broken(EditField Field, string Symbol, string Need, string Text);

	private sealed class LibFont
	{
		public required HashSet<int> Own { get; init; }

		public required byte[] Body { get; init; }

		public required Tag Tag { get; init; }

		public string DigitString => new string("0123456789".Where((char c) => Own.Contains(c)).ToArray());

		public bool AllDigits => "0123456789".All((char c) => Own.Contains(c));
	}

	private sealed record Tag(int Code, int TagStart, int DataStart, int Len);

	private sealed record EditField(int Id, int FontIdOff, int FontId, string Text);

	private static readonly string[] FallbackSymbols = new string[2] { "$Font2_cond", "$Font2" };

	private const string FontLibUrl = "gfxfontlib.swf";

	private const string Digits = "0123456789";

	private const int AuthorFontIdBase = 9200;

	private static readonly (string Marker, string ReduxId)[] TemplateAuthors = new (string, string)[1] { ("SET_GUCCI_LABEL", "gucci_v2") };

	private static readonly HashSet<int> DefineTags = new HashSet<int>
	{
		2, 4, 6, 7, 10, 11, 13, 14, 17, 20,
		21, 22, 32, 33, 35, 36, 37, 39, 46, 48,
		60, 63, 75, 78, 83, 84, 90, 91, 1003, 1005,
		1006, 1008, 1010, 1011
	};

	public static string? TemplateAuthorReduxId(byte[] gfx)
	{
		if (gfx == null || gfx.Length < 9)
		{
			return null;
		}
		byte[] array;
		try
		{
			if (IsPlainGfx(gfx))
			{
				array = gfx;
			}
			else
			{
				if (gfx[0] != 67 || gfx[1] != 70 || gfx[2] != 88)
				{
					return null;
				}
				array = InflateZlib(gfx, 8);
			}
		}
		catch
		{
			return null;
		}
		(string, string)[] templateAuthors = TemplateAuthors;
		for (int i = 0; i < templateAuthors.Length; i++)
		{
			var (s, result) = templateAuthors[i];
			if (array.AsSpan().IndexOf(Encoding.ASCII.GetBytes(s)) >= 0)
			{
				return result;
			}
		}
		return null;
	}

	public static bool NeedsRepair(byte[] gfx, byte[]? fontLib)
	{
		if (gfx == null || gfx.Length < 9 || !IsPlainGfx(gfx))
		{
			return false;
		}
		if (fontLib == null || fontLib.Length < 9)
		{
			return false;
		}
		try
		{
			Dictionary<string, LibFont> dictionary = ReadLibrary(fontLib);
			if (dictionary.Count == 0)
			{
				return false;
			}
			byte[] body = gfx.AsSpan(8).ToArray();
			List<Tag> tags = ParseTags(body);
			Dictionary<string, int> dictionary2 = CollectImportedFonts(body, tags);
			return dictionary2.Count > 0 && FindBroken(body, tags, dictionary2, dictionary).Count > 0;
		}
		catch
		{
			return false;
		}
	}

	public static byte[] Apply(byte[] gfx, byte[]? fontLib, List<string> notes)
	{
		bool degraded;
		return Apply(gfx, fontLib, null, notes, out degraded);
	}

	public static byte[] Apply(byte[] gfx, byte[]? fontLib, byte[]? authorFontLib, List<string> notes, out bool degraded)
	{
		degraded = false;
		if (gfx == null || gfx.Length < 9)
		{
			return gfx;
		}
		if (fontLib == null || fontLib.Length < 9)
		{
			return gfx;
		}
		if (!IsPlainGfx(gfx))
		{
			notes.Add(Loc.T("minimap.fonts.notPlainGfx"));
			return gfx;
		}
		Dictionary<string, LibFont> library;
		try
		{
			library = ReadLibrary(fontLib);
		}
		catch (Exception ex)
		{
			notes.Add(Loc.T("minimap.fonts.libraryUnreadable", ("message", ex.Message)));
			return gfx;
		}
		if (library.Count == 0)
		{
			return gfx;
		}
		byte[] array = new byte[gfx.Length - 8];
		Buffer.BlockCopy(gfx, 8, array, 0, array.Length);
		List<Tag> tags;
		try
		{
			tags = ParseTags(array);
		}
		catch (Exception ex2)
		{
			notes.Add(Loc.T("minimap.fonts.tagsUnreadable", ("message", ex2.Message)));
			return gfx;
		}
		Dictionary<string, int> dictionary = CollectImportedFonts(array, tags);
		if (dictionary.Count == 0)
		{
			return gfx;
		}
		List<Broken> list = FindBroken(array, tags, dictionary, library);
		if (list.Count == 0)
		{
			List<string> list2 = (from s in dictionary.Keys
				where !library.TryGetValue(s, out LibFont value7) || !value7.AllDigits
				select s + " (" + DescribeCoverage(library, s) + ")").ToList();
			if (list2.Count > 0)
			{
				notes.Add(Loc.T("minimap.fonts.idle", ("fonts", string.Join(", ", list2))));
			}
			return gfx;
		}
		Dictionary<string, LibFont> dictionary2 = null;
		if (authorFontLib != null && authorFontLib.Length > 8)
		{
			try
			{
				dictionary2 = ReadLibrary(authorFontLib);
			}
			catch (Exception ex3)
			{
				notes.Add(Loc.T("minimap.fonts.authorUnreadable", ("message", ex3.Message)));
			}
		}
		HashSet<int> hashSet = CollectUsedIds(array, tags);
		int num = 9200;
		Dictionary<string, int> embedIds = new Dictionary<string, int>(StringComparer.Ordinal);
		List<byte> list3 = new List<byte>();
		List<(int, int)> list4 = new List<(int, int)>();
		Dictionary<string, int> dictionary3 = new Dictionary<string, int>(StringComparer.Ordinal);
		Dictionary<(string, string, int), int> dictionary4 = new Dictionary<(string, string, int), int>();
		List<string> list5 = new List<string>();
		bool flag = false;
		foreach (Broken item4 in list)
		{
			if (dictionary2 != null && dictionary2.TryGetValue(item4.Symbol, out var value) && Missing(value, item4.Need).Length == 0)
			{
				if (!embedIds.TryGetValue(item4.Symbol, out var value2))
				{
					for (; hashSet.Contains(num); num++)
					{
					}
					value2 = num++;
					hashSet.Add(value2);
					list3.AddRange(CopyFontTag(value, value2));
					embedIds[item4.Symbol] = value2;
				}
				list4.Add((item4.Field.FontIdOff, value2));
				dictionary3[item4.Symbol] = ((!dictionary3.TryGetValue(item4.Symbol, out var value3)) ? 1 : (value3 + 1));
				continue;
			}
			degraded = true;
			int num2 = -1;
			string item = null;
			foreach (string item5 in FallbackSymbols.Concat(dictionary.Keys))
			{
				if (dictionary.TryGetValue(item5, out var value4) && value4 != item4.Field.FontId && library.TryGetValue(item5, out LibFont value5) && Missing(value5, item4.Need).Length == 0)
				{
					num2 = value4;
					item = item5;
					break;
				}
			}
			string text = Missing(library.GetValueOrDefault(item4.Symbol), item4.Text);
			if (num2 < 0)
			{
				if (text.Length > 0)
				{
					list5.Add(Loc.T("minimap.fonts.labelNoFallback", ("text", Short(item4.Field.Text)), ("font", item4.Symbol), ("missing", text)));
				}
				else if (!flag)
				{
					notes.Add(Loc.T("minimap.fonts.noFallback"));
					flag = true;
				}
				continue;
			}
			list4.Add((item4.Field.FontIdOff, num2));
			if (text.Length > 0)
			{
				list5.Add(Loc.T("minimap.fonts.labelRetargeted", ("text", Short(item4.Field.Text)), ("font", item4.Symbol), ("missing", text), ("target", item), ("id", num2)));
			}
			else
			{
				(string, string, int) key = (item4.Symbol, item, num2);
				dictionary4[key] = ((!dictionary4.TryGetValue(key, out var value6)) ? 1 : (value6 + 1));
			}
		}
		if (list4.Count == 0)
		{
			notes.AddRange(list5);
			return gfx;
		}
		int num3 = ((list3.Count == 0) ? array.Length : HeaderEnd(tags));
		int count = list3.Count;
		byte[] array2 = new byte[gfx.Length + count];
		Buffer.BlockCopy(gfx, 0, array2, 0, 8 + num3);
		if (count > 0)
		{
			list3.CopyTo(array2, 8 + num3);
		}
		Buffer.BlockCopy(gfx, 8 + num3, array2, 8 + num3 + count, array.Length - num3);
		foreach (var item6 in list4)
		{
			int item2 = item6.Item1;
			int item3 = item6.Item2;
			int num4 = 8 + item2 + ((item2 >= num3) ? count : 0);
			array2[num4] = (byte)(item3 & 0xFF);
			array2[num4 + 1] = (byte)((item3 >> 8) & 0xFF);
		}
		if (count > 0)
		{
			int num5 = array2.Length;
			array2[4] = (byte)(num5 & 0xFF);
			array2[5] = (byte)((num5 >> 8) & 0xFF);
			array2[6] = (byte)((num5 >> 16) & 0xFF);
			array2[7] = (byte)((num5 >> 24) & 0xFF);
		}
		if (dictionary3.Count > 0)
		{
			IEnumerable<string> values = dictionary3.Select((KeyValuePair<string, int> kv) => kv.Key + ": " + Loc.T("minimap.fonts.fieldsCount", ("count", kv.Value)) + $", id {embedIds[kv.Key]}");
			notes.Add(Loc.T("minimap.fonts.authorEmbedded", ("fonts", string.Join("; ", values))));
		}
		foreach (IGrouping<(string, int), KeyValuePair<(string, string, int), int>> item7 in dictionary4.GroupBy((KeyValuePair<(string From, string To, int Id), int> kv) => (To: kv.Key.To, Id: kv.Key.Id)))
		{
			IEnumerable<string> values2 = item7.Select((KeyValuePair<(string From, string To, int Id), int> kv) => kv.Key.From + " (" + DescribeCoverage(library, kv.Key.From) + "): " + Loc.T("minimap.fonts.fieldsCount", ("count", kv.Value)));
			notes.Add(Loc.T("minimap.fonts.retargeted", ("fonts", string.Join("; ", values2)), ("target", item7.Key.Item1), ("id", item7.Key.Item2)));
		}
		notes.AddRange(list5);
		return array2;
	}

	private static string DescribeCoverage(Dictionary<string, LibFont> lib, string symbol)
	{
		if (!lib.TryGetValue(symbol, out LibFont value))
		{
			return Loc.T("minimap.fonts.notInLibrary");
		}
		string digitString = value.DigitString;
		if (digitString.Length != 0)
		{
			return Loc.T("minimap.fonts.onlyDigits", ("digits", digitString));
		}
		return Loc.T("minimap.fonts.noDigits");
	}

	private static string Short(string s)
	{
		s = s.Trim();
		if (s.Length > 24)
		{
			return s.Substring(0, 24) + "…";
		}
		return s;
	}

	private static List<Broken> FindBroken(byte[] body, List<Tag> tags, Dictionary<string, int> imported, Dictionary<string, LibFont> library)
	{
		Dictionary<int, string> dictionary = new Dictionary<int, string>();
		foreach (var (value, key) in imported)
		{
			dictionary.TryAdd(key, value);
		}
		List<Broken> list = new List<Broken>();
		foreach (EditField item in ParseEditFields(body, tags))
		{
			if (dictionary.TryGetValue(item.FontId, out var value2))
			{
				string text2 = Glyphs(item.Text);
				string need = new string(Enumerable.Concat("0123456789", text2).Distinct().ToArray());
				if (Missing(library.GetValueOrDefault(value2), need).Length != 0)
				{
					list.Add(new Broken(item, value2, need, text2));
				}
			}
		}
		return list;
	}

	private static string Glyphs(string text)
	{
		return new string(text.Where((char c) => !char.IsWhiteSpace(c) && !char.IsControl(c)).Distinct().ToArray());
	}

	private static string Missing(LibFont? font, string need)
	{
		if (font != null)
		{
			return new string(need.Where((char c) => !font.Own.Contains(c)).ToArray());
		}
		return need;
	}

	private static Dictionary<string, LibFont> ReadLibrary(byte[] fontLib)
	{
		Dictionary<string, LibFont> dictionary = new Dictionary<string, LibFont>(StringComparer.Ordinal);
		byte[] array;
		if (IsPlainGfx(fontLib))
		{
			array = new byte[fontLib.Length - 8];
			Buffer.BlockCopy(fontLib, 8, array, 0, array.Length);
		}
		else
		{
			if (fontLib[0] != 67 || fontLib[1] != 70 || fontLib[2] != 88)
			{
				return dictionary;
			}
			array = InflateZlib(fontLib, 8);
		}
		List<Tag> list = ParseTags(array);
		Dictionary<int, string> dictionary2 = new Dictionary<int, string>();
		Dictionary<int, LibFont> dictionary3 = new Dictionary<int, LibFont>();
		int key;
		foreach (Tag item in list)
		{
			key = item.Code;
			switch (key)
			{
			case 56:
			{
				int dataStart = item.DataStart;
				int num = item.DataStart + item.Len;
				if (dataStart + 2 > num)
				{
					break;
				}
				int num2 = array[dataStart] | (array[dataStart + 1] << 8);
				dataStart += 2;
				for (int i = 0; i < num2; i++)
				{
					if (dataStart + 2 > num)
					{
						break;
					}
					int key2 = array[dataStart] | (array[dataStart + 1] << 8);
					dataStart += 2;
					int num3 = dataStart;
					for (; dataStart < num && array[dataStart] != 0; dataStart++)
					{
					}
					dictionary2[key2] = Encoding.ASCII.GetString(array, num3, dataStart - num3);
					dataStart++;
				}
				break;
			}
			case 1005:
				if (item.Len > 4)
				{
					dictionary3[array[item.DataStart] | (array[item.DataStart + 1] << 8)] = new LibFont
					{
						Own = CompactedFontCodes(array, item),
						Body = array,
						Tag = item
					};
				}
				break;
			case 48:
			case 75:
				if (item.Len > 6)
				{
					dictionary3[array[item.DataStart] | (array[item.DataStart + 1] << 8)] = new LibFont
					{
						Own = DefineFontCodes(array, item),
						Body = array,
						Tag = item
					};
				}
				break;
			}
		}
		foreach (KeyValuePair<int, string> item2 in dictionary2)
		{
			item2.Deconstruct(out key, out var value);
			int key3 = key;
			string key4 = value;
			if (dictionary3.TryGetValue(key3, out var value2))
			{
				dictionary[key4] = value2;
			}
		}
		return dictionary;
	}

	private static HashSet<int> CompactedFontCodes(byte[] body, Tag t)
	{
		HashSet<int> hashSet = new HashSet<int>();
		int i = t.DataStart + 2;
		int num;
		for (num = t.DataStart + t.Len; i < num && body[i] != 0; i++)
		{
		}
		i += 11;
		if (i + 8 > num)
		{
			return hashSet;
		}
		uint num2 = ReadU32(body, i);
		uint num3 = ReadU32(body, i + 4);
		i += 8;
		long num4 = i + num3;
		if (num2 == 0 || num2 > 100000 || num4 + (long)num2 * 8L > num)
		{
			return hashSet;
		}
		Dictionary<uint, int> dictionary = new Dictionary<uint, int>();
		Dictionary<int, uint> dictionary2 = new Dictionary<int, uint>();
		for (uint num5 = 0u; num5 < num2; num5++)
		{
			int num6 = (int)(num4 + num5 * 8);
			int key = body[num6] | (body[num6 + 1] << 8);
			uint num7 = ReadU32(body, num6 + 4);
			dictionary[num7] = ((!dictionary.TryGetValue(num7, out var value)) ? 1 : (value + 1));
			dictionary2[key] = num7;
		}
		foreach (var (item, key2) in dictionary2)
		{
			if (dictionary[key2] <= 2)
			{
				hashSet.Add(item);
			}
		}
		return hashSet;
	}

	private static HashSet<int> DefineFontCodes(byte[] body, Tag t)
	{
		HashSet<int> hashSet = new HashSet<int>();
		int num = t.DataStart + 2;
		int num2 = t.DataStart + t.Len;
		int num3 = body[num];
		num += 2;
		int num4 = body[num];
		num += 1 + num4;
		if (num + 2 > num2)
		{
			return hashSet;
		}
		int num5 = body[num] | (body[num + 1] << 8);
		num += 2;
		bool flag = (num3 & 8) != 0;
		bool flag2 = (num3 & 4) != 0 || t.Code == 75;
		int num6 = (flag ? 4 : 2);
		if (num5 == 0 || num + (num5 + 1) * num6 > num2)
		{
			return hashSet;
		}
		long num7 = num + (uint)(flag ? ((int)ReadU32(body, num + num5 * num6)) : (body[num + num5 * 2] | (body[num + num5 * 2 + 1] << 8)));
		int num8 = ((!flag2) ? 1 : 2);
		if (num7 + (long)num5 * (long)num8 > num2)
		{
			return hashSet;
		}
		for (int i = 0; i < num5; i++)
		{
			int num9 = (int)(num7 + i * num8);
			hashSet.Add((num8 == 2) ? (body[num9] | (body[num9 + 1] << 8)) : body[num9]);
		}
		return hashSet;
	}

	private static byte[] CopyFontTag(LibFont f, int id)
	{
		Tag tag = f.Tag;
		byte[] array = new byte[6 + tag.Len];
		int num = (tag.Code << 6) | 0x3F;
		array[0] = (byte)(num & 0xFF);
		array[1] = (byte)((num >> 8) & 0xFF);
		array[2] = (byte)(tag.Len & 0xFF);
		array[3] = (byte)((tag.Len >> 8) & 0xFF);
		array[4] = (byte)((tag.Len >> 16) & 0xFF);
		array[5] = (byte)((tag.Len >> 24) & 0xFF);
		array[6] = (byte)(id & 0xFF);
		array[7] = (byte)((id >> 8) & 0xFF);
		Buffer.BlockCopy(f.Body, tag.DataStart + 2, array, 8, tag.Len - 2);
		return array;
	}

	private static bool IsPlainGfx(byte[] b)
	{
		if (b.Length >= 9 && b[0] == 71 && b[1] == 70)
		{
			return b[2] == 88;
		}
		return false;
	}

	private static int SkipRect(byte[] b, int i)
	{
		return i + (5 + (b[i] >> 3) * 4 + 7) / 8;
	}

	private static uint ReadU32(byte[] b, int o)
	{
		return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
	}

	private static List<Tag> ParseTags(byte[] body)
	{
		List<Tag> list = new List<Tag>();
		int num = SkipRect(body, 0) + 4;
		while (num + 2 <= body.Length)
		{
			int tagStart = num;
			int num2 = body[num] | (body[num + 1] << 8);
			num += 2;
			int num3 = num2 >> 6;
			int num4 = num2 & 0x3F;
			if (num4 == 63)
			{
				if (num + 4 > body.Length)
				{
					break;
				}
				num4 = (int)ReadU32(body, num);
				num += 4;
			}
			if (num4 < 0 || num + num4 > body.Length)
			{
				break;
			}
			list.Add(new Tag(num3, tagStart, num, num4));
			num += num4;
			if (num3 == 0)
			{
				break;
			}
		}
		return list;
	}

	private static List<EditField> ParseEditFields(byte[] body, List<Tag> tags)
	{
		List<EditField> list = new List<EditField>();
		foreach (Tag tag in tags)
		{
			if (tag.Code != 37 || tag.Len < 8)
			{
				continue;
			}
			int num = tag.DataStart + tag.Len;
			int id = body[tag.DataStart] | (body[tag.DataStart + 1] << 8);
			int num2 = SkipRect(body, tag.DataStart + 2);
			if (num2 + 4 > num)
			{
				continue;
			}
			int num3 = body[num2];
			int num4 = body[num2 + 1];
			num2 += 2;
			if ((num3 & 1) == 0)
			{
				continue;
			}
			int fontIdOff = num2;
			int fontId = body[num2] | (body[num2 + 1] << 8);
			num2 += 2;
			string text = "";
			try
			{
				if ((num4 & 0x80) != 0)
				{
					num2 = SkipString(body, num2, num);
				}
				num2 += 2;
				if ((num3 & 4) != 0)
				{
					num2 += 4;
				}
				if ((num3 & 2) != 0)
				{
					num2 += 2;
				}
				if ((num4 & 0x20) != 0)
				{
					num2 += 9;
				}
				num2 = SkipString(body, num2, num);
				if ((num3 & 0x80) != 0 && num2 < num)
				{
					int num5 = num2;
					for (; num2 < num && body[num2] != 0; num2++)
					{
					}
					text = Encoding.UTF8.GetString(body, num5, num2 - num5);
					if ((num4 & 2) != 0)
					{
						text = WebUtility.HtmlDecode(Regex.Replace(text, "<[^>]*>", ""));
					}
				}
			}
			catch
			{
				text = "";
			}
			list.Add(new EditField(id, fontIdOff, fontId, text));
		}
		return list;
	}

	private static int SkipString(byte[] b, int o, int end)
	{
		while (o < end && b[o] != 0)
		{
			o++;
		}
		if (o >= end)
		{
			throw new InvalidDataException("unterminated string");
		}
		return o + 1;
	}

	private static Dictionary<string, int> CollectImportedFonts(byte[] body, List<Tag> tags)
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (Tag tag in tags)
		{
			if ((tag.Code != 71 && tag.Code != 57) || tag.Len < 5)
			{
				continue;
			}
			int i = tag.DataStart;
			int num = tag.DataStart + tag.Len;
			int num2 = i;
			for (; i < num && body[i] != 0; i++)
			{
			}
			string a = Encoding.ASCII.GetString(body, num2, i - num2);
			i++;
			if (tag.Code == 71)
			{
				i += 2;
			}
			if (!string.Equals(a, "gfxfontlib.swf", StringComparison.OrdinalIgnoreCase) || i + 2 > num)
			{
				continue;
			}
			int num3 = body[i] | (body[i + 1] << 8);
			i += 2;
			for (int j = 0; j < num3; j++)
			{
				if (i + 2 > num)
				{
					break;
				}
				int value = body[i] | (body[i + 1] << 8);
				i += 2;
				int num4 = i;
				for (; i < num && body[i] != 0; i++)
				{
				}
				string text = Encoding.ASCII.GetString(body, num4, i - num4);
				i++;
				if (!string.IsNullOrEmpty(text))
				{
					dictionary[text] = value;
				}
			}
		}
		return dictionary;
	}

	private static int HeaderEnd(List<Tag> tags)
	{
		HashSet<int> hashSet = new HashSet<int> { 69, 77, 1000, 9, 24, 8 };
		foreach (Tag tag in tags)
		{
			if (!hashSet.Contains(tag.Code))
			{
				return tag.TagStart;
			}
		}
		if (tags.Count <= 0)
		{
			return 0;
		}
		return tags[tags.Count - 1].TagStart;
	}

	private static HashSet<int> CollectUsedIds(byte[] body, List<Tag> tags)
	{
		HashSet<int> hashSet = new HashSet<int>();
		foreach (Tag tag in tags)
		{
			if (DefineTags.Contains(tag.Code) && tag.Len >= 2)
			{
				hashSet.Add(body[tag.DataStart] | (body[tag.DataStart + 1] << 8));
			}
			if ((tag.Code != 71 && tag.Code != 57) || tag.Len < 5)
			{
				continue;
			}
			int i = tag.DataStart;
			int num;
			for (num = tag.DataStart + tag.Len; i < num && body[i] != 0; i++)
			{
			}
			i += 1 + ((tag.Code == 71) ? 2 : 0);
			if (i + 2 > num)
			{
				continue;
			}
			int num2 = body[i] | (body[i + 1] << 8);
			i += 2;
			for (int j = 0; j < num2; j++)
			{
				if (i + 2 > num)
				{
					break;
				}
				hashSet.Add(body[i] | (body[i + 1] << 8));
				for (i += 2; i < num && body[i] != 0; i++)
				{
				}
				i++;
			}
		}
		return hashSet;
	}

	private static byte[] InflateZlib(byte[] data, int offset)
	{
		using MemoryStream stream = new MemoryStream(data, offset, data.Length - offset, writable: false);
		using ZLibStream zLibStream = new ZLibStream(stream, CompressionMode.Decompress);
		using MemoryStream memoryStream = new MemoryStream();
		zLibStream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}
}
