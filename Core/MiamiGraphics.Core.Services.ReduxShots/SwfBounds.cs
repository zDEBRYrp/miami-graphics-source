using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace MiamiGraphics.Core.Services.ReduxShots;

public sealed class SwfBounds
{
	public readonly record struct Mtx(double A, double B, double C, double D, double Tx, double Ty)
	{
		public static readonly Mtx Id = new Mtx(1.0, 0.0, 0.0, 1.0, 0.0, 0.0);
	}

	private readonly Dictionary<string, XElement> _chars = new Dictionary<string, XElement>();

	private readonly Dictionary<string, double[]?> _memo = new Dictionary<string, double[]>();

	public SwfBounds(XElement root)
	{
		foreach (XElement item in root.Descendants("item"))
		{
			string text = ((string?)item.Attribute("type")) ?? "";
			string text2 = ((string?)item.Attribute("shapeId")) ?? ((string?)item.Attribute("spriteId")) ?? ((string?)item.Attribute("characterID")) ?? ((string?)item.Attribute("characterId"));
			bool flag = text.StartsWith("DefineShape", StringComparison.Ordinal);
			if (!flag)
			{
				bool flag2;
				switch (text)
				{
				case "DefineMorphShapeTag":
				case "DefineSpriteTag":
				case "DefineEditTextTag":
				case "DefineTextTag":
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = flag2;
			}
			if ((flag || text.StartsWith("DefineButton", StringComparison.Ordinal)) && text2 != null)
			{
				_chars.TryAdd(text2, item);
			}
		}
	}

	public static Mtx Matrix(XElement? el)
	{
		if (el == null)
		{
			return Mtx.Id;
		}
		double a = 1.0;
		double d = 1.0;
		double b = 0.0;
		double c = 0.0;
		if ((string?)el.Attribute("hasScale") == "true")
		{
			a = D(el, "scaleX");
			d = D(el, "scaleY");
		}
		if ((string?)el.Attribute("hasRotate") == "true")
		{
			b = D(el, "rotateSkew0");
			c = D(el, "rotateSkew1");
		}
		return new Mtx(a, b, c, d, D(el, "translateX"), D(el, "translateY"));
	}

	private static double D(XElement e, string n)
	{
		string text = (string?)e.Attribute(n);
		if (text == null)
		{
			return 0.0;
		}
		return double.Parse(text, CultureInfo.InvariantCulture);
	}

	private static double[] Rect(XElement el)
	{
		return new double[4]
		{
			D(el, "Xmin"),
			D(el, "Ymin"),
			D(el, "Xmax"),
			D(el, "Ymax")
		};
	}

	private static double[] Apply(Mtx m, double[] r)
	{
		double num = double.MaxValue;
		double num2 = double.MaxValue;
		double num3 = double.MinValue;
		double num4 = double.MinValue;
		(double, double)[] array = new (double, double)[4]
		{
			(r[0], r[1]),
			(r[2], r[1]),
			(r[0], r[3]),
			(r[2], r[3])
		};
		for (int i = 0; i < array.Length; i++)
		{
			(double, double) tuple = array[i];
			double item = tuple.Item1;
			double item2 = tuple.Item2;
			double val = m.A * item + m.C * item2 + m.Tx;
			double val2 = m.B * item + m.D * item2 + m.Ty;
			num = Math.Min(num, val);
			num2 = Math.Min(num2, val2);
			num3 = Math.Max(num3, val);
			num4 = Math.Max(num4, val2);
		}
		return new double[4] { num, num2, num3, num4 };
	}

	private static double[]? Union(double[]? a, double[]? b)
	{
		if (a != null)
		{
			if (b != null)
			{
				return new double[4]
				{
					Math.Min(a[0], b[0]),
					Math.Min(a[1], b[1]),
					Math.Max(a[2], b[2]),
					Math.Max(a[3], b[3])
				};
			}
			return a;
		}
		return b;
	}

	public double[]? Rect(string cid)
	{
		if (_memo.TryGetValue(cid, out double[] value))
		{
			return value;
		}
		_memo[cid] = null;
		double[] array = null;
		if (_chars.TryGetValue(cid, out XElement value2))
		{
			string text = ((string?)value2.Attribute("type")) ?? "";
			if (text.StartsWith("DefineShape", StringComparison.Ordinal))
			{
				array = Rect(value2.Element("shapeBounds"));
			}
			else
			{
				switch (text)
				{
				case "DefineMorphShapeTag":
					array = Union(Rect(value2.Element("startBounds")), Rect(value2.Element("endBounds")));
					break;
				case "DefineEditTextTag":
					array = Rect(value2.Element("bounds"));
					break;
				case "DefineTextTag":
					array = Apply(Matrix(value2.Element("textMatrix")), Rect(value2.Element("textBounds")));
					break;
				case "DefineSpriteTag":
					array = Sprite(value2);
					break;
				}
			}
		}
		_memo[cid] = array;
		return array;
	}

	public List<Dictionary<string, (string Cid, Mtx M)>> Frames(string spriteId)
	{
		List<Dictionary<string, (string, Mtx)>> list = new List<Dictionary<string, (string, Mtx)>>();
		Dictionary<string, (string, Mtx)> dictionary = new Dictionary<string, (string, Mtx)>();
		foreach (XElement item3 in _chars[spriteId].Element("subTags")?.Elements() ?? Enumerable.Empty<XElement>())
		{
			string text = ((string?)item3.Attribute("type")) ?? "";
			if (text.StartsWith("PlaceObject", StringComparison.Ordinal))
			{
				string text2 = ((string?)item3.Attribute("depth")) ?? "";
				string text3 = ((string?)item3.Attribute("characterId")) ?? ((string?)item3.Attribute("characterID"));
				XElement xElement = item3.Element("matrix");
				bool flag = dictionary.TryGetValue(text2, out var value);
				if (text3 != null && (string?)item3.Attribute("placeFlagHasCharacter") == "true")
				{
					Dictionary<string, (string, Mtx)> dictionary2 = dictionary;
					string key = text2;
					string item = text3;
					Mtx item2;
					if (xElement != null)
					{
						item2 = Matrix(xElement);
					}
					else
					{
						item2 = ((flag && (string?)item3.Attribute("placeFlagMove") == "true") ? value.Item2 : Mtx.Id);
					}
					dictionary2[key] = (item, item2);
				}
				else if (flag && xElement != null)
				{
					dictionary[text2] = (value.Item1, Matrix(xElement));
				}
			}
			else if (text.StartsWith("RemoveObject", StringComparison.Ordinal))
			{
				dictionary.Remove(((string?)item3.Attribute("depth")) ?? "");
			}
			else if (text == "ShowFrameTag")
			{
				list.Add(new Dictionary<string, (string, Mtx)>(dictionary));
			}
		}
		return list;
	}

	private double[] Sprite(XElement it)
	{
		double[] array = null;
		foreach (Dictionary<string, (string, Mtx)> item3 in Frames((string?)it.Attribute("spriteId")))
		{
			foreach (var value in item3.Values)
			{
				string item = value.Item1;
				Mtx item2 = value.Item2;
				double[] array2 = Rect(item);
				if (array2 != null)
				{
					array = Union(array, Apply(item2, array2));
				}
			}
		}
		return array ?? new double[4];
	}
}
