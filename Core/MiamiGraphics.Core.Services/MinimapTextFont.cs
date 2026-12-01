using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MiamiGraphics.Core.Services;

public static class MinimapTextFont
{
	internal sealed record Tag(int Code, int TagStart, int DataStart, int Len);

	private readonly record struct Field(string Name, int CharId, int CharIdOff);

	private readonly record struct EditInfo(int FontIdOff, int FontId, int HeightOff, int Height);

	public const string TextExport = "mgTxtBar";

	private const string DepthBarExport = "depth_bar";

	private const string FontLibUrl = "gfxfontlib.swf";

	private static readonly string[] TextSymbols = new string[2] { "$Font2_cond", "$Font2" };

	private static readonly string[] FieldVars = new string[2] { "distanceToSurfaceTF", "distanceToFloorTF" };

	private const int TextIdBase = 9300;

	private static readonly HashSet<int> DefineTags = new HashSet<int>
	{
		2, 4, 6, 7, 10, 11, 13, 14, 17, 20,
		21, 22, 32, 33, 35, 36, 37, 39, 46, 48,
		60, 63, 75, 78, 83, 84, 90, 91, 1003, 1005,
		1006, 1008, 1010, 1011
	};

	public static byte[] Apply(byte[] gfx, string? customText, List<string> notes)
	{
		string text = Glyphs(MinimapScriptTweaksService.CustomTextValue(customText));
		if (text.Length == 0 || gfx == null || gfx.Length < 9)
		{
			return gfx;
		}
		if (gfx[0] != 71 || gfx[1] != 70 || gfx[2] != 88)
		{
			notes.Add("[Минимапа] Шрифт текста: файл не несжатый GFX - пропущено.");
			return gfx;
		}
		try
		{
			return ApplyCore(gfx, text, notes);
		}
		catch (Exception ex)
		{
			notes.Add($"[Минимапа] Шрифт текста: разбор не удался ({ex.GetType().Name}: {ex.Message}) - текст на шрифте цифр.");
			return gfx;
		}
	}

