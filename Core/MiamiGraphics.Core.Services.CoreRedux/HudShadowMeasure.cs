using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace MiamiGraphics.Core.Services.CoreRedux;

internal static class HudShadowMeasure
{
	public sealed class Verdict
	{
		public string? Detail;

		public int NewTags;

		public int Methods;

		public bool Equal => Diffs.Count == 0;

		public List<string> Diffs { get; } = new List<string>();

		public List<string> FfdecOnly { get; } = new List<string>();
	}

	public sealed record Tag(int Code, int Body, int Length);

	public sealed class Swf
	{
		public byte[] Data = Array.Empty<byte>();

		public int HeaderEnd;

		public List<Tag> Tags = new List<Tag>();

		public ReadOnlySpan<byte> BodyOf(Tag t)
		{
			return Data.AsSpan(t.Body, t.Length);
		}

		public static Swf Open(byte[] file)
		{
			if (file.Length < 8)
			{
				throw new InvalidDataException("короче шапки");
			}
			string text = Encoding.ASCII.GetString(file, 0, 3);
			byte[] array;
			if ((text == "GFX" || text == "FWS") ? true : false)
			{
				array = file;
			}
			else
			{
				if ((!(text == "CFX") && !(text == "CWS")) || 1 == 0)
				{
					throw new InvalidDataException("не SWF/GFX: " + text);
				}
				using ZLibStream zLibStream = new ZLibStream(new MemoryStream(file, 8, file.Length - 8), CompressionMode.Decompress);
				using MemoryStream memoryStream = new MemoryStream();
				memoryStream.Write(file, 0, 8);
				zLibStream.CopyTo(memoryStream);
				array = memoryStream.ToArray();
			}
			int num = array[8] >> 3;
			int num2 = (5 + 4 * num + 7) / 8;
			int num3 = 8 + num2 + 4;
			return new Swf
			{
				Data = array,
				HeaderEnd = num3,
				Tags = ReadTags(array, num3, array.Length)
			};
		}

		public static List<Tag> ReadTags(byte[] b, int pos, int end)
		{
			List<Tag> list = new List<Tag>();
			while (pos + 2 <= end)
			{
				int num = b[pos] | (b[pos + 1] << 8);
				int num2 = num >> 6;
				int num3 = num & 0x3F;
				pos += 2;
				if (num3 == 63)
				{
					if (pos + 4 > end)
					{
						throw new InvalidDataException("обрыв тега");
					}
					num3 = BitConverter.ToInt32(b, pos);
					pos += 4;
				}
				if (num3 < 0 || pos + num3 > end)
				{
					throw new InvalidDataException($"тег {num2} за концом файла");
				}
				list.Add(new Tag(num2, pos, num3));
				pos += num3;
				if (num2 == 0)
				{
					break;
				}
			}
			return list;
		}

		public List<Tag> SpriteTags(Tag sprite)
		{
			return ReadTags(Data, sprite.Body + 4, sprite.Body + sprite.Length);
		}
	}

	private sealed class Val
	{
		public int Kind;

		public string? S;

		public double N;

		public int R;
	}

	private sealed class Item
	{
		public int Op;

		public Val? V;

		public int Arg;

		public int End;

		public int Flags;

		public string? FnName;

		public List<(int Reg, string Name)>? Params;

		public List<Item>? Body;

		public int BodyEnd;

		public List<string>? Pool;
	}

	private sealed record Fctx(int? This, Dictionary<int, string> Names);

	private sealed record LocalsMap(HashSet<int> Drop, HashSet<int> Set, HashSet<int> Silent, HashSet<string> Names);

	public static readonly string[] ReticleWhole = new string[3] { "SET_RETICLE_VISIBLE", "SET_RETICLE_STYLE", "MG_APPLY_GROUP_COLOUR" };

	public static readonly string[] KillSignWhole = new string[2] { "MG_KILL_SIGN", "SHOW_HITMARKER" };

	private static readonly HashSet<int> DefineCodes = new HashSet<int>
	{
		2, 6, 7, 10, 11, 13, 20, 21, 22, 32,
		33, 34, 35, 36, 37, 39, 46, 48, 62, 73,
		75, 83, 84, 88, 90, 91
	};

	public static List<(int Code, byte[] Body)> NewTags(Swf s, int from)
	{
		return (from t in s.Tags.Where((Tag t) =>
			{
				int code = t.Code;
				return ((code == 32 || code == 39) ? true : false) && t.Length >= 2;
			})
			select (Code: t.Code, Body: s.BodyOf(t).ToArray()) into x
			where (x.Body[0] | (x.Body[1] << 8)) >= @from
			select x).ToList();
	}

	public static int FirstNewId(Swf input)
	{
		return (from x in NewTags(input, 0)
			select x.Body[0] | (x.Body[1] << 8)).DefaultIfEmpty(0).Max() + 1;
	}

	public static List<string> FrameChars(Swf s)
	{
		List<string> list = new List<string>();
		foreach (Tag item in s.Tags.Where((Tag t) => t.Code == 39))
		{
			List<Tag> list2 = s.SpriteTags(item);
			for (int num = 0; num < list2.Count; num++)
			{
				if (list2[num].Code != 43)
				{
					continue;
				}
				ReadOnlySpan<byte> readOnlySpan = s.BodyOf(list2[num]);
				int num2 = readOnlySpan.IndexOf((byte)0);
				string value = Encoding.Latin1.GetString((num2 < 0) ? readOnlySpan : readOnlySpan.Slice(0, num2));
				if (num + 1 < list2.Count && list2[num + 1].Code == 26)
				{
					ReadOnlySpan<byte> readOnlySpan2 = s.BodyOf(list2[num + 1]);
					if (readOnlySpan2.Length >= 5 && (readOnlySpan2[0] & 2) != 0)
					{
						list.Add($"{value}={readOnlySpan2[3] | (readOnlySpan2[4] << 8)}");
					}
				}
			}
		}
		return list;
	}

