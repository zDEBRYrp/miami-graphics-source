using System;
using System.Collections.Generic;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxAmmoPart
{
	public static readonly (double Min, double Max) XRange = (Min: -400.0, Max: 400.0);

	public static readonly (double Min, double Max) YRange = (Min: -300.0, Max: 300.0);

	public static readonly (double Min, double Max) SizeRange = (Min: 0.5, Max: 2.0);

	public int X { get; set; } = 24;

	public int Y { get; set; } = 33;

	public double Size { get; set; } = 1.0;

	public string Show { get; set; } = "aim";

	public bool Total { get; set; } = true;

	public bool Icon { get; set; } = true;

	public string Colour { get; set; } = "#fafafa";

	public static FxAmmoPart? Parse(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return null;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			return Parse(jsonDocument.RootElement);
		}
		catch
		{
			return null;
		}
	}

	public static FxAmmoPart? Parse(JsonElement e)
	{
		if (e.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		FxAmmoPart fxAmmoPart = new FxAmmoPart();
		return new FxAmmoPart
		{
			X = (int)FxDoc.Grid(Num("x") ?? ((double)fxAmmoPart.X), XRange, 1.0),
			Y = (int)FxDoc.Grid(Num("y") ?? ((double)fxAmmoPart.Y), YRange, 1.0),
			Size = FxDoc.Grid(Num("size") ?? fxAmmoPart.Size, SizeRange, 20.0),
			Show = ((Str("show") == "shot") ? "shot" : "aim"),
			Total = (Bool("total") ?? fxAmmoPart.Total),
			Icon = (Bool("icon") ?? fxAmmoPart.Icon),
			Colour = (FxDoc.NormColour(Str("colour")) ?? fxAmmoPart.Colour)
		};
		bool? Bool(string n)
		{
			bool flag = e.TryGetProperty(n, out var value);
			if (flag)
			{
				JsonValueKind valueKind = value.ValueKind;
				bool flag2 = valueKind - 5 <= JsonValueKind.Object;
				flag = flag2;
			}
			if (!flag)
			{
				return null;
			}
			return value.GetBoolean();
		}
		double? Num(string n)
		{
			if (!e.TryGetProperty(n, out var value) || value.ValueKind != JsonValueKind.Number)
			{
				return null;
			}
			return value.GetDouble();
		}
		string? Str(string n)
		{
			if (!e.TryGetProperty(n, out var value) || value.ValueKind != JsonValueKind.String)
			{
				return null;
			}
			return value.GetString();
		}
	}

	public string Json()
	{
		return FxJson.Write(new SortedDictionary<string, object>(StringComparer.Ordinal)
		{
			["colour"] = Colour,
			["icon"] = Icon,
			["show"] = Show,
			["size"] = Size,
			["total"] = Total,
			["x"] = (double)X,
			["y"] = (double)Y
		});
	}
}
