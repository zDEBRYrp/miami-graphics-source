using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MiamiGraphics.Core.Services.TracerPreview;

public static class PyJson
{
	public static byte[] Dumps(object? value)
	{
		StringBuilder stringBuilder = new StringBuilder(4096);
		Write(stringBuilder, value);
		return Encoding.UTF8.GetBytes(stringBuilder.ToString());
	}

	public static string DumpsString(object? value)
	{
		StringBuilder stringBuilder = new StringBuilder(4096);
		Write(stringBuilder, value);
		return stringBuilder.ToString();
	}

	public static string Repr(double d)
	{
		if (double.IsNaN(d))
		{
			return "NaN";
		}
		if (double.IsPositiveInfinity(d))
		{
			return "Infinity";
		}
		if (double.IsNegativeInfinity(d))
		{
			return "-Infinity";
		}
		bool flag = BitConverter.DoubleToInt64Bits(d) < 0;
		if (d == 0.0)
		{
			if (!flag)
			{
				return "0.0";
			}
			return "-0.0";
		}
		string text = Math.Abs(d).ToString("R", CultureInfo.InvariantCulture);
		int num = 0;
		int num2 = text.IndexOfAny(new char[2] { 'E', 'e' });
		string text2 = text;
		string text3;
		int num3;
		if (num2 >= 0)
		{
			text3 = text;
			num3 = num2 + 1;
			num = int.Parse(text3.Substring(num3, text3.Length - num3), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
			text2 = text.Substring(0, num2);
		}
		int num4 = text2.IndexOf('.');
		string obj = ((num4 >= 0) ? text2.Substring(0, num4) : text2);
		string text4;
		if (num4 < 0)
		{
			text4 = "";
		}
		else
		{
			text3 = text2;
			num3 = num4 + 1;
			text4 = text3.Substring(num3, text3.Length - num3);
		}
		string text5 = text4;
		string text6 = obj + text5;
		int num5 = obj.Length + num;
		int i;
		for (i = 0; i < text6.Length - 1 && text6[i] == '0'; i++)
		{
		}
		text3 = text6;
		num3 = i;
		text6 = text3.Substring(num3, text3.Length - num3);
		num5 -= i;
		text6 = text6.TrimEnd('0');
		if (text6.Length == 0)
		{
			text6 = "0";
		}
		int length = text6.Length;
		StringBuilder stringBuilder = new StringBuilder(24);
		if (flag)
		{
			stringBuilder.Append('-');
		}
		switch (num5)
		{
		default:
		{
			stringBuilder.Append(text6[0]);
			if (length > 1)
			{
				stringBuilder.Append('.').Append(text6, 1, length - 1);
			}
			int num6 = num5 - 1;
			stringBuilder.Append('e').Append((num6 < 0) ? '-' : '+');
			stringBuilder.Append(Math.Abs(num6).ToString("00", CultureInfo.InvariantCulture));
			break;
		}
		case -3:
		case -2:
		case -1:
		case 0:
			stringBuilder.Append("0.").Append('0', -num5).Append(text6);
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
			if (num5 >= length)
			{
				stringBuilder.Append(text6).Append('0', num5 - length).Append(".0");
			}
			else
			{
				stringBuilder.Append(text6, 0, num5).Append('.').Append(text6, num5, length - num5);
			}
			break;
		}
		return stringBuilder.ToString();
	}

	private static void Str(StringBuilder sb, string s)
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
			if (c < ' ')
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

	private static void Write(StringBuilder sb, object? v)
	{
		if (v != null)
		{
			if (!(v is string s))
			{
				if (!(v is bool flag))
				{
					if (!(v is int num))
					{
						if (!(v is long num2))
						{
							if (!(v is double d))
							{
								if (!(v is float num3))
								{
									if (!(v is IDictionary dictionary))
									{
										if (v is IEnumerable enumerable)
										{
											sb.Append('[');
											bool flag2 = true;
											foreach (object item in enumerable)
											{
												if (!flag2)
												{
													sb.Append(',');
												}
												flag2 = false;
												Write(sb, item);
											}
											sb.Append(']');
											return;
										}
										throw new InvalidOperationException("PyJson: " + v.GetType());
									}
									sb.Append('{');
									bool flag3 = true;
									foreach (string item2 in dictionary.Keys.Cast<string>().OrderBy((string k) => k, StringComparer.Ordinal))
									{
										if (!flag3)
										{
											sb.Append(',');
										}
										flag3 = false;
										Str(sb, item2);
										sb.Append(':');
										Write(sb, dictionary[item2]);
									}
									sb.Append('}');
								}
								else
								{
									sb.Append(Repr(num3));
								}
							}
							else
							{
								sb.Append(Repr(d));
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
					sb.Append(flag ? "true" : "false");
				}
			}
			else
			{
				Str(sb, s);
			}
		}
		else
		{
			sb.Append("null");
		}
	}
}
