using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.BloodPreview;

internal static class PyCompat
{
	private static readonly Regex FloatRx = new Regex("^[+-]?(?:[0-9](?:_?[0-9])*(?:\\.(?:[0-9](?:_?[0-9])*)?)?|\\.[0-9](?:_?[0-9])*)(?:[eE][+-]?[0-9](?:_?[0-9])*)?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex IntRx = new Regex("^[+-]?[0-9](?:_?[0-9])*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex HexRx = new Regex("^_?[0-9a-fA-F](?:_?[0-9a-fA-F])*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static bool IsSpace(char c)
	{
		if (!char.IsWhiteSpace(c))
		{
			if (c >= '\u001c')
			{
				return c <= '\u001f';
			}
			return false;
		}
		return true;
	}

	public static string Strip(string s)
	{
		int i = 0;
		int num;
		for (num = s.Length; i < num && IsSpace(s[i]); i++)
		{
		}
		while (num > i && IsSpace(s[num - 1]))
		{
			num--;
		}
		return s.Substring(i, num - i);
	}

	public static List<string> Split(string s)
	{
		List<string> list = new List<string>();
		int i = 0;
		int length = s.Length;
		while (i < length)
		{
			for (; i < length && IsSpace(s[i]); i++)
			{
			}
			if (i >= length)
			{
				break;
			}
			int num = i;
			for (; i < length && !IsSpace(s[i]); i++)
			{
			}
			list.Add(s.Substring(num, i - num));
		}
		return list;
	}

	public static List<string> SplitLines(string s)
	{
		List<string> list = new List<string>();
		int num = 0;
		int num2 = 0;
		int length = s.Length;
		while (num2 < length)
		{
			char c = s[num2];
			bool flag;
			switch (c)
			{
			case '\n':
			case '\v':
			case '\f':
			case '\r':
			case '\u001c':
			case '\u001d':
			case '\u001e':
			case '\u0085':
			case '\u2028':
			case '\u2029':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				num2++;
				continue;
			}
			list.Add(s.Substring(num, num2 - num));
			num2 += ((c != '\r' || num2 + 1 >= length || s[num2 + 1] != '\n') ? 1 : 2);
			num = num2;
		}
		if (num < length)
		{
			list.Add(s.Substring(num));
		}
		return list;
	}

	public static string Slice(string s, int start, int stop)
	{
		int length = s.Length;
		if (start < 0)
		{
			start = Math.Max(0, start + length);
		}
		if (stop < 0)
		{
			stop = Math.Max(0, stop + length);
		}
		start = Math.Min(start, length);
		stop = Math.Min(stop, length);
		if (stop <= start)
		{
			return "";
		}
		return s.Substring(start, stop - start);
	}

	public static bool TryFloat(string s, out double v)
	{
		string text = Strip(s);
		string text2 = text;
		double num = 1.0;
		if (text2.Length > 0 && (text2[0] == '+' || text2[0] == '-'))
		{
			if (text2[0] == '-')
			{
				num = -1.0;
			}
			text2 = text2.Substring(1);
		}
		string text3 = text2.ToLowerInvariant();
		if ((text3 == "inf" || text3 == "infinity") ? true : false)
		{
			v = num * double.PositiveInfinity;
			return true;
		}
		if (text3 == "nan")
		{
			v = double.NaN;
			return true;
		}
		if (!FloatRx.IsMatch(text))
		{
			v = 0.0;
			return false;
		}
		v = double.Parse(text.Replace("_", ""), NumberStyles.Float, CultureInfo.InvariantCulture);
		return true;
	}

	public static double Float(string? s)
	{
		if (s == null)
		{
			throw new FormatException("float() argument must be a string or a real number, not 'NoneType'");
		}
		if (!TryFloat(s, out var v))
		{
			throw new FormatException("could not convert string to float: '" + s + "'");
		}
		return v;
	}

	public static bool TryInt(string s, out BigInteger v)
	{
		string text = Strip(s);
		if (!IntRx.IsMatch(text))
		{
			v = default;
			return false;
		}
		v = BigInteger.Parse(text.Replace("_", ""), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
		return true;
	}

	public static object Num(string v)
	{
		if (v.StartsWith("0x", StringComparison.Ordinal))
		{
			string text = v.Substring(2);
			if (HexRx.IsMatch(text))
			{
				return BigInteger.Parse("0" + text.Replace("_", ""), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
			}
			return v;
		}
		if (!TryFloat(v, out var v2))
		{
			return v;
		}
		if (!double.IsNaN(v2) && !double.IsInfinity(v2) && Math.Floor(v2) == v2 && !v.Contains('.') && !v.ToLowerInvariant().Contains('e'))
		{
			return new BigInteger(v2);
		}
		return v2;
	}

	public static string Repr(double d)
	{
		if (double.IsNaN(d))
		{
			return "nan";
		}
		if (double.IsPositiveInfinity(d))
		{
			return "inf";
		}
		if (double.IsNegativeInfinity(d))
		{
			return "-inf";
		}
		if (d == 0.0)
		{
			if (BitConverter.DoubleToInt64Bits(d) >= 0)
			{
				return "0.0";
			}
			return "-0.0";
		}
		string text = d.ToString("R", CultureInfo.InvariantCulture);
		bool flag = text[0] == '-';
		if (flag)
		{
			text = text.Substring(1);
		}
		int num = 0;
		int num2 = text.IndexOfAny(new char[2] { 'E', 'e' });
		if (num2 >= 0)
		{
			num = int.Parse(text.Substring(num2 + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
			text = text.Substring(0, num2);
		}
		int num3 = text.IndexOf('.');
		string obj = ((num3 >= 0) ? text.Substring(0, num3) : text);
		string text2 = ((num3 >= 0) ? text.Substring(num3 + 1) : "");
		string text3 = obj + text2;
		int num4 = obj.Length + num;
		int num5 = 0;
		while (num5 < text3.Length - 1 && text3[num5] == '0')
		{
			num5++;
			num4--;
		}
		text3 = text3.Substring(num5).TrimEnd('0');
		if (text3.Length == 0)
		{
			text3 = "0";
		}
		StringBuilder stringBuilder = new StringBuilder();
		if (flag)
		{
			stringBuilder.Append('-');
		}
		switch (num4)
		{
		default:
		{
			stringBuilder.Append(text3[0]);
			if (text3.Length > 1)
			{
				stringBuilder.Append('.').Append(text3, 1, text3.Length - 1);
			}
			int num6 = num4 - 1;
			stringBuilder.Append('e').Append((num6 < 0) ? '-' : '+').Append(Math.Abs(num6).ToString("00", CultureInfo.InvariantCulture));
			break;
		}
		case -3:
		case -2:
		case -1:
		case 0:
			stringBuilder.Append("0.").Append('0', -num4).Append(text3);
			break;
		case 1:
		case 2:
		case 3:
		case 4:
		case 5:
		case 6:
		case 7:
		case 8:
		case 9:
		case 10:
		case 11:
		case 12:
		case 13:
		case 14:
		case 15:
		case 16:
			if (num4 >= text3.Length)
			{
				stringBuilder.Append(text3).Append('0', num4 - text3.Length).Append(".0");
			}
			else
			{
				stringBuilder.Append(text3, 0, num4).Append('.').Append(text3, num4, text3.Length - num4);
			}
			break;
		}
		return stringBuilder.ToString();
	}

	public static void Json(StringBuilder sb, object? v, bool compact, bool ensureAscii, bool sortKeys = false)
	{
		if (v != null)
		{
			if (!(v is string s))
			{
				if (!(v is bool flag))
				{
					if (!(v is BigInteger bigInteger))
					{
						if (!(v is int num))
						{
							if (!(v is long num2))
							{
								if (!(v is double d))
								{
									if (!(v is PyDict pyDict))
									{
										if (v is IList list)
										{
											sb.Append('[');
											for (int i = 0; i < list.Count; i++)
											{
												if (i > 0)
												{
													sb.Append(compact ? "," : ", ");
												}
												Json(sb, list[i], compact, ensureAscii, sortKeys);
											}
											sb.Append(']');
											return;
										}
										throw new InvalidOperationException("PyCompat.Json: " + v.GetType());
									}
									sb.Append('{');
									bool flag2 = true;
									IReadOnlyList<string> readOnlyList;
									if (!sortKeys)
									{
										readOnlyList = pyDict.Keys;
									}
									else
									{
										IReadOnlyList<string> readOnlyList2 = SortedOrdinal(pyDict.Keys);
										readOnlyList = readOnlyList2;
									}
									foreach (string item in readOnlyList)
									{
										if (!flag2)
										{
											sb.Append(compact ? "," : ", ");
										}
										flag2 = false;
										Str(sb, item, ensureAscii);
										sb.Append(compact ? ":" : ": ");
										Json(sb, pyDict.Get(item), compact, ensureAscii, sortKeys);
									}
									sb.Append('}');
								}
								else
								{
									StringBuilder stringBuilder = sb;
									string? value;
									if (double.IsNaN(d))
									{
										value = "NaN";
									}
									else if (double.IsPositiveInfinity(d))
									{
										value = "Infinity";
									}
									else
									{
										value = (double.IsNegativeInfinity(d) ? "-Infinity" : Repr(d));
									}
									stringBuilder.Append(value);
								}
							}
							else
							{
								sb.Append(num2.ToString(CultureInfo.InvariantCulture));
							}
						}
						else
						{
							sb.Append(num.ToString(CultureInfo.InvariantCulture));
						}
					}
					else
					{
						sb.Append(bigInteger.ToString(CultureInfo.InvariantCulture));
					}
				}
				else
				{
					sb.Append(flag ? "true" : "false");
				}
			}
			else
			{
				Str(sb, s, ensureAscii);
			}
		}
		else
		{
			sb.Append("null");
		}
	}

	public static string Json(object? v, bool compact, bool ensureAscii, bool sortKeys = false)
	{
		StringBuilder stringBuilder = new StringBuilder();
		Json(stringBuilder, v, compact, ensureAscii, sortKeys);
		return stringBuilder.ToString();
	}

	private static List<string> SortedOrdinal(IEnumerable<string> keys)
	{
		List<string> list = new List<string>(keys);
		list.Sort(StringComparer.Ordinal);
		return list;
	}

	private static void Str(StringBuilder sb, string s, bool ensureAscii)
	{
		sb.Append('"');
		foreach (char c in s)
		{
			switch (c)
			{
			case '"':
				sb.Append("\\\"");
				continue;
			case '\\':
				sb.Append("\\\\");
				continue;
			case '\n':
				sb.Append("\\n");
				continue;
			case '\r':
				sb.Append("\\r");
				continue;
			case '\t':
				sb.Append("\\t");
				continue;
			case '\b':
				sb.Append("\\b");
				continue;
			case '\f':
				sb.Append("\\f");
				continue;
			}
			if (c < ' ' || (ensureAscii && c > '~'))
			{
				StringBuilder stringBuilder = sb.Append("\\u");
				int num = c;
				stringBuilder.Append(num.ToString("x4", CultureInfo.InvariantCulture));
			}
			else
			{
				sb.Append(c);
			}
		}
		sb.Append('"');
	}
}