	private static byte[] ApplyCore(byte[] gfx, string need, List<string> notes)
	{
		byte[] body = new byte[gfx.Length - 8];
		Buffer.BlockCopy(gfx, 8, body, 0, body.Length);
		List<Tag> list = ParseTags(body);
		Dictionary<string, int> dictionary = CollectExports(body, list);
		Dictionary<string, int> dictionary2 = CollectImportedFonts(body, list);
		Dictionary<int, string> dictionary3 = new Dictionary<int, string>();
		foreach (var (value, key) in dictionary2)
		{
			dictionary3.TryAdd(key, value);
		}
		Dictionary<int, Tag> dictionary4 = new Dictionary<int, Tag>();
		foreach (Tag item in list)
		{
			int code = item.Code;
			bool flag = ((code == 48 || code == 75 || code == 1005) ? true : false);
			if (flag && item.Len > 2)
			{
				dictionary4[U16(body, item.DataStart)] = item;
			}
		}
		Dictionary<int, Tag> dictionary5 = new Dictionary<int, Tag>();
		foreach (Tag item2 in list)
		{
			if (item2.Code == 37 && item2.Len > 8)
			{
				dictionary5[U16(body, item2.DataStart)] = item2;
			}
		}
		Dictionary<int, Tag> dictionary6 = new Dictionary<int, Tag>();
		foreach (Tag item3 in list)
		{
			if (item3.Code == 39 && item3.Len >= 4)
			{
				dictionary6[U16(body, item3.DataStart)] = item3;
			}
		}
		if (!dictionary.TryGetValue("depth_bar", out var value2) || !dictionary6.TryGetValue(value2, out var value3))
		{
			notes.Add("[Минимапа] Шрифт текста: у миникарты нет depth_bar - пропущено.");
			return gfx;
		}
		List<Field> list2 = FieldsIn(body, value3, dictionary5);
		Field field = list2.FirstOrDefault((Field f) => f.Name == FieldVars[0]);
		HashSet<int> used;
		int nextId;
		if (field.Name != null && dictionary5.TryGetValue(field.CharId, out var value4))
		{
			EditInfo? editInfo = ReadEdit(body, value4);
			if (editInfo.HasValue)
			{
				EditInfo valueOrDefault = editInfo.GetValueOrDefault();
				string text2 = FontName(body, valueOrDefault.FontId, dictionary3, dictionary4);
				string text3 = Missing(body, valueOrDefault.FontId, need, dictionary3, dictionary4);
				int target = valueOrDefault.FontId;
				string text4 = text2;
				if (text3.Length > 0)
				{
					target = -1;
					string[] textSymbols = TextSymbols;
					foreach (string text5 in textSymbols)
					{
						if (dictionary2.TryGetValue(text5, out var value5))
						{
							target = value5;
							text4 = text5;
							break;
						}
					}
					if (target < 0)
					{
						notes.Add($"[Минимапа] Шрифт текста: у {text2} нет «{text3}», а $Font2_cond/$Font2 миникарта не импортирует - текст оставлен на шрифте цифр.");
						return gfx;
					}
				}
				used = CollectUsedIds(body, list);
				dictionary.TryGetValue("mgTxtBar", out var value6);
				if (value6 > 0 && dictionary6.TryGetValue(value6, out var value7))
				{
					return Retarget(gfx, body, value7, list2, dictionary5, target, text4, valueOrDefault.FontId, dictionary3, dictionary4, notes);
				}
				if (target == valueOrDefault.FontId)
				{
					return gfx;
				}
				nextId = 9300;
				List<byte> list3 = new List<byte>();
				Dictionary<int, int> dictionary7 = new Dictionary<int, int>();
				foreach (Field item4 in list2)
				{
					if (dictionary7.ContainsKey(item4.CharId) || !dictionary5.TryGetValue(item4.CharId, out var value8))
					{
						continue;
					}
					EditInfo? editInfo2 = ReadEdit(body, value8);
					if (editInfo2.HasValue)
					{
						int num2 = NewId();
						dictionary7[item4.CharId] = num2;
						byte[] array = new byte[value8.Len];
						Buffer.BlockCopy(body, value8.DataStart, array, 0, value8.Len);
						W16(array, 0, num2);
						W16(array, editInfo2.Value.FontIdOff - value8.DataStart, target);
						if (editInfo2.Value.HeightOff >= 0)
						{
							W16(array, editInfo2.Value.HeightOff - value8.DataStart, TextHeight(editInfo2.Value.Height, editInfo2.Value.FontId, target, body, dictionary3, dictionary4));
						}
						list3.AddRange(TagBytes(37, array));
					}
				}
				if (dictionary7.Count == 0)
				{
					notes.Add("[Минимапа] Шрифт текста: поля depth_bar не разобрались - текст оставлен на шрифте цифр.");
					return gfx;
				}
				int num3 = NewId();
				byte[] array2 = new byte[value3.Len];
				Buffer.BlockCopy(body, value3.DataStart, array2, 0, value3.Len);
				W16(array2, 0, num3);
				foreach (Field item5 in list2)
				{
					if (dictionary7.TryGetValue(item5.CharId, out var value9))
					{
						W16(array2, item5.CharIdOff - value3.DataStart, value9);
					}
				}
				list3.AddRange(TagBytes(39, array2));
				List<byte> list4 = new List<byte>();
				list4.AddRange(U16Bytes(1));
				list4.AddRange(U16Bytes(num3));
				list4.AddRange(Encoding.ASCII.GetBytes("mgTxtBar"));
				list4.Add(0);
				list3.AddRange(TagBytes(56, list4.ToArray()));
				int num4 = value3.DataStart + value3.Len;
				Tag tag = list.FirstOrDefault((Tag t) => DefinedIds(body, t).Contains(target));
				if ((object)tag != null)
				{
					num4 = Math.Max(num4, tag.DataStart + tag.Len);
				}
				byte[] array3 = new byte[gfx.Length + list3.Count];
				Buffer.BlockCopy(gfx, 0, array3, 0, 8 + num4);
				list3.CopyTo(array3, 8 + num4);
				Buffer.BlockCopy(gfx, 8 + num4, array3, 8 + num4 + list3.Count, body.Length - num4);
				WriteLength(array3);
				notes.Add($"[Минимапа] Шрифт текста: у {text2} (шрифт цифр) нет «{text3}» - тексту своя копия depth_bar ({"mgTxtBar"}, id {num3}) на {text4} (id {target}), цифры не тронуты.");
				return array3;
			}
		}
		notes.Add("[Минимапа] Шрифт текста: поле distanceToSurfaceTF в depth_bar не найдено - пропущено.");
		return gfx;
		int NewId()
		{
			for (; used.Contains(nextId); nextId++)
			{
			}
			used.Add(nextId);
			return nextId++;
		}
	}

