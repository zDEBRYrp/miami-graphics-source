using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MiamiGraphics.Core.Services.Fx;

internal static class FxJson
{
	public static string Write(object? v)
	{
		StringBuilder stringBuilder = new StringBuilder();
		WriteValue(stringBuilder, v);
		return stringBuilder.ToString();
	}

	private static void WriteValue(StringBuilder sb, object? v)
	{
		if (v != null)
		{
			if (!(v is string s))
			{
				if (!(v is bool flag))
				{
					if (!(v is double d))
					{
						if (!(v is int num))
						{
							if (!(v is long num2))
							{
								if (!(v is SortedDictionary<string, object> sortedDictionary))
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
											WriteValue(sb, item);
										}
										sb.Append(']');
									}
									else
									{
										WriteString(sb, Convert.ToString(v, CultureInfo.InvariantCulture) ?? "");
									}
									return;
								}
								sb.Append('{');
								bool flag3 = true;
								foreach (var (s2, v2) in sortedDictionary)
								{
									if (!flag3)
									{
										sb.Append(',');
									}
									flag3 = false;
									WriteString(sb, s2);
									sb.Append(':');
									WriteValue(sb, v2);
								}
								sb.Append('}');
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
						sb.Append(Num(d));
					}
				}
				else
				{
					sb.Append(flag ? "true" : "false");
				}
			}
			else
			{
				WriteString(sb, s);
			}
		}
		else
		{
			sb.Append("null");
		}
	}

	public static string Num(double d)
	{
		if (d == 0.0 || double.IsNaN(d) || double.IsInfinity(d))
		{
			return "0";
		}
		if (Math.Abs(d) < 1000000000000000.0 && d == Math.Floor(d))
		{
			return ((long)d).ToString(CultureInfo.InvariantCulture);
		}
		return d.ToString("R", CultureInfo.InvariantCulture);
	}

	public static void WriteString(StringBuilder sb, string s)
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
			case '\b':
				sb.Append("\\b");
				continue;
			case '\f':
				sb.Append("\\f");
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
}