	private static List<Item> ParseActions(byte[] b, int pos, int end)
	{
		List<Item> list = new List<Item>();
		while (pos < end)
		{
			int num = b[pos++];
			if (num == 0)
			{
				list.Add(new Item
				{
					Op = 0,
					End = pos
				});
				break;
			}
			int num2 = 0;
			if (num >= 128)
			{
				if (pos + 2 > end)
				{
					throw new InvalidDataException("обрыв действия");
				}
				num2 = b[pos] | (b[pos + 1] << 8);
				pos += 2;
				if (pos + num2 > end)
				{
					throw new InvalidDataException("действие за концом");
				}
			}
			int num3 = pos;
			int num4 = pos + num2;
			switch (num)
			{
			case 150:
				while (num3 < num4)
				{
					int num13 = b[num3++];
					Val val = new Val
					{
						Kind = num13
					};
					switch (num13)
					{
					case 0:
					{
						int num14 = Array.IndexOf(b, (byte)0, num3, num4 - num3);
						if (num14 < 0)
						{
							num14 = num4;
						}
						val.S = Encoding.UTF8.GetString(b, num3, num14 - num3);
						num3 = num14 + 1;
						break;
					}
					case 1:
						val.Kind = 1;
						val.N = BitConverter.ToSingle(b, num3);
						num3 += 4;
						break;
					case 4:
						val.R = b[num3++];
						break;
					case 5:
						val.R = b[num3++];
						break;
					case 6:
					{
						byte[] array = new byte[8];
						Array.Copy(b, num3 + 4, array, 0, 4);
						Array.Copy(b, num3, array, 4, 4);
						val.Kind = 1;
						val.N = BitConverter.ToDouble(array, 0);
						num3 += 8;
						break;
					}
					case 7:
						val.Kind = 1;
						val.N = BitConverter.ToInt32(b, num3);
						num3 += 4;
						break;
					case 8:
						val.Kind = 8;
						val.R = b[num3++];
						break;
					case 9:
						val.Kind = 8;
						val.R = b[num3] | (b[num3 + 1] << 8);
						num3 += 2;
						break;
					default:
						throw new InvalidDataException("Push: тип " + num13);
					case 2:
					case 3:
						break;
					}
					list.Add(new Item
					{
						Op = -1,
						V = val,
						End = num4
					});
				}
				pos = num4;
				break;
			case 136:
			{
				int num11 = b[num3] | (b[num3 + 1] << 8);
				num3 += 2;
				List<string> list3 = new List<string>(num11);
				for (int j = 0; j < num11; j++)
				{
					if (num3 >= num4)
					{
						break;
					}
					int num12 = Array.IndexOf(b, (byte)0, num3, num4 - num3);
					if (num12 < 0)
					{
						num12 = num4;
					}
					list3.Add(Encoding.UTF8.GetString(b, num3, num12 - num3));
					num3 = num12 + 1;
				}
				list.Add(new Item
				{
					Op = num,
					Pool = list3,
					End = num4
				});
				pos = num4;
				break;
			}
			case 142:
			{
				int num6 = Array.IndexOf(b, (byte)0, num3, num4 - num3);
				string fnName = Encoding.UTF8.GetString(b, num3, Math.Max(0, num6 - num3));
				num3 = num6 + 1;
				int num7 = b[num3] | (b[num3 + 1] << 8);
				num3 += 2;
				num3++;
				int flags = b[num3] | (b[num3 + 1] << 8);
				num3 += 2;
				List<(int, string)> list2 = new List<(int, string)>();
				for (int i = 0; i < num7; i++)
				{
					int item = b[num3++];
					int num8 = Array.IndexOf(b, (byte)0, num3, num4 - num3);
					list2.Add((item, Encoding.UTF8.GetString(b, num3, num8 - num3)));
					num3 = num8 + 1;
				}
				int num9 = b[num3] | (b[num3 + 1] << 8);
				int pos2 = num4;
				int num10 = num4 + num9;
				if (num10 > end)
				{
					throw new InvalidDataException("тело функции за концом");
				}
				list.Add(new Item
				{
					Op = num,
					Flags = flags,
					FnName = fnName,
					Params = list2,
					Body = ParseActions(b, pos2, num10),
					BodyEnd = num10,
					End = num10
				});
				pos = num10;
				break;
			}
			case 155:
			{
				int num5 = b[num4 - 2] | (b[num4 - 1] << 8);
				list.Add(new Item
				{
					Op = num,
					End = num4 + num5
				});
				pos = Math.Min(end, num4 + num5);
				break;
			}
			case 135:
				list.Add(new Item
				{
					Op = num,
					Arg = b[num3],
					End = num4
				});
				pos = num4;
				break;
			case 153:
			case 157:
				list.Add(new Item
				{
					Op = num,
					Arg = (short)(b[num3] | (b[num3 + 1] << 8)),
					End = num4
				});
				pos = num4;
				break;
			default:
				list.Add(new Item
				{
					Op = num,
					End = num4
				});
				pos = num4;
				break;
			}
		}
		return list;
	}

