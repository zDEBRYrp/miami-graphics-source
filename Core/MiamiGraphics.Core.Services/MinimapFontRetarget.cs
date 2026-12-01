using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MiamiGraphics.Core.Services;

public static class MinimapFontRetarget
{
	private sealed record Tag(int Code, int TagStart, int DataStart, int Len);

	private readonly record struct FieldEdit(int FontIdOff, int HeightOff);

	private static readonly string[] FieldVars = new string[2] { "distanceToSurfaceTF", "distanceToFloorTF" };

	private static readonly HashSet<int> DefineTags = new HashSet<int>
	{
		2, 4, 6, 7, 10, 11, 13, 14, 17, 20,
		21, 22, 32, 33, 35, 36, 37, 39, 46, 48,
		60, 63, 75, 78, 83, 84, 90, 91, 1003, 1005,
		1006, 1008, 1010, 1011
	};

	public static byte[] Apply(byte[] gfx, string? fontId, List<string> notes)
	{
		MinimapFontCatalog.Entry entry = MinimapFontCatalog.Find(fontId);
		if ((object)entry == null)
		{
			if (MinimapOwnFont.IsOwn(fontId))
			{
				notes.Add("[Минимапа] Шрифт: свой шрифт не найден на этом ПК - оставлен прежний. Добавь файл шрифта заново.");
			}
			return gfx;
		}
		string symbol = entry.Symbol;
		if (gfx.Length < 9 || gfx[0] != 71 || gfx[1] != 70 || gfx[2] != 88)
		{
			notes.Add("[Минимапа] Шрифт: файл не несжатый GFX - пропущено.");
			return gfx;
		}
		byte[] body = gfx.Skip(8).ToArray();
		List<Tag> tags;
		try
		{
			tags = ParseTags(body);
		}
		catch (Exception ex)
		{
			notes.Add("[Минимапа] Шрифт: разбор тегов не удался (" + ex.Message + ").");
			return gfx;
		}
		Dictionary<string, int> dictionary = CollectImportedFonts(body, tags);
		Dictionary<int, MinimapFontCatalog.Entry> dictionary2 = CollectEmbeddedCatalogFonts(body, tags, entry);
		byte[] array = null;
		if (!dictionary.TryGetValue(symbol, out var targetId))
		{
			KeyValuePair<int, MinimapFontCatalog.Entry> keyValuePair = dictionary2.FirstOrDefault((KeyValuePair<int, MinimapFontCatalog.Entry> keyValuePair2) => string.Equals(keyValuePair2.Value.Id, entry.Id, StringComparison.Ordinal));
			if ((object)keyValuePair.Value != null)
			{
				targetId = keyValuePair.Key;
			}
			else
			{
				byte[] array2 = MinimapFontCatalog.LoadBlob(entry);
				if (array2 == null || array2.Length < 16)
				{
					notes.Add("[Минимапа] Шрифт " + symbol + ": этой миникартой не импортирован и вшить нечего - оставлен прежний.");
					return gfx;
				}
				targetId = FreeCharacterId(body, tags);
				array = BuildCompactedFontTag(targetId, array2);
			}
		}
		Dictionary<int, MinimapFontCatalog.Entry> dictionary3 = new Dictionary<int, MinimapFontCatalog.Entry>();
		foreach (KeyValuePair<string, int> kv in dictionary)
		{
			MinimapFontCatalog.Entry entry2 = MinimapFontCatalog.Available().FirstOrDefault((MinimapFontCatalog.Entry x) => string.Equals(x.Symbol, kv.Key, StringComparison.Ordinal));
			if ((object)entry2 != null)
			{
				dictionary3[kv.Value] = entry2;
			}
		}
		foreach (KeyValuePair<int, MinimapFontCatalog.Entry> item in dictionary2)
		{
			dictionary3[item.Key] = item.Value;
		}
		List<FieldEdit> list = FindFieldFontOffsets(body, tags);
		if (list.Count == 0)
		{
			notes.Add("[Минимапа] Шрифт: поля цифр (distanceToSurfaceTF/FloorTF) не найдены - пропущено.");
			return gfx;
		}
		if (list.All((FieldEdit e) => (body[e.FontIdOff] | (body[e.FontIdOff + 1] << 8)) == targetId))
		{
			notes.Add($"[Минимапа] Шрифт: {symbol} уже стоит (id {targetId}) - повторный прогон пропущен.");
			return gfx;
		}
		int num = ((array != null) ? HeaderEnd(tags) : 0);
		int num2 = array?.Length ?? 0;
		List<byte> list2 = new List<byte>(gfx.Length + num2 + 16);
		list2.AddRange(gfx.Take(8));
		if (array == null)
		{
			list2.AddRange(body);
		}
		else
		{
			list2.AddRange(body.Take(num));
			list2.AddRange(array);
			list2.AddRange(body.Skip(num));
		}
		double num3 = MinimapFontCatalog.HeightScale(entry);
		int num4 = 0;
		foreach (FieldEdit item2 in list)
		{
			int num5 = 8 + item2.FontIdOff + ((item2.FontIdOff >= num) ? num2 : 0);
			int num6 = list2[num5] | (list2[num5 + 1] << 8);
			if (num6 == targetId)
			{
				num4++;
				continue;
			}
			list2[num5] = (byte)(targetId & 0xFF);
			list2[num5 + 1] = (byte)((targetId >> 8) & 0xFF);
			if (item2.HeightOff >= 0)
			{
				double num7 = (dictionary3.TryGetValue(num6, out var value) ? MinimapFontCatalog.HeightScale(value) : 1.0);
				int num8 = 8 + item2.HeightOff + ((item2.HeightOff >= num) ? num2 : 0);
				int num9 = list2[num8] | (list2[num8 + 1] << 8);
				int num10 = Math.Clamp((int)Math.Round((double)num9 / num7 * num3), 1, 65535);
				if (num10 != num9)
				{
					list2[num8] = (byte)(num10 & 0xFF);
					list2[num8 + 1] = (byte)((num10 >> 8) & 0xFF);
				}
			}
		}
		bool flag = Math.Abs(num3 - 1.0) > 1E-06;
		int count = list2.Count;
		list2[4] = (byte)(count & 0xFF);
		list2[5] = (byte)((count >> 8) & 0xFF);
		list2[6] = (byte)((count >> 16) & 0xFF);
		list2[7] = (byte)((count >> 24) & 0xFF);
		string value2 = (flag ? $", кегль ×{num3:0.###} под метрики шрифта" : "");
		string value3 = ((num4 > 0) ? $" (ещё {num4} уже стояло)" : "");
		notes.Add((array == null) ? $"[Минимапа] Шрифт: {symbol} (id {targetId}), полей изменено: {list.Count - num4}{value3}{value2}." : $"[Минимапа] Шрифт: {symbol} вшит тегом 1005 (id {targetId}, {array.Length:N0} б), полей изменено: {list.Count - num4}{value3}{value2}.");
		return list2.ToArray();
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

	private static int FreeCharacterId(byte[] body, List<Tag> tags)
	{
		HashSet<int> hashSet = CollectUsedIds(body, tags);
		int i;
		for (i = 9100; hashSet.Contains(i); i++)
		{
		}
		return i;
	}

	private static byte[] BuildCompactedFontTag(int id, byte[] blob)
	{
		int num = blob.Length + 2;
		List<byte> list = new List<byte>(num + 6);
		int num2 = 64383;
		list.Add((byte)(num2 & 0xFF));
		list.Add((byte)((num2 >> 8) & 0xFF));
		list.Add((byte)(num & 0xFF));
		list.Add((byte)((num >> 8) & 0xFF));
		list.Add((byte)((num >> 16) & 0xFF));
		list.Add((byte)((num >> 24) & 0xFF));
		list.Add((byte)(id & 0xFF));
		list.Add((byte)((id >> 8) & 0xFF));
		list.AddRange(blob);
		return list.ToArray();
	}

	private static int SkipRect(byte[] b, int i)
	{
		return i + (5 + (b[i] >> 3) * 4 + 7) / 8;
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
				num4 = body[num] | (body[num + 1] << 8) | (body[num + 2] << 16) | (body[num + 3] << 24);
				num += 4;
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

	private static Dictionary<string, int> CollectImportedFonts(byte[] body, List<Tag> tags)
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (Tag tag in tags)
		{
			if (tag.Code != 71 || tag.Len < 5)
			{
				continue;
			}
			int i = tag.DataStart;
			int num;
			for (num = tag.DataStart + tag.Len; i < num && body[i] != 0; i++)
			{
			}
			i += 3;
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
				int value = body[i] | (body[i + 1] << 8);
				i += 2;
				int num3 = i;
				for (; i < num && body[i] != 0; i++)
				{
				}
				string text = Encoding.ASCII.GetString(body, num3, i - num3);
				i++;
				if (!string.IsNullOrEmpty(text))
				{
					dictionary[text] = value;
				}
			}
		}
		return dictionary;
	}

