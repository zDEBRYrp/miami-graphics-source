using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MiamiGraphics.Core.Services.GameFonts;

public static class GameFontLib
{
	public sealed record FontTag(string Symbol, ushort CharId, int Code, string Face, int BodyLength, string BodySha);

	private sealed record Tag(int Code, int Start, int HeaderLength, int Length);

	private sealed class FontTables
	{
		private readonly byte[] _body;

		private readonly List<Tag> _tags;

		private readonly Dictionary<ushort, string> _symbolById = new Dictionary<ushort, string>();

		private readonly Dictionary<ushort, ushort[]?> _codes = new Dictionary<ushort, ushort[]>();

		public FontTables(byte[] body, List<Tag> tags, Dictionary<string, ushort> exports)
		{
			_body = body;
			_tags = tags;
			foreach (var (value, key) in exports)
			{
				_symbolById.TryAdd(key, value);
			}
		}

		public (string sign, List<string> symbols)? Sign(Tag t)
		{
			List<(ushort, int[])> list;
			try
			{
				list = DecodeText(_body, t);
			}
			catch
			{
				return null;
			}
			if (list == null || list.Count == 0)
			{
				return null;
			}
			List<string> list2 = new List<string>();
			List<string> list3 = new List<string>();
			foreach (var (num, array) in list)
			{
				if (!_symbolById.TryGetValue(num, out string value))
				{
					return null;
				}
				ushort[] array2 = Codes(num);
				if (array2 == null)
				{
					return null;
				}
				StringBuilder stringBuilder = new StringBuilder(value).Append(':');
				int[] array3 = array;
				foreach (int num2 in array3)
				{
					if (num2 >= array2.Length)
					{
						return null;
					}
					stringBuilder.Append((char)array2[num2]);
				}
				list2.Add(stringBuilder.ToString());
				if (!list3.Contains(value))
				{
					list3.Add(value);
				}
			}
			return (string.Join("|", list2), list3);
		}

		private ushort[]? Codes(ushort fontId)
		{
			if (_codes.TryGetValue(fontId, out ushort[] value))
			{
				return value;
			}
			value = null;
			Tag tag = FindFontTag(_body, _tags, fontId);
			if ((object)tag != null && tag.Code == 1005)
			{
				int num = tag.Start + tag.HeaderLength + 2;
				int num2 = tag.Start + tag.HeaderLength + tag.Length;
				int num3 = Array.IndexOf(_body, (byte)0, num, num2 - num);
				if (num3 >= 0 && num3 + 1 + 10 + 8 <= num2)
				{
					int num4 = num3 + 1 + 10;
					uint num5 = BitConverter.ToUInt32(_body, num4);
					uint num6 = BitConverter.ToUInt32(_body, num4 + 4);
					long num7 = (long)num4 + 8L + num6;
					if (num5 != 0 && num5 < 100000 && num7 + (long)num5 * 8L <= num2)
					{
						value = new ushort[num5];
						for (int i = 0; i < num5; i++)
						{
							value[i] = BitConverter.ToUInt16(_body, (int)(num7 + (long)i * 8L));
						}
					}
				}
			}
			_codes[fontId] = value;
			return value;
		}
	}

	private sealed class BitReader
	{
		private readonly byte[] _b;

		private long _bit;

		public int AlignedByte => (int)((_bit + 7) / 8);

		public BitReader(byte[] b, int bytePos)
		{
			_b = b;
			_bit = (long)bytePos * 8L;
		}

		public int U(int n)
		{
			int num = 0;
			int num2 = 0;
			while (num2 < n)
			{
				num = (num << 1) | ((_b[_bit >> 3] >> 7 - (int)(_bit & 7)) & 1);
				num2++;
				_bit++;
			}
			return num;
		}
	}

	private sealed class NametagSource
	{
		public required string Label { get; init; }

		public required string Face { get; init; }

