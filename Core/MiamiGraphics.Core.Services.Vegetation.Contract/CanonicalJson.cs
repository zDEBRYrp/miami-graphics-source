using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

internal static class CanonicalJson
{
	public static SortedDictionary<string, object?> Obj(params (string Key, object? Value)[] items)
	{
		SortedDictionary<string, object> sortedDictionary = new SortedDictionary<string, object>(StringComparer.Ordinal);
		for (int i = 0; i < items.Length; i++)
		{
			(string Key, object? Value) tuple = items[i];
			string item = tuple.Key;
			object item2 = tuple.Value;
			sortedDictionary[item] = item2;
		}
		return sortedDictionary;
	}

	public static string Write(object? value)
	{
		StringBuilder stringBuilder = new StringBuilder();
		WriteValue(stringBuilder, value);
		return stringBuilder.ToString();
	}

	private static void WriteValue(StringBuilder sb, object? value)
	{
		if (value != null)
		{
			if (!(value is string s))
			{
				if (!(value is bool flag))
				{
					if (!(value is int num))
					{
						if (!(value is double num2))
						{
							if (!(value is SortedDictionary<string, object> sortedDictionary))
							{
								if (value is IEnumerable enumerable)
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
									return;
								}
								throw new ArgumentException("Канонический JSON: неизвестный тип " + value.GetType());
							}
							sb.Append('{');
							bool flag3 = true;
							foreach (var (s2, value2) in sortedDictionary)
							{
								if (!flag3)
								{
									sb.Append(',');
								}
								flag3 = false;
								WriteString(sb, s2);
								sb.Append(':');
								WriteValue(sb, value2);
							}
							sb.Append('}');
						}
						else
						{
							StringBuilder stringBuilder = sb;
							string? value3;
							if (double.IsFinite(num2))
							{
								value3 = ((num2 == 0.0) ? "0" : num2.ToString("R", CultureInfo.InvariantCulture));
							}
							else
							{
								value3 = "null";
							}
							stringBuilder.Append(value3);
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
				WriteString(sb, s);
			}
		}
		else
		{
			sb.Append("null");
		}
	}

	private static void WriteString(StringBuilder sb, string s)
	{
		sb.Append('"');
		for (int i = 0; i < s.Length; i++)
		{
			char c = s[i];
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
			else if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
			{
				sb.Append(c).Append(s[++i]);
			}
			else if (char.IsSurrogate(c))
			{
				StringBuilder stringBuilder2 = sb.Append("\\u");
				int num = c;
				stringBuilder2.Append(num.ToString("x4", CultureInfo.InvariantCulture));
			}
			else
			{
				sb.Append(c);
			}
		}
		sb.Append('"');
	}
}