	private static Dictionary<int, MinimapFontCatalog.Entry> CollectEmbeddedCatalogFonts(byte[] body, List<Tag> tags, MinimapFontCatalog.Entry? target = null)
	{
		Dictionary<int, MinimapFontCatalog.Entry> dictionary = new Dictionary<int, MinimapFontCatalog.Entry>();
		List<MinimapFontCatalog.Entry> list = MinimapFontCatalog.Available().ToList();
		if ((object)target != null && MinimapOwnFont.IsOwn(target.Id))
		{
			list.Add(target);
		}
		foreach (Tag tag in tags)
		{
			if (tag.Code != 1005 || tag.Len < 4)
			{
				continue;
			}
			int key = body[tag.DataStart] | (body[tag.DataStart + 1] << 8);
			foreach (MinimapFontCatalog.Entry item in list)
			{
				if (string.IsNullOrEmpty(item.Blob))
				{
					continue;
				}
				byte[] array = MinimapFontCatalog.LoadBlob(item);
				if (array == null || array.Length != tag.Len - 2)
				{
					continue;
				}
				bool flag = true;
				for (int i = 0; i < array.Length; i++)
				{
					if (body[tag.DataStart + 2 + i] != array[i])
					{
						flag = false;
						break;
					}
				}
				if (flag)
				{
					dictionary[key] = item;
					break;
				}
			}
		}
		return dictionary;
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
		}
		foreach (KeyValuePair<string, int> item in CollectImportedFonts(body, tags))
		{
			hashSet.Add(item.Value);
		}
		return hashSet;
	}

	private static List<FieldEdit> FindFieldFontOffsets(byte[] body, List<Tag> tags)
	{
		byte[][] source = FieldVars.Select((string v) => Encoding.ASCII.GetBytes(v)).ToArray();
		HashSet<int> hashSet = new HashSet<int>();
		foreach (Tag tag in tags)
		{
			if (tag.Code != 39 || tag.Len < 4)
			{
				continue;
			}
			foreach (Tag inner in ParseRange(body, tag.DataStart + 4, tag.DataStart + tag.Len))
			{
				if ((inner.Code == 26 || inner.Code == 70) && source.Any((byte[] n) => Contains(body, inner.DataStart, inner.Len, n)) && (body[inner.DataStart] & 2) != 0)
				{
					int num = inner.DataStart + ((inner.Code == 70) ? 4 : 3);
					if (num + 2 <= inner.DataStart + inner.Len)
					{
						hashSet.Add(body[num] | (body[num + 1] << 8));
					}
				}
			}
		}
		if (hashSet.Count == 0)
		{
			return new List<FieldEdit>();
		}
		List<FieldEdit> list = new List<FieldEdit>();
		foreach (Tag tag2 in tags)
		{
			if (tag2.Code != 37 || tag2.Len < 8)
			{
				continue;
			}
			int item = body[tag2.DataStart] | (body[tag2.DataStart + 1] << 8);
			if (hashSet.Contains(item))
			{
				int num2 = SkipRect(body, tag2.DataStart + 2);
				int num3 = body[num2] | (body[num2 + 1] << 8);
				num2 += 2;
				if ((num3 & 1) != 0)
				{
					int heightOff = (((num3 & 0x8000) == 0) ? (num2 + 2) : (-1));
					list.Add(new FieldEdit(num2, heightOff));
				}
			}
		}
		return list;
	}

	private static List<Tag> ParseRange(byte[] body, int from, int to)
	{
		List<Tag> list = new List<Tag>();
		int num = from;
		while (num + 2 <= to)
		{
			int tagStart = num;
			int num2 = body[num] | (body[num + 1] << 8);
			num += 2;
			int num3 = num2 >> 6;
			int num4 = num2 & 0x3F;
			if (num4 == 63)
			{
				if (num + 4 > to)
				{
					break;
				}
				num4 = body[num] | (body[num + 1] << 8) | (body[num + 2] << 16) | (body[num + 3] << 24);
				num += 4;
			}
			if (num + num4 > to)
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

	private static bool Contains(byte[] hay, int start, int len, byte[] needle)
	{
		int num = start + len - needle.Length;
		for (int i = start; i <= num; i++)
		{
			int j;
			for (j = 0; j < needle.Length && hay[i + j] == needle[j]; j++)
			{
			}
			if (j == needle.Length)
			{
				return true;
			}
		}
		return false;
	}
}