	private static Fctx FctxOf(int flags, List<(int Reg, string Name)> pars)
	{
		Dictionary<int, string> dictionary = new Dictionary<int, string>();
		int? num = null;
		int num2 = 1;
		if ((flags & 1) != 0)
		{
			num = num2++;
		}
		if ((flags & 4) != 0)
		{
			dictionary[num2++] = "arguments";
		}
		if ((flags & 0x10) != 0)
		{
			dictionary[num2++] = "super";
		}
		if ((flags & 0x40) != 0)
		{
			dictionary[num2++] = "_root";
		}
		if ((flags & 0x80) != 0)
		{
			dictionary[num2++] = "_parent";
		}
		if ((flags & 0x100) != 0)
		{
			dictionary[num2++] = "_global";
		}
		foreach (var (num3, text) in pars)
		{
			if (num3 != 0)
			{
				dictionary[num3] = "p:" + text;
			}
		}
		return new Fctx(num, dictionary);
	}

	private static string RegS(int r, Fctx? fc)
	{
		if (r != 0)
		{
			if ((object)fc == null || fc.This != r)
			{
				if ((object)fc == null || !fc.Names.TryGetValue(r, out string value))
				{
					return "LOCAL";
				}
				return value;
			}
			return "this";
		}
		return "R0";
	}

	private static string NumS(double v)
	{
		if (v != 0.0)
		{
			return "n:" + v.ToString("R", CultureInfo.InvariantCulture);
		}
		return "n:0";
	}

	private static string? StrOf(Val v, List<string> pool)
	{
		if (v.Kind != 0)
		{
			if (v.Kind != 8)
			{
				return null;
			}
			if (v.R >= pool.Count)
			{
				return null;
			}
			return pool[v.R];
		}
		return v.S;
	}

	private static LocalsMap? MapLocals(List<Item> items, List<string> pool)
	{
		List<(int Origin, double? Num, string? Str)> st = new List<(int, double?, string)>();
		LocalsMap localsMap = new LocalsMap(new HashSet<int>(), new HashSet<int>(), new HashSet<int>(), new HashSet<string>(StringComparer.Ordinal));
		for (int i = 0; i < items.Count; i++)
		{
			Item item = items[i];
			int origin = i;
			(int, double?, string) x4;
			switch (item.Op)
			{
			case -1:
				st.Add((i, (item.V.Kind == 1) ? new double?(item.V.N) : ((double?)null), StrOf(item.V, pool)));
				continue;
			case 142:
				if (string.IsNullOrEmpty(item.FnName))
				{
					st.Add((i, null, null));
				}
				continue;
			case 29:
			case 60:
			{
				if (!Pop(out x4) || !Pop(out var x5))
				{
					return null;
				}
				string item4 = x5.Item3;
				if (item4 != null && items[x5.Item1].Op == -1 && (item.Op == 60 || localsMap.Names.Contains(item4)))
				{
					localsMap.Names.Add(item4);
					localsMap.Drop.Add(x5.Item1);
					localsMap.Set.Add(i);
				}
				continue;
			}
			case 65:
			{
				if (!Pop(out var x3))
				{
					return null;
				}
				string item3 = x3.Item3;
				if (item3 != null && items[x3.Item1].Op == -1)
				{
					localsMap.Names.Add(item3);
					localsMap.Drop.Add(x3.Item1);
					localsMap.Silent.Add(i);
				}
				continue;
			}
			case 82:
			case 83:
			{
				if (PopN(2, ref origin) && Pop(out var x))
				{
					double? item2 = x.Item2;
					if (item2.HasValue)
					{
						double valueOrDefault = item2.GetValueOrDefault();
						if (!(valueOrDefault < 0.0))
						{
							origin = Math.Min(origin, x.Item1);
							if (!PopN((int)valueOrDefault, ref origin))
							{
								return null;
							}
							st.Add((origin, null, null));
							continue;
						}
					}
				}
				return null;
			}
			case 61:
			case 64:
			{
				if (PopN(1, ref origin) && Pop(out var x6))
				{
					double? item2 = x6.Item2;
					if (item2.HasValue)
					{
						double valueOrDefault3 = item2.GetValueOrDefault();
						if (!(valueOrDefault3 < 0.0))
						{
							origin = Math.Min(origin, x6.Item1);
							if (!PopN((int)valueOrDefault3, ref origin))
							{
								return null;
							}
							st.Add((origin, null, null));
							continue;
						}
					}
				}
				return null;
			}
			case 66:
			case 67:
			{
				if (Pop(out var x2))
				{
					double? item2 = x2.Item2;
					if (item2.HasValue)
					{
						double valueOrDefault2 = item2.GetValueOrDefault();
						if (!(valueOrDefault2 < 0.0))
						{
							origin = Math.Min(origin, x2.Item1);
							if (!PopN((item.Op == 67) ? (2 * (int)valueOrDefault2) : ((int)valueOrDefault2), ref origin))
							{
								return null;
							}
							st.Add((origin, null, null));
							continue;
						}
					}
				}
				return null;
			}
			case 76:
			{
				if (st.Count == 0)
				{
					return null;
				}
				List<(int Origin, double? Num, string? Str)> list = st;
				List<(int Origin, double? Num, string? Str)> list2 = st;
				list.Add(list2[list2.Count - 1]);
				continue;
			}
			case 77:
			{
				if (st.Count < 2)
				{
					return null;
				}
				List<(int, double?, string)> list3 = st;
				int index = list3.Count - 1;
				List<(int Origin, double? Num, string? Str)> list4 = st;
				int index2 = list4.Count - 2;
				List<(int Origin, double? Num, string? Str)> list5 = st;
				x4 = list5[list5.Count - 2];
				List<(int Origin, double? Num, string? Str)> list6 = st;
				(int, double?, string) value = list6[list6.Count - 1];
				list3[index] = x4;
				list4[index2] = value;
				continue;
			}
			case 135:
				if (st.Count == 0)
				{
					return null;
				}
				continue;
			case 0:
			case 6:
			case 7:
			case 129:
			case 136:
			case 153:
				continue;
			}
			(int, int) tuple;
			switch (item.Op)
			{
			case 18:
			case 20:
			case 24:
			case 28:
			case 48:
			case 59:
			case 68:
			case 69:
			case 70:
			case 74:
			case 75:
			case 80:
			case 81:
			case 85:
				tuple = (1, 1);
				break;
			case 23:
			case 37:
			case 38:
			case 62:
			case 157:
			case 159:
				tuple = (1, 0);
				break;
			case 10:
			case 11:
			case 12:
			case 13:
			case 14:
			case 15:
			case 16:
			case 17:
			case 19:
			case 33:
			case 34:
			case 41:
			case 43:
			case 58:
			case 63:
			case 71:
			case 72:
			case 73:
			case 78:
			case 84:
			case 96:
			case 97:
			case 98:
			case 99:
			case 100:
			case 101:
			case 102:
			case 103:
			case 104:
				tuple = (2, 1);
				break;
			case 35:
			case 36:
			case 79:
				tuple = (3, 0);
				break;
			case 52:
				tuple = (0, 1);
				break;
			default:
				tuple = (-1, -1);
				break;
			}
			var (num, num2) = tuple;
			if (num < 0)
			{
				return null;
			}
			if (!PopN(num, ref origin))
			{
				return null;
			}
			for (int j = 0; j < num2; j++)
			{
				st.Add((origin, null, null));
			}
		}
		return localsMap;
		bool Pop(out (int Origin, double? Num, string? Str) reference)
		{
			if (st.Count == 0)
			{
				reference = default;
				return false;
			}
			List<(int Origin, double? Num, string? Str)> list7 = st;
			reference = list7[list7.Count - 1];
			st.RemoveAt(st.Count - 1);
			return true;
		}
		bool PopN(int n, ref int reference)
		{
			for (int k = 0; k < n; k++)
			{
				if (!Pop(out var x7))
				{
					return false;
				}
				reference = Math.Min(reference, x7.Item1);
			}
			return true;
		}
	}