	private static byte[] Retarget(byte[] gfx, byte[] body, Tag clone, List<Field> barFields, Dictionary<int, Tag> edits, int target, string targetName, int digitsFont, Dictionary<int, string> idToSymbol, Dictionary<int, Tag> localFonts, List<string> notes)
	{
		byte[] array = (byte[])gfx.Clone();
		int num = 0;
		foreach (Field cf in FieldsIn(body, clone, edits))
		{
			Field field = barFields.FirstOrDefault((Field f) => f.Name == cf.Name);
			if (field.Name == null || field.CharId == cf.CharId || !edits.TryGetValue(cf.CharId, out Tag value) || !edits.TryGetValue(field.CharId, out Tag value2))
			{
				continue;
			}
			EditInfo? editInfo = ReadEdit(body, value);
			EditInfo? editInfo2 = ReadEdit(body, value2);
			if (!editInfo.HasValue || !editInfo2.HasValue)
			{
				continue;
			}
			if (editInfo.Value.FontId != target)
			{
				W16(array, 8 + editInfo.Value.FontIdOff, target);
				num++;
			}
			if (editInfo.Value.HeightOff >= 0 && editInfo2.Value.HeightOff >= 0)
			{
				int num2 = TextHeight(editInfo2.Value.Height, editInfo2.Value.FontId, target, body, idToSymbol, localFonts);
				if (num2 != editInfo.Value.Height)
				{
					W16(array, 8 + editInfo.Value.HeightOff, num2);
					num++;
				}
			}
		}
		if (num == 0)
		{
			return gfx;
		}
		notes.Add((target == digitsFont) ? $"[Минимапа] Шрифт текста: копия {"mgTxtBar"} - снова на шрифте цифр ({targetName})." : $"[Минимапа] Шрифт текста: копия {"mgTxtBar"} - на {targetName} (id {target}), шрифт цифр текст не тянет.");
		return array;
	}

	private static string Glyphs(string text)
	{
		return new string(text.Where((char c) => !char.IsWhiteSpace(c) && !char.IsControl(c)).Distinct().ToArray());
	}

	private static string Missing(byte[] body, int fontId, string need, Dictionary<int, string> idToSymbol, Dictionary<int, Tag> localFonts)
	{
		if (idToSymbol.TryGetValue(fontId, out string value))
		{
			if (!TextSymbols.Contains(value, StringComparer.Ordinal))
			{
				return need;
			}
			return "";
		}
		if (!localFonts.TryGetValue(fontId, out Tag value2))
		{
			return need;
		}
		if (value2.Code == 1005 && IsIconFace(FaceOf(body, value2)))
		{
			return need;
		}
		HashSet<int> own = ((value2.Code == 1005) ? OwnCodes(body, value2) : DefineFontCodes(body, value2));
		return new string(need.Where((char c) => !own.Contains(c)).ToArray());
	}

	private static bool IsIconFace(string face)
	{
		return face.Replace(" ", "").StartsWith("GTAVLeaderBoard", StringComparison.OrdinalIgnoreCase);
	}

	private static string FontName(byte[] body, int fontId, Dictionary<int, string> idToSymbol, Dictionary<int, Tag> localFonts)
	{
		if (idToSymbol.TryGetValue(fontId, out string value))
		{
			return value;
		}
		if (localFonts.TryGetValue(fontId, out Tag value2))
		{
			if (value2.Code == 1005)
			{
				return $"вшитый «{FaceOf(body, value2)}» (id {fontId})";
			}
			return $"вшитый шрифт (id {fontId})";
		}
		return $"шрифт id {fontId}";
	}

