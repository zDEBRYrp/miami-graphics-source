using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace MiamiGraphics.Core.Services.CoreRedux;

internal static class MinimapTweaksKv
{
	private static readonly HashSet<string> Skip = new HashSet<string>(StringComparer.Ordinal) { "EqualityContract", "Markers", "Blips" };

	public static string? ToKv(MinimapTweaks t)
	{
		List<string> list = new List<string>();
		if (!Put(t, Default(typeof(MinimapTweaks)), "", list, all: false))
		{
			return null;
		}
		return string.Join(";", list);
	}

	public static string? MarkersKv(MinimapMarkers m)
	{
		List<string> list = new List<string>();
		if (!Put(m, Default(typeof(MinimapMarkers)), "", list, all: false))
		{
			return null;
		}
		return string.Join(";", list);
	}

	private static bool Put(object o, object? def, string prefix, List<string> parts, bool all)
	{
		PropertyInfo[] properties = o.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public);
		foreach (PropertyInfo propertyInfo in properties)
		{
			if (Skip.Contains(propertyInfo.Name) || propertyInfo.GetIndexParameters().Length != 0 || !propertyInfo.CanRead)
			{
				continue;
			}
			object value = propertyInfo.GetValue(o);
			string text = prefix + propertyInfo.Name;
			Type t = Nullable.GetUnderlyingType(propertyInfo.PropertyType) ?? propertyInfo.PropertyType;
			if (IsRecord(t))
			{
				if (value != null && !Put(value, Default(t), text + ".", parts, all: true))
				{
					return false;
				}
			}
			else if (IsScalar(t) && (all || !object.Equals(value, (def == null) ? null : propertyInfo.GetValue(def))))
			{
				string text2 = Fmt(value);
				if (text2.Contains(';'))
				{
					return false;
				}
				parts.Add(text + "=" + text2);
			}
		}
		return true;
	}

	private static bool IsScalar(Type t)
	{
		if (!t.IsPrimitive && !(t == typeof(string)) && !(t == typeof(decimal)))
		{
			return t.IsEnum;
		}
		return true;
	}

	private static bool IsRecord(Type t)
	{
		if (t.IsClass && t != typeof(string))
		{
			return (object)t.GetMethod("<Clone>$") != null;
		}
		return false;
	}

	private static object? Default(Type t)
	{
		try
		{
			ConstructorInfo constructorInfo = (from c in t.GetConstructors()
				orderby c.GetParameters().Length
				select c).FirstOrDefault((ConstructorInfo c) => c.GetParameters().All((ParameterInfo x) => x.HasDefaultValue));
			return constructorInfo?.Invoke((from x in constructorInfo.GetParameters()
				select x.DefaultValue).ToArray());
		}
		catch
		{
			return null;
		}
	}

	private static string Fmt(object? v)
	{
		if (v != null)
		{
			if (!(v is bool))
			{
				if (!(v is double num))
				{
					if (!(v is float num2))
					{
						if (v is IFormattable formattable)
						{
							return formattable.ToString(null, CultureInfo.InvariantCulture);
						}
						return v.ToString() ?? "";
					}
					return num2.ToString("R", CultureInfo.InvariantCulture);
				}
				return num.ToString("R", CultureInfo.InvariantCulture);
			}
			return ((bool)v) ? "true" : "false";
		}
		return "null";
	}
}