	private static void NormBlock(List<Item> items, int blockEnd, List<string> pool, Fctx? fc, List<string> outList, bool regLocals = false)
	{
		LocalsMap localsMap = (regLocals ? MapLocals(items, pool) : null);
		for (int i = 0; i < items.Count; i++)
		{
			Item item = items[i];
			Item item2 = ((i + 1 < items.Count) ? items[i + 1] : null);
			if ((object)localsMap != null)
			{
				if (localsMap.Drop.Contains(i) || localsMap.Silent.Contains(i))
				{
					continue;
				}
				if (localsMap.Set.Contains(i))
				{
					outList.Add("SET:LOCAL");
					continue;
				}
			}
			if (item.Op == -1)
			{
				Val v = item.V;
				string text = StrOf(v, pool);
				if (text != null && item2 != null && item2.Op == 28)
				{
					outList.Add(((object)localsMap != null && localsMap.Names.Contains(text)) ? "LOCAL" : ("gv:" + text));
					i++;
					continue;
				}
				if (text != null)
				{
					outList.Add("s:" + text);
					continue;
				}
				outList.Add(v.Kind switch
				{
					4 => RegS(v.R, fc), 
					5 => "b:" + ((v.R != 0) ? "true" : "false"), 
					2 => "null", 
					3 => "undefined", 
					1 => NumS(v.N), 
					_ => "?", 
				});
				continue;
			}
			switch (item.Op)
			{
			case 135:
				if (item2 != null && item2.Op == 23)
				{
					outList.Add("SET:" + RegS(item.Arg, fc));
					i++;
				}
				else
				{
					outList.Add("STORE:" + RegS(item.Arg, fc));
				}
				break;
			case 142:
				outList.Add("FN");
				NormBlock(item.Body, item.BodyEnd, pool, FctxOf(item.Flags, item.Params), outList, regLocals);
				outList.Add("ENDFN");
				break;
			case 157:
				while (outList.Count >= 2)
				{
					if (!(outList[outList.Count - 1] == "Not"))
					{
						break;
					}
					if (!(outList[outList.Count - 2] == "Not"))
					{
						break;
					}
					outList.RemoveRange(outList.Count - 2, 2);
				}
				outList.Add("If");
				break;
			case 153:
				if ((object)fc != null && item.End + item.Arg == blockEnd)
				{
					outList.Add("undefined");
					outList.Add("Return");
				}
				else
				{
					outList.Add("Jump");
				}
				break;
			default:
				outList.Add(OpName(item.Op));
				break;
			case 0:
				break;
			}
		}
	}