		public required byte[] Tail { get; init; }

		public required ushort Flags { get; init; }

		public required uint NumGlyphs { get; init; }

		public required long Table { get; init; }

		public required int NameLength { get; init; }

		public static NametagSource From(GameFontBody src, string label)
		{
			if (src.Code != 1005)
			{
				throw new InvalidDataException($"{label}: тег {src.Code}, а нужен 1005");
			}
			byte[] data = src.Data;
			int num = Array.IndexOf(data, (byte)0);
			if (num <= 0 || num + 1 + 18 > data.Length)
			{
				throw new InvalidDataException(label + ": не разобрать имя гарнитуры");
			}
			byte[] array = data.AsSpan(num + 1).ToArray();
			uint num2 = BitConverter.ToUInt32(array, 10);
			uint num3 = BitConverter.ToUInt32(array, 14);
			long num4 = 18L + (long)num3;
			if (num2 > 100000 || num4 + (long)num2 * 8L > array.Length)
			{
				throw new InvalidDataException(label + ": таблица глифов за концом тега");
			}
			uint num5 = ((num2 != 0) ? BitConverter.ToUInt32(array, (int)num4 + 4) : 0u);
			if (num2 != 0 && num5 != num + 1 + 18)
			{
				throw new InvalidDataException($"{label}: первый глиф по смещению {num5}, ждали {num + 1 + 18} - раскладка не та");
			}
			return new NametagSource
			{
				Label = label,
				Face = Encoding.Latin1.GetString(data, 0, num),
				Tail = array,
				Flags = BitConverter.ToUInt16(array, 0),
				NumGlyphs = num2,
				Table = num4,
				NameLength = num
			};
		}

		public byte[] Clone(ushort id, string name, bool bold)
		{
			byte[] bytes = Encoding.Latin1.GetBytes(name);
			byte[] array = (byte[])Tail.Clone();
			ushort value = (ushort)(bold ? (Flags | 2) : (Flags & -3));
			BitConverter.TryWriteBytes(array.AsSpan(0, 2), value);
			int num = bytes.Length - NameLength;
			for (int i = 0; i < NumGlyphs; i++)
			{
				int num2 = (int)(Table + (long)i * 8L) + 4;
				BitConverter.TryWriteBytes(array.AsSpan(num2, 4), (uint)(BitConverter.ToUInt32(array, num2) + num));
			}
			using MemoryStream memoryStream = new MemoryStream(2 + bytes.Length + 1 + array.Length);
			WriteU16(memoryStream, id);
			memoryStream.Write(bytes);
			memoryStream.WriteByte(0);
			memoryStream.Write(array);
			return memoryStream.ToArray();
		}
	}

	public const string LibPath = "x64/data/cdimages/scaleform_platform_pc.rpf/font_lib_efigs_pc.gfx";

	private const int TagCompactedFont = 1005;

	private const int TagExportAssets = 56;

	private const int TagDefineText = 11;

	private const int TagDefineText2 = 33;

	private static readonly int[] FontCodes = new int[6] { 1005, 10, 48, 62, 75, 91 };

	public static readonly IReadOnlyList<string> NametagFaces = new string[4] { "ProximaNova_Semibold", "ProximaNova_Bold", "ProximaNovaCond_Semibold", "ProximaNovaCond_Bold" };

	private const ushort FlagBold = 2;

	public static string ShortSha(byte[] data)
	{
		return Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant().Substring(0, 16);
	}

