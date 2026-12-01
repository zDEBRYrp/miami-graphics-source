using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services;

public static class MinimapBarIconService
{
	public const string HpName = "mgHpIcon";

	public const string ArName = "mgArIcon";

	private const string Container = "HEALTH_ARMOUR_ABILITY_SMALL";

	public static readonly IReadOnlyDictionary<string, string> Paths = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["heart"] = "M12 21 C11.6 21 11.3 20.9 11 20.6 C6.2 16.5 2.5 13.4 2.5 9.2 C2.5 6.2 4.8 3.9 7.7 3.9 C9.4 3.9 10.9 4.7 12 6 C13.1 4.7 14.6 3.9 16.3 3.9 C19.2 3.9 21.5 6.2 21.5 9.2 C21.5 13.4 17.8 16.5 13 20.6 C12.7 20.9 12.4 21 12 21 Z",
		["cross"] = "M9 2.5 L15 2.5 L15 9 L21.5 9 L21.5 15 L15 15 L15 21.5 L9 21.5 L9 15 L2.5 15 L2.5 9 L9 9 Z",
		["drop"] = "M12 2.5 C12 2.5 19.5 10.6 19.5 15 C19.5 19.1 16.1 21.8 12 21.8 C7.9 21.8 4.5 19.1 4.5 15 C4.5 10.6 12 2.5 12 2.5 Z",
		["shield"] = "M12 2 L20.5 5.2 L20.5 11.2 C20.5 16.3 17 20.2 12 22 C7 20.2 3.5 16.3 3.5 11.2 L3.5 5.2 Z",
		["badge"] = "M4 3 L20 3 L20 12.5 C20 17 16.6 20.4 12 22 C7.4 20.4 4 17 4 12.5 Z",
		["vest"] = "M8 2.5 L10 2.5 C10.4 4.4 11.1 5.3 12 5.3 C12.9 5.3 13.6 4.4 14 2.5 L16 2.5 L20 6 L20 21.5 L4 21.5 L4 6 Z"
	};

	public static bool IsKnown(string? id)
	{
		if (id != null)
		{
			return Paths.ContainsKey(id);
		}
		return false;
	}

	public static bool Requested(MinimapTweaks? t)
	{
		if ((object)t != null)
		{
			if (!IsKnown(t.IconHp))
			{
				return IsKnown(t.IconAr);
			}
			return true;
		}
		return false;
	}

	internal static List<List<(double X, double Y)>> Flatten(string path)
	{
		List<List<(double, double)>> list = new List<List<(double, double)>>();
		string[] tok = (from m in Regex.Matches(path, "[MLCZ]|-?\\d*\\.?\\d+")
			select m.Value).ToArray();
		int i = 0;
		List<(double, double)> list2 = null;
		(double, double) item = (0.0, 0.0);
		while (i < tok.Length)
		{
			switch (tok[i++])
			{
			case "M":
				item = (N(), N());
				list2 = new List<(double, double)> { item };
				list.Add(list2);
				break;
			case "L":
				item = (N(), N());
				list2?.Add(item);
				break;
			case "C":
			{
				(double, double) tuple = (N(), N());
				(double, double) tuple2 = (N(), N());
				(double, double) tuple3 = (N(), N());
				for (int num = 1; num <= 10; num++)
				{
					double num2 = (double)num / 10.0;
					double num3 = 1.0 - num2;
					list2?.Add((num3 * num3 * num3 * item.Item1 + 3.0 * num3 * num3 * num2 * tuple.Item1 + 3.0 * num3 * num2 * num2 * tuple2.Item1 + num2 * num2 * num2 * tuple3.Item1, num3 * num3 * num3 * item.Item2 + 3.0 * num3 * num3 * num2 * tuple.Item2 + 3.0 * num3 * num2 * num2 * tuple2.Item2 + num2 * num2 * num2 * tuple3.Item2));
				}
				item = tuple3;
				break;
			}
			}
		}
		return list.Where((List<(double, double)> r) => r.Count >= 3).ToList();
		double N()
		{
			return double.Parse(tok[i++], CultureInfo.InvariantCulture);
		}
	}

	private static (byte R, byte G, byte B) Rgb(string? hex, (byte, byte, byte) fb)
	{
		if (string.IsNullOrWhiteSpace(hex))
		{
			return fb;
		}
		string text = hex.Trim().TrimStart('#');
		if (text.Length != 6 || !int.TryParse(text, NumberStyles.HexNumber, null, out var result))
		{
			return fb;
		}
		return (R: (byte)(result >> 16), G: (byte)(result >> 8), B: (byte)result);
	}

	private static byte[] Shape(int id, string path, double size, (byte R, byte G, byte B) c)
	{
		double k = size * 20.0 / 24.0;
		List<List<(int, int)>> list = (from pts in Flatten(path).Select((List<(double X, double Y)> cn) =>
			{
				List<(int, int)> list2 = cn.Select(((double X, double Y) q) => ((int)Math.Round((q.X - 12.0) * k), (int)Math.Round((q.Y - 12.0) * k))).ToList();
				if (list2.Count > 1)
				{
					(int, int) tuple3 = list2[0];
					(int, int) tuple4 = list2[list2.Count - 1];
					if (tuple3.Item1 == tuple4.Item1 && tuple3.Item2 == tuple4.Item2)
					{
						list2.RemoveAt(list2.Count - 1);
					}
				}
				long num10 = 0L;
				for (int num11 = 0; num11 < list2.Count; num11++)
				{
					(int, int) tuple5 = list2[num11];
					(int, int) tuple6 = list2[(num11 + 1) % list2.Count];
					num10 += (long)tuple5.Item1 * (long)tuple6.Item2 - (long)tuple6.Item1 * (long)tuple5.Item2;
				}
				if (num10 < 0)
				{
					list2.Reverse();
				}
				return list2;
			})
			where pts.Count >= 3
			select pts).ToList();
		int num = list.SelectMany((List<(int, int)> q) => q).Min(((int, int) q) => q.Item1);
		int num2 = list.SelectMany((List<(int, int)> q) => q).Max(((int, int) q) => q.Item1);
		int num3 = list.SelectMany((List<(int, int)> q) => q).Min(((int, int) q) => q.Item2);
		int num4 = list.SelectMany((List<(int, int)> q) => q).Max(((int, int) q) => q.Item2);
		MgSwf.BitWriter bitWriter = new MgSwf.BitWriter();
		int num5 = new int[4] { num, num2, num3, num4 }.Select(MgSwf.SignedBits).Max();
		bitWriter.WriteBits(num5, 5);
		bitWriter.WriteBits(num, num5);
		bitWriter.WriteBits(num2, num5);
		bitWriter.WriteBits(num3, num5);
		bitWriter.WriteBits(num4, num5);
		bitWriter.Align();
		bitWriter.WriteByte(1);
		bitWriter.WriteByte(0);
		bitWriter.WriteByte(c.R);
		bitWriter.WriteByte(c.G);
		bitWriter.WriteByte(c.B);
		bitWriter.WriteByte(byte.MaxValue);
		bitWriter.WriteByte(0);
		bitWriter.WriteBits(1, 4);
		bitWriter.WriteBits(0, 4);
		foreach (List<(int, int)> item in list)
		{
			bitWriter.WriteBits(0, 1);
			bitWriter.WriteBits(5, 5);
			int num6 = Math.Max(MgSwf.SignedBits(item[0].Item1), MgSwf.SignedBits(item[0].Item2));
			bitWriter.WriteBits(num6, 5);
			bitWriter.WriteBits(item[0].Item1, num6);
			bitWriter.WriteBits(item[0].Item2, num6);
			bitWriter.WriteBits(1, 1);
			for (int num7 = 1; num7 <= item.Count; num7++)
			{
				(int, int) tuple = item[num7 - 1];
				(int, int) tuple2 = item[num7 % item.Count];
				int num8 = tuple2.Item1 - tuple.Item1;
				int num9 = tuple2.Item2 - tuple.Item2;
				if (num8 != 0 || num9 != 0)
				{
					MinimapHitBitmapService.WriteStraightEdge(bitWriter, num8, num9);
				}
			}
		}
		bitWriter.WriteBits(0, 6);
		bitWriter.Align();
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(BitConverter.GetBytes((ushort)id));
		memoryStream.Write(bitWriter.ToArray());
		byte[] array = memoryStream.ToArray();
		using MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(MgSwf.TagHeader(32, array.Length));
		memoryStream2.Write(array);
		return memoryStream2.ToArray();
	}

	private static byte[] Placement(int depth, int charId, double cx, double cy, string name)
	{
		MgSwf.BitWriter bitWriter = new MgSwf.BitWriter();
		bitWriter.WriteByte(38);
		bitWriter.WriteUInt16((ushort)depth);
		bitWriter.WriteUInt16((ushort)charId);
		bitWriter.WriteBits(0, 1);
		bitWriter.WriteBits(0, 1);
		int num = (int)Math.Round(cx * 20.0);
		int num2 = (int)Math.Round(cy * 20.0);
		int num3 = Math.Max(MgSwf.SignedBits(num), MgSwf.SignedBits(num2));
		bitWriter.WriteBits(num3, 5);
		bitWriter.WriteBits(num, num3);
		bitWriter.WriteBits(num2, num3);
		bitWriter.Align();
		byte[] array = bitWriter.ToArray();
		byte[] bytes = Encoding.ASCII.GetBytes(name);
		byte[] array2 = new byte[array.Length + bytes.Length + 1];
		array.CopyTo(array2, 0);
		bytes.CopyTo(array2, array.Length);
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(MgSwf.TagHeader(26, array2.Length));
		memoryStream.Write(array2);
		return memoryStream.ToArray();
	}

	public static byte[]? Apply(byte[] gfxBytes, MinimapTweaks t, out string? error, out int placed)
	{
		error = null;
		placed = 0;
		if (!Requested(t))
		{
			return gfxBytes;
		}
		if (gfxBytes == null || gfxBytes.Length < 32 || gfxBytes[0] != 71 || gfxBytes[1] != 70 || gfxBytes[2] != 88)
		{
			error = "gfx не распознан";
			return null;
		}
		try
		{
			byte[] d = gfxBytes;
			List<MgSwf.Tag> list = MgSwf.WalkTop(d, out var tagStart);
			int cid = MgSwf.ExportId(d, list, "HEALTH_ARMOUR_ABILITY_SMALL") ?? (-1);
			MgSwf.Tag tag = list.FirstOrDefault((MgSwf.Tag x) => x.Code == 39 && x.BodyEnd - x.BodyStart >= 4 && x.SpriteId(d) == cid);
			if (cid < 0 || tag.End == 0)
			{
				error = "HEALTH_ARMOUR_ABILITY_SMALL не найден";
				return gfxBytes;
			}
			int num = 0;
			foreach (MgSwf.Tag item in list)
			{
				bool flag = item.Code == 39 || MgSwf.IsDefineWithId(item.Code);
				if (!flag)
				{
					tagStart = item.Code;
					bool flag2 = ((tagStart == 1001 || tagStart == 1005 || (uint)(tagStart - 1008) <= 1u) ? true : false);
					flag = flag2;
				}
				if (flag && item.BodyEnd - item.BodyStart >= 2)
				{
					int num2 = MgSwf.U16(d, item.BodyStart);
					if (num2 < 65535 && num2 > num)
					{
						num = num2;
					}
				}
			}
			int num3 = num + 1;
			double size = Math.Clamp(t.IconSize ?? 9.0, 3.0, 40.0);
			MemoryStream memoryStream = new MemoryStream();
			List<(string, int, double, double)> list2 = new List<(string, int, double, double)>();
			if (IsKnown(t.IconHp))
			{
				int num4 = num3++;
				memoryStream.Write(Shape(num4, Paths[t.IconHp], size, Rgb(t.IconHpColor, (byte.MaxValue, byte.MaxValue, byte.MaxValue))));
				list2.Add(("mgHpIcon", num4, t.IconHpX ?? 14.0, t.IconHpY ?? 116.0));
			}
			if (IsKnown(t.IconAr))
			{
				int num5 = num3++;
				memoryStream.Write(Shape(num5, Paths[t.IconAr], size, Rgb(t.IconArColor, (151, 220, byte.MaxValue))));
				list2.Add(("mgArIcon", num5, t.IconArX ?? 104.0, t.IconArY ?? 116.0));
			}
			List<MgSwf.Tag> list3 = MgSwf.Walk(d, tag.BodyStart + 4, tag.BodyEnd);
			int num6 = 0;
			foreach (MgSwf.Tag item2 in list3)
			{
				if (!Ours(item2))
				{
					int? num7 = MgSwf.DisplayDepth(d, item2);
					if (num7.HasValue)
					{
						int valueOrDefault = num7.GetValueOrDefault();
						num6 = Math.Max(num6, valueOrDefault);
					}
				}
			}
			using (MemoryStream memoryStream2 = new MemoryStream())
			{
				memoryStream2.Write(d, tag.BodyStart, 4);
				bool flag3 = false;
				foreach (MgSwf.Tag item3 in list3)
				{
					if (Ours(item3))
					{
						continue;
					}
					if (!flag3 && (item3.Code == 1 || item3.Code == 0))
					{
						int num8 = Math.Min(65533, num6 + 1);
						foreach (var item4 in list2)
						{
							memoryStream2.Write(Placement(num8++, item4.Item2, item4.Item3, item4.Item4, item4.Item1));
						}
						flag3 = true;
					}
					memoryStream2.Write(d, item3.Start, item3.End - item3.Start);
				}
				if (!flag3)
				{
					error = "у слоя нет кадра";
					return gfxBytes;
				}
				placed = list2.Count;
				byte[] array = memoryStream2.ToArray();
				using MemoryStream memoryStream3 = new MemoryStream(d.Length + (int)memoryStream.Length + 64);
				memoryStream3.Write(d, 0, tag.Start);
				memoryStream.Position = 0L;
				memoryStream.CopyTo(memoryStream3);
				memoryStream3.Write(MgSwf.TagHeader(39, array.Length));
				memoryStream3.Write(array);
				memoryStream3.Write(d, tag.End, d.Length - tag.End);
				byte[] array2 = memoryStream3.ToArray();
				BitConverter.GetBytes((uint)array2.Length).CopyTo(array2, 4);
				return array2;
			}
			bool Ours(MgSwf.Tag st)
			{
				bool flag4 = st.Code == 26;
				if (flag4)
				{
					string text = MgSwf.ParsePlaceObject2(d, st)?.Name;
					bool flag5 = ((text == "mgHpIcon" || text == "mgArIcon") ? true : false);
					flag4 = flag5;
				}
				return flag4;
			}
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return null;
		}
	}
}