	private static string OpName(int op)
	{
		return op switch
		{
			18 => "Not", 
			23 => "Pop", 
			28 => "GetVariable", 
			29 => "SetVariable", 
			61 => "CallFunction", 
			62 => "Return", 
			78 => "GetMember", 
			79 => "SetMember", 
			82 => "CallMethod", 
			64 => "NewObject", 
			66 => "InitArray", 
			67 => "InitObject", 
			136 => "ConstantPool", 
			155 => "DefineFunction", 
			60 => "DefineLocal", 
			65 => "DefineLocal2", 
			71 => "Add2", 
			72 => "Less2", 
			73 => "Equals2", 
			102 => "StrictEquals", 
			10 => "Add", 
			11 => "Subtract", 
			12 => "Multiply", 
			13 => "Divide", 
			_ => "op" + op.ToString("X2"), 
		};
	}

	public static Tag? FindReticleScript(Swf s, out List<string> pool)
	{
		return FindClassScript(s, "HUD_RETICLE", out pool);
	}

	public static Tag? FindClassScript(Swf s, string cls, out List<string> pool)
	{
		pool = new List<string>();
		foreach (Tag item in s.Tags.Where((Tag t) => t.Code == 59 && t.Length > 2))
		{
			List<Item> list;
			try
			{
				list = ParseActions(s.Data, item.Body + 2, item.Body + item.Length);
			}
			catch (InvalidDataException)
			{
				continue;
			}
			List<string> list2 = list.FirstOrDefault((Item i) => i.Op == 136)?.Pool ?? new List<string>();
			for (int num = 1; num < list.Count; num++)
			{
				if (list[num].Op == 142 && list[num - 1].Op == -1 && StrOf(list[num - 1].V, list2) == cls)
				{
					pool = list2;
					return item;
				}
			}
		}
		return null;
	}

	public static SortedDictionary<string, List<string>> NormFns(Swf s, string cls = "HUD_RETICLE", bool regLocals = false)
	{
		Tag tag = FindClassScript(s, cls, out List<string> pool) ?? throw new InvalidDataException("нет класса " + cls);
		List<Item> list = ParseActions(s.Data, tag.Body + 2, tag.Body + tag.Length);
		SortedDictionary<string, List<string>> sortedDictionary = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
		for (int i = 0; i < list.Count; i++)
		{
			Item item = list[i];
			if (item.Op != 142)
			{
				continue;
			}
			string text = null;
			if (i > 0 && list[i - 1].Op == -1)
			{
				string text2 = StrOf(list[i - 1].V, pool);
				if (text2 != null && i + 1 < list.Count && list[i + 1].Op == 79)
				{
					text = text2;
				}
			}
			List<string> list2 = new List<string>();
			NormBlock(item.Body, item.BodyEnd, pool, FctxOf(item.Flags, item.Params), list2, regLocals);
			if (regLocals)
			{
				for (int num = list2.Count - 2; num >= 0; num--)
				{
					if (list2[num] == "undefined" && list2[num + 1] == "SET:LOCAL")
					{
						list2.RemoveRange(num, 2);
					}
				}
			}
			string key = text ?? "<ctor>";
			if (!sortedDictionary.TryGetValue(key, out var value))
			{
				value = (sortedDictionary[key] = new List<string>());
			}
			value.AddRange(list2);
		}
		return sortedDictionary;
	}

	public static List<(List<string> Del, List<string> Ins)> Hunks(IReadOnlyList<string> a, IReadOnlyList<string> b)
	{
		int count = a.Count;
		int count2 = b.Count;
		int i = 0;
		int j = 0;
		for (; i < count && i < count2 && a[i] == b[i]; i++)
		{
		}
		for (; j < count - i && j < count2 - i && a[count - 1 - j] == b[count2 - 1 - j]; j++)
		{
		}
		int num = count - i - j;
		int num2 = count2 - i - j;
		List<(int, int, int, int)> list = new List<(int, int, int, int)>();
		if (num == 0 && num2 == 0)
		{
			return new List<(List<string>, List<string>)>();
		}
		if ((long)num * (long)num2 > 4000000)
		{
			list.Add((i, i + num, i, i + num2));
		}
		else
		{
			int[] array = new int[(num + 1) * (num2 + 1)];
			for (int num3 = num - 1; num3 >= 0; num3--)
			{
				for (int num4 = num2 - 1; num4 >= 0; num4--)
				{
					array[num3 * (num2 + 1) + num4] = ((a[i + num3] == b[i + num4]) ? (array[(num3 + 1) * (num2 + 1) + num4 + 1] + 1) : Math.Max(array[(num3 + 1) * (num2 + 1) + num4], array[num3 * (num2 + 1) + num4 + 1]));
				}
			}
			int num5 = 0;
			int num6 = 0;
			int? num7 = null;
			int? num8 = null;
			while (num5 < num || num6 < num2)
			{
				if (num5 < num && num6 < num2 && a[i + num5] == b[i + num6])
				{
					if (num7.HasValue)
					{
						list.Add((num7.Value, i + num5, num8.Value, i + num6));
						num8 = null;
						num7 = num8;
					}
					num5++;
					num6++;
					continue;
				}
				int valueOrDefault = num7.GetValueOrDefault();
				if (!num7.HasValue)
				{
					valueOrDefault = i + num5;
					num7 = valueOrDefault;
				}
				valueOrDefault = num8.GetValueOrDefault();
				if (!num8.HasValue)
				{
					valueOrDefault = i + num6;
					num8 = valueOrDefault;
				}
				if (num6 < num2 && (num5 == num || array[num5 * (num2 + 1) + num6 + 1] >= array[(num5 + 1) * (num2 + 1) + num6]))
				{
					num6++;
				}
				else
				{
					num5++;
				}
			}
			if (num7.HasValue)
			{
				list.Add((num7.Value, i + num5, num8.Value, i + num6));
			}
		}
		List<(List<string>, List<string>)> list2 = new List<(List<string>, List<string>)>(list.Count);
		int num9 = 0;
		int num10 = 0;
		foreach (var item in list)
		{
			var (num11, num12, num13, num14) = item;
			if (num11 == num12)
			{
				while (num13 > num10 && num11 > num9 && b[num13 - 1] == b[num14 - 1])
				{
					num13--;
					num14--;
					num11--;
					num12--;
				}
			}
			else if (num13 == num14)
			{
				while (num11 > num9 && num13 > num10 && a[num11 - 1] == a[num12 - 1])
				{
					num11--;
					num12--;
					num13--;
					num14--;
				}
			}
			list2.Add((a.Skip(num11).Take(num12 - num11).ToList(), b.Skip(num13).Take(num14 - num13).ToList()));
			num9 = num12;
			num10 = num14;
		}
		return list2;
	}