	public static IReadOnlyList<FontTag> Read(byte[] gfx)
	{
		byte[] item = Unpack(gfx).body;
		List<Tag> list = ParseTags(item);
		Dictionary<string, ushort> dictionary = ReadExports(item, list);
		List<FontTag> list2 = new List<FontTag>();
		foreach (Tag item2 in list)
		{
			if (!Enumerable.Contains(FontCodes, item2.Code) || item2.Length < 2)
			{
				continue;
			}
			ushort num = BitConverter.ToUInt16(item, item2.Start + item2.HeaderLength);
			foreach (var (symbol, num3) in dictionary)
			{
				if (num3 == num)
				{
					byte[] array = item.AsSpan(item2.Start + item2.HeaderLength + 2, item2.Length - 2).ToArray();
					list2.Add(new FontTag(symbol, num, item2.Code, FaceOf(item2.Code, array), array.Length, ShortSha(array)));
				}
			}
		}
		return list2;
	}

	public static Dictionary<string, GameFontBody> ExtractBodies(byte[] gfx, IEnumerable<string> symbols)
	{
		byte[] item = Unpack(gfx).body;
		List<Tag> tags = ParseTags(item);
		Dictionary<string, ushort> dictionary = ReadExports(item, tags);
		Dictionary<string, GameFontBody> dictionary2 = new Dictionary<string, GameFontBody>(StringComparer.Ordinal);
		foreach (string item2 in symbols.Distinct(StringComparer.Ordinal))
		{
			if (dictionary.TryGetValue(item2, out var value))
			{
				Tag tag = FindFontTag(item, tags, value);
				if ((object)tag != null)
				{
					dictionary2[item2] = new GameFontBody(tag.Code, item.AsSpan(tag.Start + tag.HeaderLength + 2, tag.Length - 2).ToArray());
				}
			}
		}
		return dictionary2;
	}

	public static List<GameFontText> ExtractTexts(byte[] gfx, IEnumerable<string> symbols)
	{
		byte[] item = Unpack(gfx).body;
		List<Tag> list = ParseTags(item);
		Dictionary<string, ushort> exports = ReadExports(item, list);
		HashSet<string> wanted = new HashSet<string>(symbols, StringComparer.Ordinal);
		List<GameFontText> list2 = new List<GameFontText>();
		FontTables fontTables = new FontTables(item, list, exports);
		foreach (Tag item2 in list)
		{
			int code = item2.Code;
			bool flag = ((code == 11 || code == 33) ? true : false);
			if (flag && item2.Length >= 2)
			{
				(string, List<string>)? tuple = fontTables.Sign(item2);
				if (tuple.HasValue && !tuple.Value.Item2.Any((string s) => !wanted.Contains(s)))
				{
					list2.Add(new GameFontText(BitConverter.ToUInt16(item, item2.Start + item2.HeaderLength), item2.Code, tuple.Value.Item1, item.AsSpan(item2.Start + item2.HeaderLength, item2.Length).ToArray()));
				}
			}
		}
		return list2;
	}

