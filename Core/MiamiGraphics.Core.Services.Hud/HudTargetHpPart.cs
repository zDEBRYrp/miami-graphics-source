using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Hud;

public sealed class HudTargetHpPart
{
	public static readonly (int Min, int Max) WidthRange = (Min: 50, Max: 250);

	public static readonly (int Min, int Max) ThicknessRange = (Min: 50, Max: 400);

	public static readonly (int Min, int Max) RaiseRange = (Min: -20, Max: 40);

	public static readonly (int Min, int Max) OpacityRange = (Min: 0, Max: 100);

	public const string StockHealth = "#ffffff";

	public const string StockArmour = "#2f5c73";

	public const string StockBack = "#000000";

	private static readonly Regex Hex = new Regex("^#[0-9a-f]{6}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public string Health { get; set; } = "#ffffff";

	public string Armour { get; set; } = "#2f5c73";

	public string Trough { get; set; } = "#ffffff";

	public string Back { get; set; } = "#000000";

	public int BackOpacity { get; set; } = 100;

	public int Width { get; set; } = 100;

	public int Thickness { get; set; } = 100;

	public int Raise { get; set; }

	public bool IsStock => Json() == new HudTargetHpPart().Json();

	public static HudTargetHpPart? Parse(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return null;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			return (jsonDocument.RootElement.ValueKind == JsonValueKind.Object) ? Parse(jsonDocument.RootElement) : null;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	public static HudTargetHpPart Parse(JsonElement e)
	{
		string text = Col("health", "#ffffff");
		return new HudTargetHpPart
		{
			Health = text,
			Armour = Col("armour", "#2f5c73"),
			Trough = Col("trough", text),
			Back = Col("back", "#000000"),
			BackOpacity = Num("backOpacity", 100, OpacityRange, 5),
			Width = Num("width", 100, WidthRange, 5),
			Thickness = Num("thickness", 100, ThicknessRange, 10),
			Raise = Num("raise", 0, RaiseRange, 1)
		};
		string Col(string name, string fallback)
		{
			if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String || !Hex.IsMatch(value.GetString()))
			{
				return fallback;
			}
			return value.GetString().ToLowerInvariant();
		}
		int Num(string name, int fallback, (int Min, int Max) range, int step)
		{
			if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var value2) || double.IsNaN(value2) || double.IsInfinity(value2))
			{
				return fallback;
			}
			return Math.Clamp((int)Math.Round(Math.Round(value2 / (double)step, MidpointRounding.AwayFromZero) * (double)step), range.Min, range.Max);
		}
	}

	public string Json()
	{
		return JsonSerializer.Serialize(new SortedDictionary<string, object>(StringComparer.Ordinal)
		{
			["armour"] = Armour,
			["back"] = Back,
			["backOpacity"] = BackOpacity,
			["health"] = Health,
			["raise"] = Raise,
			["thickness"] = Thickness,
			["trough"] = Trough,
			["width"] = Width
		});
	}
}