	private static string FaceOf(byte[] body, Tag t)
	{
		int i = t.DataStart + 2;
		int num = t.DataStart + t.Len;
		int num2 = i;
		for (; i < num && body[i] != 0; i++)
		{
		}
		return Encoding.ASCII.GetString(body, num2, i - num2);
	}

	internal static HashSet<int> OwnCodes(byte[] body, Tag t)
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
		long num4 = i;
		long num5 = i + num3;
		if (num2 == 0 || num2 > 100000 || num5 + (long)num2 * 8L > num)
		{
			return hashSet;
		}
		List<(int, uint)> list = new List<(int, uint)>((int)num2);
		for (uint num6 = 0u; num6 < num2; num6++)
		{
			int num7 = (int)(num5 + num6 * 8);
			list.Add((body[num7] | (body[num7 + 1] << 8), ReadU32(body, num7 + 4)));
		}
		List<uint> list2 = (from x in list.Select(((int Code, uint Off) x) => x.Off).Distinct()
			orderby x
			select x).ToList();
		Dictionary<uint, string> dictionary = new Dictionary<uint, string>();
		for (int num8 = 0; num8 < list2.Count; num8++)
		{
			long num9 = num4 + list2[num8];
			long num10 = num4 + ((num8 + 1 < list2.Count) ? list2[num8 + 1] : num3);
			if (num9 > num5 || num10 > num5 || num10 < num9)
			{
				dictionary[list2[num8]] = "!" + list2[num8];
			}
			else
			{
				dictionary[list2[num8]] = Convert.ToBase64String(body, (int)num9, (int)(num10 - num9));
			}
		}
		Dictionary<string, int> dictionary2 = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (var item3 in list)
		{
			uint item = item3.Item2;
			dictionary2[dictionary[item]] = dictionary2.GetValueOrDefault(dictionary[item]) + 1;
		}
		KeyValuePair<string, int> keyValuePair = dictionary2.OrderByDescending((KeyValuePair<string, int> kv) => kv.Value).First();
		string b = ((keyValuePair.Value > 2) ? keyValuePair.Key : null);
		foreach (var (item2, key) in list)
		{
			if (!string.Equals(dictionary[key], b, StringComparison.Ordinal))
			{
				hashSet.Add(item2);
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
		int num5 = U16(body, num);
		num += 2;
		bool flag = (num3 & 8) != 0;
		bool flag2 = (num3 & 4) != 0 || t.Code == 75;
		int num6 = (flag ? 4 : 2);
		if (num5 == 0 || num + (num5 + 1) * num6 > num2)
		{
			return hashSet;
		}
		long num7 = num + (flag ? ReadU32(body, num + num5 * num6) : U16(body, num + num5 * 2));
		int num8 = ((!flag2) ? 1 : 2);
		if (num7 + (long)num5 * (long)num8 > num2)
		{
			return hashSet;
		}
		for (int i = 0; i < num5; i++)
		{
			int num9 = (int)(num7 + i * num8);
			hashSet.Add((num8 == 2) ? U16(body, num9) : body[num9]);
		}
		return hashSet;
	}

	private static int TextHeight(int digitsHeight, int digitsFont, int target, byte[] body, Dictionary<int, string> idToSymbol, Dictionary<int, Tag> localFonts)
	{
		if (digitsFont == target)
		{
			return digitsHeight;
		}
		double num = CatalogScale(body, digitsFont, idToSymbol, localFonts);
		double num2 = CatalogScale(body, target, idToSymbol, localFonts);
		return Math.Clamp((int)Math.Round((double)digitsHeight / num * num2), 1, 65535);
	}

	private static double CatalogScale(byte[] body, int fontId, Dictionary<int, string> idToSymbol, Dictionary<int, Tag> localFonts)
	{
		IReadOnlyList<MinimapFontCatalog.Entry> readOnlyList = MinimapFontCatalog.Available();
		if (idToSymbol.TryGetValue(fontId, out string sym))
		{
			MinimapFontCatalog.Entry entry = readOnlyList.FirstOrDefault((MinimapFontCatalog.Entry x) => string.Equals(x.Symbol, sym, StringComparison.Ordinal));
			if ((object)entry != null)
			{
				return MinimapFontCatalog.HeightScale(entry);
			}
			return 1.0;
		}
		if (localFonts.TryGetValue(fontId, out Tag value) && value.Code == 1005)
		{
			foreach (MinimapFontCatalog.Entry item in readOnlyList)
			{
				byte[] array = MinimapFontCatalog.LoadBlob(item);
				if (array != null && array.Length == value.Len - 2 && body.AsSpan(value.DataStart + 2, array.Length).SequenceEqual(array))
				{
					return MinimapFontCatalog.HeightScale(item);
				}
			}
		}
		return 1.0;
	}

	private static ushort U16(byte[] b, int o)
	{
		return (ushort)(b[o] | (b[o + 1] << 8));
	}

	private static uint ReadU32(byte[] b, int o)
	{
		return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
	}

	private static void W16(byte[] b, int o, int v)
	{
		b[o] = (byte)(v & 0xFF);
		b[o + 1] = (byte)((v >> 8) & 0xFF);
	}

	private static byte[] U16Bytes(int v)
	{
		return new byte[2]
		{
			(byte)(v & 0xFF),
			(byte)((v >> 8) & 0xFF)
		};
	}

	private static int SkipRect(byte[] b, int i)
	{
		return i + (5 + (b[i] >> 3) * 4 + 7) / 8;
	}

	private static void WriteLength(byte[] gfx)
	{
		int num = gfx.Length;
		gfx[4] = (byte)(num & 0xFF);
		gfx[5] = (byte)((num >> 8) & 0xFF);
		gfx[6] = (byte)((num >> 16) & 0xFF);
		gfx[7] = (byte)((num >> 24) & 0xFF);
	}

	private static byte[] TagBytes(int code, byte[] data)
	{
		byte[] array = new byte[6 + data.Length];
		int num = (code << 6) | 0x3F;
		array[0] = (byte)(num & 0xFF);
		array[1] = (byte)((num >> 8) & 0xFF);
		array[2] = (byte)(data.Length & 0xFF);
		array[3] = (byte)((data.Length >> 8) & 0xFF);
		array[4] = (byte)((data.Length >> 16) & 0xFF);
		array[5] = (byte)((data.Length >> 24) & 0xFF);
		Buffer.BlockCopy(data, 0, array, 6, data.Length);
		return array;
	}

	internal static List<Tag> ParseTags(byte[] body)
	{
		return ParseRange(body, SkipRect(body, 0) + 4, body.Length);
	}

	private static List<Tag> ParseRange(byte[] body, int from, int to)
	{
		List<Tag> list = new List<Tag>();
		int num = from;
		while (num + 2 <= to)
		{
			int tagStart = num;
			ushort num2 = U16(body, num);
			num += 2;
			int num3 = num2 >> 6;
			int num4 = num2 & 0x3F;
			if (num4 == 63)
			{
				if (num + 4 > to)
				{
					break;
				}
				num4 = (int)ReadU32(body, num);
				num += 4;
			}
			if (num4 < 0 || num + num4 > to)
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

	private static List<Field> FieldsIn(byte[] body, Tag sprite, Dictionary<int, Tag> edits)
	{
		List<Field> list = new List<Field>();
		foreach (Tag item in ParseRange(body, sprite.DataStart + 4, sprite.DataStart + sprite.Len))
		{
			if (item.Code != 26 && item.Code != 70)
			{
				continue;
			}
			int dataStart = item.DataStart;
			int num = item.DataStart + item.Len;
			int num2 = body[dataStart];
			if ((num2 & 2) == 0 || (num2 & 0x20) == 0)
			{
				continue;
			}
			if (item.Code == 70)
			{
				if (dataStart + 4 > num)
				{
					continue;
				}
				int num3 = body[dataStart + 1];
				dataStart += 4;
				if ((num3 & 8) != 0 || (num3 & 0x10) != 0)
				{
					for (; dataStart < num && body[dataStart] != 0; dataStart++)
					{
					}
					dataStart++;
				}
			}
			else
			{
				dataStart += 3;
			}
			if (dataStart + 2 > num)
			{
				continue;
			}
			int charIdOff = dataStart;
			int num4 = U16(body, dataStart);
			if (!edits.ContainsKey(num4))
			{
				continue;
			}
			string name = null;
			string[] fieldVars = FieldVars;
			foreach (string text in fieldVars)
			{
				if (body.AsSpan(item.DataStart, item.Len).IndexOf(Encoding.ASCII.GetBytes(text + "\0")) >= 0)
				{
					name = text;
					break;
				}
			}
			if (name != null && !list.Any((Field r) => r.Name == name))
			{
				list.Add(new Field(name, num4, charIdOff));
			}
		}
		return list;
	}

	private static EditInfo? ReadEdit(byte[] body, Tag t)
	{
		int num = SkipRect(body, t.DataStart + 2);
		if (num + 6 > t.DataStart + t.Len)
		{
			return null;
		}
		byte b = body[num];
		int num2 = body[num + 1];
		num += 2;
		if ((b & 1) == 0)
		{
			return null;
		}
		int fontIdOff = num;
		int fontId = U16(body, num);
		if ((num2 & 0x80) != 0)
		{
			return new EditInfo(fontIdOff, fontId, -1, 0);
		}
		return new EditInfo(fontIdOff, fontId, num + 2, U16(body, num + 2));
	}

	private static Dictionary<string, int> CollectExports(byte[] body, List<Tag> tags)
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (Tag tag in tags)
		{
			if (tag.Code != 56 || tag.Len < 2)
			{
				continue;
			}
			int dataStart = tag.DataStart;
			int num = tag.DataStart + tag.Len;
			int num2 = U16(body, dataStart);
			dataStart += 2;
			for (int i = 0; i < num2; i++)
			{
				if (dataStart + 2 > num)
				{
					break;
				}
				int value = U16(body, dataStart);
				dataStart += 2;
				int num3 = dataStart;
				for (; dataStart < num && body[dataStart] != 0; dataStart++)
				{
				}
				dictionary.TryAdd(Encoding.ASCII.GetString(body, num3, dataStart - num3), value);
				dataStart++;
			}
		}
		return dictionary;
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
			int num3 = U16(body, i);
			i += 2;
			for (int j = 0; j < num3; j++)
			{
				if (i + 2 > num)
				{
					break;
				}
				int value = U16(body, i);
				i += 2;
				int num4 = i;
				for (; i < num && body[i] != 0; i++)
				{
				}
				string text = Encoding.ASCII.GetString(body, num4, i - num4);
				i++;
				if (!string.IsNullOrEmpty(text))
				{
					dictionary.TryAdd(text, value);
				}
			}
		}
		return dictionary;
	}

	private static IEnumerable<int> DefinedIds(byte[] body, Tag t)
	{
		if (DefineTags.Contains(t.Code) && t.Len >= 2)
		{
			yield return U16(body, t.DataStart);
		}
		else
		{
			if ((t.Code != 71 && t.Code != 57) || t.Len < 5)
			{
				yield break;
			}
			int o = t.DataStart;
			int end;
			for (end = t.DataStart + t.Len; o < end && body[o] != 0; o++)
			{
			}
			o += 1 + ((t.Code == 71) ? 2 : 0);
			if (o + 2 > end)
			{
				yield break;
			}
			int cnt = U16(body, o);
			o += 2;
			for (int k = 0; k < cnt; k++)
			{
				if (o + 2 > end)
				{
					break;
				}
				yield return U16(body, o);
				for (o += 2; o < end && body[o] != 0; o++)
				{
				}
				o++;
			}
		}
	}

	private static HashSet<int> CollectUsedIds(byte[] body, List<Tag> tags)
	{
		HashSet<int> hashSet = new HashSet<int>();
		foreach (Tag tag in tags)
		{
			foreach (int item in DefinedIds(body, tag))
			{
				hashSet.Add(item);
			}
		}
		return hashSet;
	}
}
