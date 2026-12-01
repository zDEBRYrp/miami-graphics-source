using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Water;

public static class WaterQuadsFile
{
	public sealed record Quad(float MinX, float MaxX, float MinY, float MaxY, float Z, int[] Alpha, bool Invisible)
	{
		public float CenterX => (MinX + MaxX) / 2f;

		public float CenterY => (MinY + MaxY) / 2f;
	}

	public sealed record WaveQuad(float MinX, float MaxX, float MinY, float MaxY, float Amplitude, float XDirection, float YDirection);

	public sealed record Parsed(List<Quad> Water, int Calming, List<WaveQuad> Waves);

	public const string MainPath = "common/data/levels/gta5/water.xml";

	public const string CayoPath = "common/data/levels/gta5/water_heistisland.xml";

	public const string MainCommonPath = "data/levels/gta5/water.xml";

	public static readonly (float MinX, float MaxX, float MinY, float MaxY) SwampBox = (MinX: -2700f, MaxX: -1700f, MinY: 2380f, MaxY: 2900f);

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static readonly Regex Item = new Regex("<Item>.*?</Item>", RegexOptions.Singleline | RegexOptions.CultureInvariant);

	private static readonly Regex[] AlphaFields = new Regex[4]
	{
		Field("a1"),
		Field("a2"),
		Field("a3"),
		Field("a4")
	};

	private static readonly Regex FMinX = Field("minX");

	private static readonly Regex FMaxX = Field("maxX");

	private static readonly Regex FMinY = Field("minY");

	private static readonly Regex FMaxY = Field("maxY");

	private static readonly Regex FZ = Field("z");

	private static readonly Regex FInv = Field("IsInvisible");

	private static readonly Regex FAmp = Field("Amplitude");

	private static readonly Regex FXd = Field("XDirection");

	private static readonly Regex FYd = Field("YDirection");

	private static readonly Regex FDamp = Field("fDampening");