	private static string HunkKey((List<string> Del, List<string> Ins) h)
	{
		return string.Join(" ", h.Del) + " => " + string.Join(" ", h.Ins);
	}

	private static string Short(string h)
	{
		if (h.Length > 240)
		{
			return h.Substring(0, 240) + "…";
		}
		return h;
	}

	public static string FirstDiff(IReadOnlyList<string> a, IReadOnlyList<string> b)
	{
		int i;
		for (i = 0; i < a.Count && i < b.Count && a[i] == b[i]; i++)
		{
		}
		int num = Math.Max(0, i - 4);
		return $"с шага {i}: ядро [{string.Join(" ", a.Skip(num).Take(i + 8 - num))}] / MG [{string.Join(" ", b.Skip(num).Take(i + 8 - num))}]";
	}

	private static void CompareMethods(Swf input, Swf core, Swf mg, string[] whole, Verdict v, string cls = "HUD_RETICLE", bool regLocals = false)
	{
		SortedDictionary<string, List<string>> dictionary = NormFns(input, cls, regLocals);
		SortedDictionary<string, List<string>> sortedDictionary = NormFns(core, cls, regLocals);
		SortedDictionary<string, List<string>> sortedDictionary2 = NormFns(mg, cls, regLocals);
		SortedSet<string> sortedSet = new SortedSet<string>(sortedDictionary.Keys.Concat(sortedDictionary2.Keys), StringComparer.Ordinal);
		v.Methods = sortedSet.Count;
		List<string> list = new List<string>();
		foreach (string item in sortedSet)
		{
			List<string> list2 = sortedDictionary.GetValueOrDefault(item) ?? list;
			List<string> list3 = sortedDictionary2.GetValueOrDefault(item) ?? list;
			if (list2.SequenceEqual(list3))
			{
				continue;
			}
			Verdict verdict;
			if (Enumerable.Contains(whole, item))
			{
				v.Diffs.Add("script:" + item);
				verdict = v;
				if (verdict.Detail == null)
				{
					verdict.Detail = item + ": " + FirstDiff(list2, list3);
				}
				continue;
			}
			List<string>? a = dictionary.GetValueOrDefault(item) ?? list;
			List<string> list4 = Hunks(a, list3).Select(HunkKey).ToList();
			HashSet<string> mgHunks = new HashSet<string>(list4);
			List<string> list5 = (from h in Hunks(a, list2).Select(HunkKey)
				where !mgHunks.Contains(h)
				select h).ToList();
			if (list5.Count == 0)
			{
				v.FfdecOnly.Add(item);
				continue;
			}
			v.Diffs.Add("script:" + item);
			verdict = v;
			if (verdict.Detail == null)
			{
				verdict.Detail = item + ": правки ядра, которых нет у MG: [" + string.Join(" | ", list5.Take(2).Select(Short)) + "]; правки MG от входа: [" + string.Join(" | ", list4.Take(4).Select(Short)) + "]";
			}
		}
	}

	public static Verdict Reticle(byte[] input, byte[] core, byte[] mg)
	{
		Verdict verdict = new Verdict();
		Swf input2 = Swf.Open(input);
		Swf swf = Swf.Open(core);
		Swf swf2 = Swf.Open(mg);
		int num = FirstNewId(input2);
		List<(int Code, byte[] Body)> list = NewTags(swf, num);
		List<(int, byte[])> list2 = NewTags(swf2, num);
		List<(int, byte[])> list3 = list;
		verdict.NewTags = Math.Max(list3.Count, list2.Count);
		if (list3.Count != list2.Count || list3.Zip(list2).Any((((int Code, byte[] Body) First, (int Code, byte[] Body) Second) p) => p.First.Code != p.Second.Code || !p.First.Body.AsSpan().SequenceEqual(p.Second.Body)))
		{
			verdict.Diffs.Add("shapes");
			int num2;
			for (num2 = 0; num2 < Math.Min(list3.Count, list2.Count) && list3[num2].Item1 == list2[num2].Item1 && list3[num2].Item2.AsSpan().SequenceEqual(list2[num2].Item2); num2++)
			{
			}
			Verdict verdict2 = verdict;
			if (verdict2.Detail == null)
			{
				verdict2.Detail = $"новых тегов ядро {list3.Count}, MG {list2.Count}; первый разный №{num2 + 1}";
			}
		}
		List<string> list4 = FrameChars(swf);
		List<string> list5 = FrameChars(swf2);
		List<string> list6 = list4;
		if (!list6.SequenceEqual(list5))
		{
			verdict.Diffs.Add("frames");
			Verdict verdict2 = verdict;
			if (verdict2.Detail == null)
			{
				verdict2.Detail = $"кадры: ядро [{string.Join(",", list6.Except(list5).Take(4))}] MG [{string.Join(",", list5.Except(list6).Take(4))}]";
			}
		}
		CompareMethods(input2, swf, swf2, ReticleWhole, verdict);
		return verdict;
	}