	public static byte[] Splice(byte[] gfx, IReadOnlyDictionary<string, GameFontBody> bodies, IReadOnlyCollection<GameFontText>? texts = null)
	{
		(byte[] body, bool compressed) tuple = Unpack(gfx);
		byte[] item = tuple.body;
		bool item2 = tuple.compressed;
		List<Tag> list = ParseTags(item);
		Dictionary<string, ushort> dictionary = ReadExports(item, list);
		Dictionary<int, GameFontText> dictionary2 = MatchTexts(item, list, dictionary, bodies, texts);
		Dictionary<int, GameFontBody> dictionary3 = new Dictionary<int, GameFontBody>();
		foreach (var (text2, gameFontBody2) in bodies)
		{
			if (!dictionary.TryGetValue(text2, out var value))
			{
				throw new InvalidDataException("в библиотеке нет шрифта " + text2);
			}
			Tag tag = FindFontTag(item, list, value) ?? throw new InvalidDataException("у " + text2 + " нет тега шрифта");
			if (tag.Code != gameFontBody2.Code)
			{
				throw new InvalidDataException($"{text2}: тег {tag.Code} в библиотеке, а набор везёт тег {gameFontBody2.Code}");
			}
			dictionary3[tag.Start] = gameFontBody2;
		}
		using MemoryStream memoryStream = new MemoryStream(item.Length + bodies.Values.Sum((GameFontBody b) => b.Data.Length));
		int count = ((list.Count > 0) ? list[0].Start : item.Length);
		memoryStream.Write(item, 0, count);
		foreach (Tag item3 in list)
		{
			GameFontBody value3;
			if (dictionary2.TryGetValue(item3.Start, out var value2))
			{
				if (item3.HeaderLength == 2 && value2.Data.Length < 63)
				{
					WriteU16(memoryStream, (ushort)((item3.Code << 6) | value2.Data.Length));
				}
				else
				{
					WriteU16(memoryStream, (ushort)((item3.Code << 6) | 0x3F));
					WriteU32(memoryStream, (uint)value2.Data.Length);
				}
				memoryStream.Write(value2.Data);
			}
			else if (!dictionary3.TryGetValue(item3.Start, out value3))
			{
				memoryStream.Write(item, item3.Start, item3.HeaderLength + item3.Length);
			}
			else
			{
				ushort v = BitConverter.ToUInt16(item, item3.Start + item3.HeaderLength);
				int v2 = value3.Data.Length + 2;
				WriteU16(memoryStream, (ushort)((item3.Code << 6) | 0x3F));
				WriteU32(memoryStream, (uint)v2);
				WriteU16(memoryStream, v);
				memoryStream.Write(value3.Data);
			}
		}
		int num;
		if (list.Count <= 0)
		{
			num = item.Length;
		}
		else
		{
			num = list[list.Count - 1].Start + list[list.Count - 1].HeaderLength + list[list.Count - 1].Length;
		}
		int num2 = num;
		if (num2 < item.Length)
		{
			memoryStream.Write(item, num2, item.Length - num2);
		}
		return Pack(gfx, memoryStream.ToArray(), item2);
	}

	private static Dictionary<int, GameFontText> MatchTexts(byte[] body, List<Tag> tags, Dictionary<string, ushort> exports, IReadOnlyDictionary<string, GameFontBody> bodies, IReadOnlyCollection<GameFontText>? texts)
	{
		Dictionary<int, GameFontText> dictionary = new Dictionary<int, GameFontText>();
		if (texts == null || texts.Count == 0)
		{
			return dictionary;
		}
		Dictionary<(ushort, int), GameFontText> dictionary2 = new Dictionary<(ushort, int), GameFontText>();
		foreach (GameFontText text in texts)
		{
			dictionary2[(text.CharId, text.Code)] = text;
		}
		FontTables fontTables = new FontTables(body, tags, exports);
		foreach (Tag tag in tags)
		{
			int code = tag.Code;
			bool flag = ((code == 11 || code == 33) ? true : false);
			if (flag && tag.Length >= 2 && dictionary2.TryGetValue((BitConverter.ToUInt16(body, tag.Start + tag.HeaderLength), tag.Code), out var value))
			{
				(string, List<string>)? tuple = fontTables.Sign(tag);
				if (tuple.HasValue && !(tuple.Value.Item1 != value.Sign) && !tuple.Value.Item2.Any((string s) => !bodies.ContainsKey(s)))
				{
					dictionary[tag.Start] = value;
				}
			}
		}
		return dictionary;
	}