	private static Regex Field(string name)
	{
		return new Regex("(<" + name + "\\s+value\\s*=\\s*\")([^\"]*)(\")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
	}

	public static Encoding EncodingOf(byte[] bytes)
	{
		if (bytes.Length < 2 || bytes[0] != byte.MaxValue || bytes[1] != 254)
		{
			return new UTF8Encoding(bytes.Length >= 3 && bytes[0] == 239);
		}
		return Encoding.Unicode;
	}

	private static string Text(byte[] bytes)
	{
		string text = EncodingOf(bytes).GetString(bytes);
		if (text.Length <= 0 || text[0] != '\ufeff')
		{
			return text;
		}
		string text2 = text;
		return text2.Substring(1, text2.Length - 1);
	}

	private static byte[] Bytes(byte[] original, string text)
	{
		Encoding encoding = EncodingOf(original);
		byte[] bytes = encoding.GetBytes(text);
		byte[] preamble = encoding.GetPreamble();
		if (original.Length < preamble.Length || preamble.Length == 0 || !original.AsSpan(0, preamble.Length).SequenceEqual(preamble))
		{
			return bytes;
		}
		return preamble.Concat(bytes).ToArray();
	}

	private static (int Start, int End)? Section(string d, string tag)
	{
		int num = d.IndexOf("<" + tag + ">", StringComparison.OrdinalIgnoreCase);
		if (num < 0)
		{
			return null;
		}
		num += tag.Length + 2;
		int num2 = d.IndexOf("</" + tag + ">", num, StringComparison.OrdinalIgnoreCase);
		if (num2 < num)
		{
			return null;
		}
		return (num, num2);
	}

	private static float Num(Regex f, string item, float fallback = 0f)
	{
		Match match = f.Match(item);
		if (!match.Success || !float.TryParse(match.Groups[2].Value.Trim().Replace(',', '.'), NumberStyles.Float, Inv, out var result))
		{
			return fallback;
		}
		return result;
	}

	public static Parsed Parse(byte[] bytes)
	{
		string text = Text(bytes);
		if (text.Contains("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) || text.Contains("<!ENTITY", StringComparison.OrdinalIgnoreCase))
		{
			throw new FormatException("water.xml: DTD не допускается");
		}
		if (!text.Contains("<WaterData", StringComparison.OrdinalIgnoreCase))
		{
			throw new FormatException("water.xml: нет корня WaterData");
		}
		List<Quad> list = new List<Quad>();
		(int, int)? tuple = Section(text, "WaterQuads");
		if (tuple.HasValue)
		{
			(int, int) valueOrDefault = tuple.GetValueOrDefault();
			Regex item = Item;
			var (num, _) = valueOrDefault;
			foreach (Match item4 in item.Matches(text.Substring(num, valueOrDefault.Item2 - num)))
			{
				string it = item4.Value;
				int[] alpha = AlphaFields.Select((Regex f) => (int)Math.Round(Num(f, it, 26f))).ToArray();
				float minX = Num(FMinX, it);
				float maxX = Num(FMaxX, it);
				float minY = Num(FMinY, it);
				float maxY = Num(FMaxY, it);
				float z = Num(FZ, it);
				Match match2 = FInv.Match(it);
				list.Add(new Quad(minX, maxX, minY, maxY, z, alpha, match2 != null && match2.Success && match2.Groups[2].Value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase)));
			}
		}
		tuple = Section(text, "CalmingQuads");
		int num2;
		if (tuple.HasValue)
		{
			(int, int) valueOrDefault2 = tuple.GetValueOrDefault();
			Regex item2 = Item;
			int num = valueOrDefault2.Item1;
			num2 = item2.Matches(text.Substring(num, valueOrDefault2.Item2 - num)).Count;
		}
		else
		{
			num2 = 0;
		}
		int calming = num2;
		List<WaveQuad> list2 = new List<WaveQuad>();
		tuple = Section(text, "WaveQuads");
		if (tuple.HasValue)
		{
			(int, int) valueOrDefault3 = tuple.GetValueOrDefault();
			Regex item3 = Item;
			var (num, _) = valueOrDefault3;
			foreach (Match item5 in item3.Matches(text.Substring(num, valueOrDefault3.Item2 - num)))
			{
				string value = item5.Value;
				list2.Add(new WaveQuad(Num(FMinX, value), Num(FMaxX, value), Num(FMinY, value), Num(FMaxY, value), Num(FAmp, value), Num(FXd, value), Num(FYd, value)));
			}
		}
		return new Parsed(list, calming, list2);
	}

	public static WaterBody BodyOf(Quad q, bool cayo = false)
	{
		if (cayo)
		{
			return WaterBody.Sea;
		}
		if (q.Z >= 0.5f)
		{
			return WaterBody.Lakes;
		}
		var (num, num2, num3, num4) = SwampBox;
		if (!(q.CenterX >= num) || !(q.CenterX <= num2) || !(q.CenterY >= num3) || !(q.CenterY <= num4))
		{
			return WaterBody.Sea;
		}
		return WaterBody.Swamp;
	}

	public static int? BaseAlpha(Parsed p, WaterBody body, bool cayo = false)
	{
		return ((IEnumerable<IGrouping<int, int>>)(from a in p.Water.Where((Quad q) => BodyOf(q, cayo) == body).SelectMany((Quad q) => q.Alpha)
			group a by a into g
			orderby g.Count() descending, g.Key
			select g)).Select((Func<IGrouping<int, int>, int?>)((IGrouping<int, int> g) => g.Key)).FirstOrDefault();
	}

	public static string Format(double v)
	{
		return v.ToString("0.######", Inv);
	}

	public static byte[] Apply(byte[] bytes, WaterProject p, bool cayo = false)
	{
		p = p.Normalized();
		string d = Text(bytes);
		Parse(bytes);
		StringBuilder sb = new StringBuilder(d.Length + 256);
		int pos = 0;
		(int, int)? tuple = Section(d, "WaterQuads");
		if (tuple.HasValue)
		{
			(int, int) valueOrDefault = tuple.GetValueOrDefault();
			Copy(valueOrDefault.Item1);
			Regex item = Item;
			string text = d;
			int item2 = valueOrDefault.Item1;
			string value = item.Replace(text.Substring(item2, valueOrDefault.Item2 - item2), (Match m) =>
			{
				Quad q = ParseQuad(m.Value);
				int? num3 = ((!cayo) ? p.Of(BodyOf(q)) : (p.Cayo ? p.Sea : null))?.Alpha;
				if (!num3.HasValue)
				{
					return m.Value;
				}
				int a = num3.GetValueOrDefault();
				string text5 = m.Value;
				Regex[] alphaFields = AlphaFields;
				for (int i = 0; i < alphaFields.Length; i++)
				{
					text5 = alphaFields[i].Replace(text5, (Match x) => x.Groups[1].Value + a.ToString(Inv) + x.Groups[3].Value, 1);
				}
				return text5;
			});
			sb.Append(value);
			pos = valueOrDefault.Item2;
		}
		int num;
		if (cayo)
		{
			num = (p.Cayo ? 1 : 0);
			if (num == 0)
			{
				goto IL_0196;
			}
		}
		else
		{
			num = 1;
		}
		if (Math.Abs(p.Calm - 1.0) > 0.001)
		{
			tuple = Section(d, "CalmingQuads");
			if (tuple.HasValue)
			{
				(int, int) valueOrDefault2 = tuple.GetValueOrDefault();
				Copy(valueOrDefault2.Item1);
				StringBuilder stringBuilder = sb;
				Regex item3 = Item;
				string text2 = d;
				var (item2, _) = valueOrDefault2;
				stringBuilder.Append(item3.Replace(text2.Substring(item2, valueOrDefault2.Item2 - item2), (Match m) => FDamp.Replace(m.Value, (Match x) => x.Groups[1].Value + Format(Math.Clamp((double)Num(FDamp, m.Value) * p.Calm, 0.0, 1.0)) + x.Groups[3].Value, 1)));
				pos = valueOrDefault2.Item2;
			}
		}
		goto IL_0196;
		IL_0196:
		if (num != 0 && (Math.Abs(p.WaveHeight - 1.0) > 0.001 || p.WaveDirection.HasValue))
		{
			tuple = Section(d, "WaveQuads");
			if (tuple.HasValue)
			{
				(int, int) valueOrDefault3 = tuple.GetValueOrDefault();
				Copy(valueOrDefault3.Item1);
				double? rx = null;
				double? ry = null;
				double? waveDirection = p.WaveDirection;
				if (waveDirection.HasValue)
				{
					double valueOrDefault4 = waveDirection.GetValueOrDefault();
					double num2 = valueOrDefault4 * Math.PI / 180.0;
					rx = Math.Round(Math.Sin(num2), 6);
					ry = Math.Round(Math.Cos(num2), 6);
				}
				StringBuilder stringBuilder2 = sb;
				Regex item4 = Item;
				string text3 = d;
				var (item2, _) = valueOrDefault3;
				stringBuilder2.Append(item4.Replace(text3.Substring(item2, valueOrDefault3.Item2 - item2), (Match m) =>
				{
					string text5 = m.Value;
					if (Math.Abs(p.WaveHeight - 1.0) > 0.001)
					{
						text5 = FAmp.Replace(text5, (Match x) => x.Groups[1].Value + Format(Math.Round((double)Num(FAmp, m.Value) * p.WaveHeight, 4)) + x.Groups[3].Value, 1);
					}
					if (rx.HasValue)
					{
						double X = rx.GetValueOrDefault();
						if (ry.HasValue)
						{
							double Y = ry.GetValueOrDefault();
							text5 = FXd.Replace(text5, (Match x) => x.Groups[1].Value + Format(X) + x.Groups[3].Value, 1);
							text5 = FYd.Replace(text5, (Match x) => x.Groups[1].Value + Format(Y) + x.Groups[3].Value, 1);
						}
					}
					return text5;
				}));
				pos = valueOrDefault3.Item2;
			}
		}
		Copy(d.Length);
		string text4 = sb.ToString();
		if (text4 == d)
		{
			return bytes;
		}
		byte[] array = Bytes(bytes, text4);
		Verify(bytes, array);
		return array;
		void Copy(int upTo)
		{
			sb.Append(d, pos, upTo - pos);
			pos = upTo;
		}
	}

	private static Quad ParseQuad(string it)
	{
		return new Quad(Num(FMinX, it), Num(FMaxX, it), Num(FMinY, it), Num(FMaxY, it), Num(FZ, it), Array.Empty<int>(), Invisible: false);
	}

	private static void Verify(byte[] before, byte[] after)
	{
		Parsed parsed = Parse(before);
		Parsed parsed2 = Parse(after);
		if (parsed.Water.Count != parsed2.Water.Count || parsed.Calming != parsed2.Calming || parsed.Waves.Count != parsed2.Waves.Count)
		{
			throw new InvalidOperationException("water.xml: после правки изменилось число квадов");
		}
		for (int i = 0; i < parsed.Water.Count; i++)
		{
			Quad quad = parsed.Water[i];
			Quad quad2 = parsed2.Water[i];
			if (quad.MinX != quad2.MinX || quad.MaxX != quad2.MaxX || quad.MinY != quad2.MinY || quad.MaxY != quad2.MaxY || quad.Z != quad2.Z)
			{
				throw new InvalidOperationException($"water.xml: правка задела границы квада {i}");
			}
		}
	}
}