	public static Verdict KillSign(byte[] input, byte[] core, byte[] mg)
	{
		Verdict verdict = new Verdict();
		Swf input2 = Swf.Open(input);
		Swf swf = Swf.Open(core);
		Swf swf2 = Swf.Open(mg);
		Tag co = FindReticleScript(swf, out List<string> pool);
		Tag cm = FindReticleScript(swf2, out pool);
		List<Tag> list = swf.Tags.Where((Tag t) => t != co).ToList();
		List<Tag> list2 = swf2.Tags.Where((Tag t) => t != cm).ToList();
		verdict.NewTags = Math.Max(list.Count, list2.Count);
		int num;
		for (num = 0; num < Math.Min(list.Count, list2.Count) && list[num].Code == list2[num].Code && swf.BodyOf(list[num]).SequenceEqual(swf2.BodyOf(list2[num])); num++)
		{
		}
		if (num < list.Count || num < list2.Count)
		{
			verdict.Diffs.Add("tags");
			Verdict verdict2 = verdict;
			if (verdict2.Detail == null)
			{
				verdict2.Detail = $"тегов ядро {list.Count}, MG {list2.Count}; первый разный №{num + 1}" + ((num < list.Count && num < list2.Count) ? $" (код {list[num].Code}/{list2[num].Code})" : "");
			}
		}
		if (!swf.Data.AsSpan(8, swf.HeaderEnd - 8).SequenceEqual(swf2.Data.AsSpan(8, swf2.HeaderEnd - 8)))
		{
			verdict.Diffs.Add("header");
		}
		CompareMethods(input2, swf, swf2, KillSignWhole, verdict);
		return verdict;
	}

	private static List<string> TagTable(Swf s, Tag? skip)
	{
		return s.Tags.Where((Tag t) => t != skip).Select((Tag t) =>
		{
			ReadOnlySpan<byte> bytes = s.BodyOf(t);
			if (DefineCodes.Contains(t.Code) && bytes.Length >= 2)
			{
				return $"{t.Code}#{bytes[0] | (bytes[1] << 8)}";
			}
			return (t.Code == 56) ? ("56:" + Convert.ToHexString(bytes)) : t.Code.ToString(CultureInfo.InvariantCulture);
		}).ToList();
	}

	public static Verdict Hud(byte[] input, byte[] core, byte[] mg)
	{
		Verdict verdict = new Verdict();
		Swf input2 = Swf.Open(input);
		Swf swf = Swf.Open(core);
		Swf swf2 = Swf.Open(mg);
		Tag skip = FindClassScript(swf, "NEW_HUD", out List<string> pool);
		Tag skip2 = FindClassScript(swf2, "NEW_HUD", out pool);
		List<string> list = TagTable(swf, skip);
		List<string> list2 = TagTable(swf2, skip2);
		List<string> list3 = list;
		verdict.NewTags = Math.Max(list3.Count, list2.Count);
		if (!list3.SequenceEqual(list2))
		{
			verdict.Diffs.Add("tags");
			int i;
			for (i = 0; i < Math.Min(list3.Count, list2.Count) && list3[i] == list2[i]; i++)
			{
			}
			Verdict verdict2 = verdict;
			if (verdict2.Detail == null)
			{
				verdict2.Detail = $"тегов ядро {list3.Count}, MG {list2.Count}; первый разный №{i + 1}: ядро " + ((i < list3.Count) ? list3[i].Substring(0, Math.Min(40, list3[i].Length)) : "-") + ", MG " + ((i < list2.Count) ? list2[i].Substring(0, Math.Min(40, list2[i].Length)) : "-");
			}
		}
		CompareMethods(input2, swf, swf2, Array.Empty<string>(), verdict, "NEW_HUD");
		return verdict;
	}

	public static Verdict Minimap(byte[] input, byte[] core, byte[] mg)
	{
		Verdict verdict = new Verdict();
		Swf input2 = Swf.Open(input);
		Swf swf = Swf.Open(core);
		Swf swf2 = Swf.Open(mg);
		Tag skip = FindClassScript(swf, "MINIMAP", out List<string> pool);
		Tag skip2 = FindClassScript(swf2, "MINIMAP", out pool);
		List<string> list = TagTable(swf, skip);
		List<string> list2 = TagTable(swf2, skip2);
		List<string> list3 = list;
		verdict.NewTags = Math.Max(list3.Count, list2.Count);
		if (!list3.SequenceEqual(list2))
		{
			verdict.Diffs.Add("tags");
			int i;
			for (i = 0; i < Math.Min(list3.Count, list2.Count) && list3[i] == list2[i]; i++)
			{
			}
			Verdict verdict2 = verdict;
			if (verdict2.Detail == null)
			{
				verdict2.Detail = $"тегов ядро {list3.Count}, MG {list2.Count}; первый разный №{i + 1}: ядро " + ((i < list3.Count) ? list3[i].Substring(0, Math.Min(40, list3[i].Length)) : "-") + ", MG " + ((i < list2.Count) ? list2[i].Substring(0, Math.Min(40, list2[i].Length)) : "-");
			}
		}
		CompareMethods(input2, swf, swf2, Array.Empty<string>(), verdict, "MINIMAP", regLocals: true);
		MinimapBlocks(swf, swf2, verdict);
		return verdict;
	}