	private static List<(ushort font, int[] glyphs)>? DecodeText(byte[] body, Tag t)
	{
		int num = t.Start + t.HeaderLength;
		int num2 = num + t.Length;
		num += 2;
		num += (5 + 4 * (body[num] >> 3) + 7) / 8;
		BitReader bitReader = new BitReader(body, num);
		if (bitReader.U(1) == 1)
		{
			int n = bitReader.U(5);
			bitReader.U(n);
			bitReader.U(n);
		}
		if (bitReader.U(1) == 1)
		{
			int n2 = bitReader.U(5);
			bitReader.U(n2);
			bitReader.U(n2);
		}
		int n3 = bitReader.U(5);
		bitReader.U(n3);
		bitReader.U(n3);
		num = bitReader.AlignedByte;
		int n4 = body[num];
		int n5 = body[num + 1];
		num += 2;
		List<(ushort, int[])> list = new List<(ushort, int[])>();
		ushort? num3 = null;
		while (num < num2)
		{
			byte b = body[num];
			if (b == 0)
			{
				return list;
			}
			if ((b & 0x80) == 0)
			{
				return null;
			}
			num++;
			if ((b & 8) != 0)
			{
				num3 = BitConverter.ToUInt16(body, num);
				num += 2;
			}
			if ((b & 4) != 0)
			{
				num += ((t.Code == 33) ? 4 : 3);
			}
			if ((b & 1) != 0)
			{
				num += 2;
			}
			if ((b & 2) != 0)
			{
				num += 2;
			}
			if ((b & 8) != 0)
			{
				num += 2;
			}
			if (!num3.HasValue || num >= num2)
			{
				return null;
			}
			int num4 = body[num++];
			BitReader bitReader2 = new BitReader(body, num);
			int[] array = new int[num4];
			for (int i = 0; i < num4; i++)
			{
				array[i] = bitReader2.U(n4);
				bitReader2.U(n5);
			}
			num = bitReader2.AlignedByte;
			list.Add((num3.Value, array));
		}
		return null;
	}

	private static (byte[] body, bool compressed) Unpack(byte[] gfx)
	{
		if (gfx == null || gfx.Length < 16)
		{
			throw new InvalidDataException("не библиотека Scaleform");
		}
		string text = Encoding.ASCII.GetString(gfx, 0, 3);
		if ((text == "GFX" || text == "FWS") ? true : false)
		{
			return (body: gfx.AsSpan(8).ToArray(), compressed: false);
		}
		if ((text == "CFX" || text == "CWS") ? true : false)
		{
			using (ZLibStream zLibStream = new ZLibStream(new MemoryStream(gfx, 8, gfx.Length - 8), CompressionMode.Decompress))
			{
				using MemoryStream memoryStream = new MemoryStream();
				zLibStream.CopyTo(memoryStream);
				return (body: memoryStream.ToArray(), compressed: true);
			}
		}
		throw new InvalidDataException("не библиотека Scaleform");
	}

	private static byte[] Pack(byte[] original, byte[] body, bool compressed)
	{
		using MemoryStream memoryStream = new MemoryStream(body.Length + 8);
		memoryStream.Write(original, 0, 4);
		WriteU32(memoryStream, (uint)(body.Length + 8));
		if (!compressed)
		{
			memoryStream.Write(body);
		}
		else
		{
			using ZLibStream zLibStream = new ZLibStream(memoryStream, CompressionLevel.Optimal, leaveOpen: true);
			zLibStream.Write(body);
		}
		return memoryStream.ToArray();
	}

	private static List<Tag> ParseTags(byte[] body)
	{
		int num = body[0] >> 3;
		int num2 = (5 + 4 * num + 7) / 8 + 4;
		List<Tag> list = new List<Tag>();
		while (num2 + 2 <= body.Length)
		{
			int num3 = num2;
			ushort num4 = BitConverter.ToUInt16(body, num2);
			num2 += 2;
			int num5 = num4 >> 6;
			int num6 = num4 & 0x3F;
			if (num6 == 63)
			{
				if (num2 + 4 > body.Length)
				{
					throw new InvalidDataException("обрезанный заголовок тега");
				}
				uint num7 = BitConverter.ToUInt32(body, num2);
				num2 += 4;
				if (num7 > (uint)(body.Length - num2))
				{
					throw new InvalidDataException($"тег {num5} выходит за конец файла");
				}
				num6 = (int)num7;
			}
			if (num6 > body.Length - num2)
			{
				throw new InvalidDataException($"тег {num5} выходит за конец файла");
			}
			list.Add(new Tag(num5, num3, num2 - num3, num6));
			num2 += num6;
			if (num5 == 0)
			{
				break;
			}
		}
		return list;
	}