	private static void MinimapBlocks(Swf core, Swf mg, Verdict v)
	{
		SortedDictionary<string, List<string>> sortedDictionary = NormFns(core, "MINIMAP", regLocals: true);
		SortedDictionary<string, List<string>> sortedDictionary2 = NormFns(mg, "MINIMAP", regLocals: true);
		foreach (string item in new SortedSet<string>(sortedDictionary.Keys.Concat(sortedDictionary2.Keys), StringComparer.Ordinal))
		{
			List<string>? valueOrDefault = sortedDictionary.GetValueOrDefault(item);
			int num = ((valueOrDefault != null) ? Enumerable.Count(valueOrDefault, (string x) => x == "s:__MGTWEAK__") : 0);
			List<string>? valueOrDefault2 = sortedDictionary2.GetValueOrDefault(item);
			int num2 = ((valueOrDefault2 != null) ? Enumerable.Count(valueOrDefault2, (string x) => x == "s:__MGTWEAK__") : 0);
			if (num != num2)
			{
				v.Diffs.Add("blocks:" + item);
				if (v.Detail == null)
				{
					v.Detail = $"{item}: вставных блоков у ядра {num}, у MG {num2}";
				}
			}
		}
	}

	public static Verdict Parts(byte[] core, byte[] mg)
	{
		Verdict verdict = Bytes(core, mg);
		if (verdict.Equal)
		{
			return verdict;
		}
		try
		{
			Swf swf = Swf.Open(core);
			Swf swf2 = Swf.Open(mg);
			if (swf.Tags.Count != swf2.Tags.Count)
			{
				return verdict;
			}
			int num = 0;
			for (int i = 0; i < swf.Tags.Count; i++)
			{
				Tag tag = swf.Tags[i];
				Tag tag2 = swf2.Tags[i];
				if (tag.Code != tag2.Code)
				{
					return verdict;
				}
				ReadOnlySpan<byte> span = swf.BodyOf(tag);
				ReadOnlySpan<byte> other = swf2.BodyOf(tag2);
				if (!span.SequenceEqual(other))
				{
					if (tag.Code == 39)
					{
						return verdict;
					}
					int code = tag.Code;
					if ((code != 20 && code != 36) || 1 == 0)
					{
						return verdict;
					}
					int num2 = ((span.Length > 7 && span[2] == 3) ? 8 : 7);
					if (span.Length < num2 || other.Length < num2 || !span.Slice(0, num2).SequenceEqual(other.Slice(0, num2)))
					{
						return verdict;
					}
					ref ReadOnlySpan<byte> reference = ref span;
					code = num2;
					Span<byte> span2 = Inflate(reference.Slice(code, reference.Length - code)).AsSpan();
					reference = ref other;
					code = num2;
					if (!span2.SequenceEqual(Inflate(reference.Slice(code, reference.Length - code))))
					{
						return verdict;
					}
					num++;
				}
			}
			return new Verdict
			{
				Detail = $"content: байт в байт кроме сжатия {num} картинок (пиксели те же)"
			};
		}
		catch
		{
			return verdict;
		}
	}

	private static byte[] Inflate(ReadOnlySpan<byte> z)
	{
		using ZLibStream zLibStream = new ZLibStream(new MemoryStream(z.ToArray()), CompressionMode.Decompress);
		using MemoryStream memoryStream = new MemoryStream();
		zLibStream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}

	public static Verdict Bytes(byte[] core, byte[] mg)
	{
		Verdict verdict = new Verdict();
		if (core.AsSpan().SequenceEqual(mg))
		{
			return verdict;
		}
		verdict.Diffs.Add("bytes");
		try
		{
			Swf so = Swf.Open(core);
			Swf sm = Swf.Open(mg);
			int i;
			for (i = 0; i < Math.Min(so.Tags.Count, sm.Tags.Count) && so.Tags[i].Code == sm.Tags[i].Code && so.BodyOf(so.Tags[i]).SequenceEqual(sm.BodyOf(sm.Tags[i])); i++)
			{
			}
			int value = so.Tags.Zip(sm.Tags).Count(((Tag First, Tag Second) p) => p.First.Code != p.Second.Code || !so.BodyOf(p.First).SequenceEqual(sm.BodyOf(p.Second)));
			verdict.Detail = $"ядро {core.Length} байт, MG {mg.Length}; тегов {so.Tags.Count}/{sm.Tags.Count}, разных {value}, первый №{i + 1}" + ((i < so.Tags.Count && i < sm.Tags.Count) ? $" (код {so.Tags[i].Code})" : "");
		}
		catch (Exception ex)
		{
			verdict.Detail = $"ядро {core.Length} байт, MG {mg.Length}; теги не прочесть: {ex.Message}";
		}
		return verdict;
	}
}