	private static Dictionary<string, ushort> ReadExports(byte[] body, List<Tag> tags)
	{
		Dictionary<string, ushort> dictionary = new Dictionary<string, ushort>(StringComparer.Ordinal);
		foreach (Tag tag in tags)
		{
			if (tag.Code != 56)
			{
				continue;
			}
			int num = tag.Start + tag.HeaderLength;
			int num2 = num + tag.Length;
			int num3 = BitConverter.ToUInt16(body, num);
			num += 2;
			for (int i = 0; i < num3; i++)
			{
				if (num + 2 >= num2)
				{
					break;
				}
				ushort value = BitConverter.ToUInt16(body, num);
				num += 2;
				int num4 = Array.IndexOf(body, (byte)0, num, num2 - num);
				if (num4 < 0)
				{
					break;
				}
				dictionary[Encoding.Latin1.GetString(body, num, num4 - num)] = value;
				num = num4 + 1;
			}
		}
		return dictionary;
	}

	private static Tag? FindFontTag(byte[] body, List<Tag> tags, ushort id)
	{
		return tags.FirstOrDefault((Tag t) => Enumerable.Contains(FontCodes, t.Code) && t.Length >= 2 && BitConverter.ToUInt16(body, t.Start + t.HeaderLength) == id);
	}

	private static string FaceOf(int code, byte[] data)
	{
		try
		{
			bool flag;
			switch (code)
			{
			case 1005:
			{
				int num = Array.IndexOf(data, (byte)0);
				return (num > 0) ? Encoding.Latin1.GetString(data, 0, num) : "";
			}
			case 48:
			case 75:
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag && data.Length > 3)
			{
				return Encoding.Latin1.GetString(data, 3, Math.Min(data[2], data.Length - 3)).TrimEnd('\0');
			}
		}
		catch
		{
		}
		return "";
	}

	private static void WriteU16(Stream s, ushort v)
	{
		s.WriteByte((byte)v);
		s.WriteByte((byte)(v >> 8));
	}

	private static void WriteU32(Stream s, uint v)
	{
		Span<byte> span = stackalloc byte[4];
		BitConverter.TryWriteBytes(span, v);
		s.Write(span);
	}

	public static bool IsCondNametagFace(string face)
	{
		return face.StartsWith("ProximaNovaCond", StringComparison.OrdinalIgnoreCase);
	}

	public static bool HasNametagFaces(byte[] gfx)
	{
		byte[] item = Unpack(gfx).body;
		return NametagFontIds(item, ParseTags(item)).Count > 0;
	}

	public static (GameFontBody Main, GameFontBody? Cond)? NametagSources(IReadOnlyDictionary<string, GameFontBody> bodies)
	{
		if (!bodies.TryGetValue(GameFontSlots.SymbolOf("text"), out GameFontBody value))
		{
			return null;
		}
		bodies.TryGetValue(GameFontSlots.SymbolOf("cond"), out GameFontBody value2);
		return (value, value2);
	}

	public static bool CanMakeNametagFace(GameFontBody? src)
	{
		if ((object)src == null)
		{
			return false;
		}
		try
		{
			NametagSource.From(src, "?");
			return true;
		}
		catch (InvalidDataException)
		{
			return false;
		}
	}

	public static byte[] RemoveNametagFaces(byte[] gfx)
	{
		(byte[] body, bool compressed) tuple = Unpack(gfx);
		byte[] item = tuple.body;
		bool item2 = tuple.compressed;
		List<Tag> tags = ParseTags(item);
		HashSet<ushort> hashSet = NametagFontIds(item, tags);
		if (hashSet.Count != 0)
		{
			return Pack(gfx, StripFonts(item, tags, hashSet), item2);
		}
		return gfx;
	}

	public static byte[] ApplyNametagFaces(byte[] gfx, GameFontBody main, GameFontBody? cond, List<string>? log = null)
	{
		NametagSource nametagSource = NametagSource.From(main, "основной");
		NametagSource nametagSource2 = (((object)cond == null) ? nametagSource : NametagSource.From(cond, "узкий"));
		(byte[] body, bool compressed) tuple = Unpack(gfx);
		byte[] item = tuple.body;
		bool item2 = tuple.compressed;
		List<Tag> list = ParseTags(item);
		HashSet<ushort> hashSet = NametagFontIds(item, list);
		byte[] array = ((hashSet.Count == 0) ? item : StripFonts(item, list, hashSet));
		List<Tag> list2 = ((hashSet.Count == 0) ? list : ParseTags(array));
		int num = ((IEnumerable<ushort>)ReadExports(array, list2).Values).Select((Func<ushort, int>)((ushort x) => x)).DefaultIfEmpty(0).Max();
		foreach (Tag item3 in list2)
		{
			bool flag = item3.Length >= 2;
			if (flag)
			{
				bool flag2;
				switch (item3.Code)
				{
				case 0:
				case 1:
				case 9:
				case 56:
				case 57:
				case 69:
				case 71:
				case 76:
				case 77:
				case 1000:
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = !flag2;
			}
			if (flag)
			{
				num = Math.Max(num, BitConverter.ToUInt16(array, item3.Start + item3.HeaderLength));
			}
		}
		int num2 = num + 1;
		if (num2 + NametagFaces.Count * 2 > 65535)
		{
			throw new InvalidDataException("нет свободных id для гарнитур ников");
		}
		using MemoryStream memoryStream = new MemoryStream();
		foreach (string nametagFace in NametagFaces)
		{
			NametagSource nametagSource3 = (IsCondNametagFace(nametagFace) ? nametagSource2 : nametagSource);
			bool[] array2 = new bool[2] { false, true };
			foreach (bool flag3 in array2)
			{
				ushort num4 = (ushort)num2++;
				byte[] array3 = nametagSource3.Clone(num4, nametagFace, flag3);
				WriteTagTo(memoryStream, 1005, array3, forceLong: true);
				using MemoryStream memoryStream2 = new MemoryStream();
				WriteU16(memoryStream2, 1);
				WriteU16(memoryStream2, num4);
				memoryStream2.Write(Encoding.Latin1.GetBytes(flag3 ? (nametagFace + "_bold") : nametagFace));
				memoryStream2.WriteByte(0);
				WriteTagTo(memoryStream, 56, memoryStream2.ToArray(), forceLong: false);
				log?.Add($"id={num4} «{nametagFace}»{(flag3 ? " (жирный)" : "")} <- {nametagSource3.Label} «{nametagSource3.Face}», {array3.Length - 2} байт");
			}
		}
		int num5 = list2.FindLastIndex((Tag t) => t.Code == 1005);
		if (num5 < 0)
		{
			throw new InvalidDataException("в библиотеке нет шрифтов 1005");
		}
		int index = ((num5 + 1 < list2.Count && list2[num5 + 1].Code == 56) ? (num5 + 1) : num5);
		Tag tag = list2[index];
		int num6 = tag.Start + tag.HeaderLength + tag.Length;
		using MemoryStream memoryStream3 = new MemoryStream(array.Length + (int)memoryStream.Length);
		memoryStream3.Write(array, 0, num6);
		memoryStream.Position = 0L;
		memoryStream.CopyTo(memoryStream3);
		memoryStream3.Write(array, num6, array.Length - num6);
		return Pack(gfx, memoryStream3.ToArray(), item2);
	}

	private static HashSet<ushort> NametagFontIds(byte[] body, List<Tag> tags)
	{
		HashSet<ushort> hashSet = new HashSet<ushort>();
		foreach (Tag tag in tags)
		{
			if (tag.Code != 1005 || tag.Length < 3)
			{
				continue;
			}
			int num = tag.Start + tag.HeaderLength + 2;
			int num2 = tag.Start + tag.HeaderLength + tag.Length;
			int num3 = Array.IndexOf(body, (byte)0, num, num2 - num);
			if (num3 > num)
			{
				string value = Encoding.Latin1.GetString(body, num, num3 - num);
				if (NametagFaces.Contains(value, StringComparer.OrdinalIgnoreCase))
				{
					hashSet.Add(BitConverter.ToUInt16(body, tag.Start + tag.HeaderLength));
				}
			}
		}
		return hashSet;
	}

	private static byte[] StripFonts(byte[] body, List<Tag> tags, HashSet<ushort> ids)
	{
		using MemoryStream memoryStream = new MemoryStream(body.Length);
		memoryStream.Write(body, 0, (tags.Count > 0) ? tags[0].Start : body.Length);
		foreach (Tag tag in tags)
		{
			int startIndex = tag.Start + tag.HeaderLength;
			if (tag.Code == 1005 && tag.Length >= 2 && ids.Contains(BitConverter.ToUInt16(body, startIndex)))
			{
				continue;
			}
			if (tag.Code == 56)
			{
				List<(ushort, byte[])> list = FilterExports(body, tag, ids);
				if (list != null)
				{
					if (list.Count == 0)
					{
						continue;
					}
					using (MemoryStream memoryStream2 = new MemoryStream())
					{
						WriteU16(memoryStream2, (ushort)list.Count);
						foreach (var (v, array) in list)
						{
							WriteU16(memoryStream2, v);
							memoryStream2.Write(array);
							memoryStream2.WriteByte(0);
						}
						WriteTagTo(memoryStream, 56, memoryStream2.ToArray(), tag.HeaderLength == 6);
					}
					continue;
				}
			}
			memoryStream.Write(body, tag.Start, tag.HeaderLength + tag.Length);
		}
		int num;
		if (tags.Count <= 0)
		{
			num = body.Length;
		}
		else
		{
			num = tags[tags.Count - 1].Start + tags[tags.Count - 1].HeaderLength + tags[tags.Count - 1].Length;
		}
		int num2 = num;
		if (num2 < body.Length)
		{
			memoryStream.Write(body, num2, body.Length - num2);
		}
		return memoryStream.ToArray();
	}

	private static List<(ushort id, byte[] name)>? FilterExports(byte[] body, Tag t, HashSet<ushort> ids)
	{
		int num = t.Start + t.HeaderLength;
		int num2 = num + t.Length;
		if (t.Length < 2)
		{
			return null;
		}
		int num3 = BitConverter.ToUInt16(body, num);
		num += 2;
		List<(ushort, byte[])> list = new List<(ushort, byte[])>();
		bool flag = false;
		for (int i = 0; i < num3; i++)
		{
			if (num + 2 >= num2)
			{
				return null;
			}
			ushort num4 = BitConverter.ToUInt16(body, num);
			num += 2;
			int num5 = Array.IndexOf(body, (byte)0, num, num2 - num);
			if (num5 < 0)
			{
				return null;
			}
			if (ids.Contains(num4))
			{
				flag = true;
			}
			else
			{
				list.Add((num4, body.AsSpan(num, num5 - num).ToArray()));
			}
			num = num5 + 1;
		}
		if (!flag || num != num2)
		{
			return null;
		}
		return list;
	}

	private static void WriteTagTo(Stream s, int code, byte[] data, bool forceLong)
	{
		if (!forceLong && data.Length < 63)
		{
			WriteU16(s, (ushort)((code << 6) | data.Length));
		}
		else
		{
			WriteU16(s, (ushort)((code << 6) | 0x3F));
			WriteU32(s, (uint)data.Length);
		}
		s.Write(data);
	}
}
