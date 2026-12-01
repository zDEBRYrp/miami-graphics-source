using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Services.Fx;

namespace MiamiGraphics.Core.Services.Hud;

public sealed class HudKillMarkDesign
{
	public static readonly string[] Sources = new string[4] { "icon", "text", "image", "emoji" };

	public static readonly string[] Icons = new string[10] { "skull", "cross", "crosshair", "crown", "star", "heart", "flame", "bolt", "diamond", "target" };

	public static readonly string[] Places = new string[5] { "bottom", "above", "center", "top", "custom" };

	public static readonly string[] Anims = FxKillSignMotion.Anims;

	public const int MaxText = 12;

	public const int MaxEmoji = 32;

	private static readonly Regex Hex = new Regex("^#[0-9a-f]{6}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public string Source { get; set; } = "icon";

	public string Icon { get; set; } = "skull";

	public string Text { get; set; } = "KILL";

	public string Colour { get; set; } = "#ffffff";

	public string? Outline { get; set; } = "#000000";

	public string? Image { get; set; }

	public string Place { get; set; } = "above";

	public int X { get; set; }

	public int Y { get; set; } = -90;

	public int Size { get; set; } = 96;

	public int DurationMs { get; set; } = 1200;

	public string Anim { get; set; } = "pop";

	public double Opacity { get; set; } = 1.0;

	public string Emoji { get; set; } = "\ud83d\udc80";

	public FxSignMotion? Motion { get; set; }

	public bool GameCross { get; set; }

	public int GifSpeed { get; set; } = 100;

	public bool Loop { get; set; } = true;

	public FxSignStreak? Streak { get; set; }

	public static HudKillMarkDesign? Parse(string? json)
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

	public static HudKillMarkDesign Parse(JsonElement e)
	{
		HudKillMarkDesign hudKillMarkDesign = new HudKillMarkDesign();
		FxKillSignPart fxKillSignPart = null;
		try
		{
			if (JsonNode.Parse(e.GetRawText()) is JsonObject jsonObject)
			{
				jsonObject["image"] = "ks_0000000000000000";
				using JsonDocument jsonDocument = JsonDocument.Parse(jsonObject.ToJsonString());
				fxKillSignPart = FxDoc.ParseKillSignNode(jsonDocument.RootElement);
			}
		}
		catch (JsonException)
		{
		}
		string str = Str("emoji")?.Trim() ?? "";
		TextElementEnumerator textElementEnumerator = StringInfo.GetTextElementEnumerator(str);
		str = (textElementEnumerator.MoveNext() ? ((string)textElementEnumerator.Current) : "");
		if (str.Length > 32 || str.Any((char c) => c < ' '))
		{
			str = "";
		}
		string str2 = (Str("text") ?? hudKillMarkDesign.Text).Replace('\n', ' ').Replace('\r', ' ').Trim();
		List<string> list = new List<string>();
		TextElementEnumerator textElementEnumerator2 = StringInfo.GetTextElementEnumerator(str2);
		while (textElementEnumerator2.MoveNext() && list.Count < 12)
		{
			list.Add((string)textElementEnumerator2.Current);
		}
		str2 = string.Concat(list);
		bool flag = !e.TryGetProperty("outline", out var value) || value.ValueKind != JsonValueKind.Null;
		string text = Str("image");
		HudKillMarkDesign hudKillMarkDesign2 = new HudKillMarkDesign
		{
			Source = Pick("source", Sources, hudKillMarkDesign.Source),
			Icon = Pick("icon", Icons, hudKillMarkDesign.Icon),
			Text = ((str2.Length > 0) ? str2 : hudKillMarkDesign.Text)
		};
		string text2 = Str("colour");
		hudKillMarkDesign2.Colour = ((text2 != null && Hex.IsMatch(text2)) ? text2.ToLowerInvariant() : hudKillMarkDesign.Colour);
		object outline;
		if (flag)
		{
			string text3 = Str("outline");
			outline = ((text3 != null && Hex.IsMatch(text3)) ? text3.ToLowerInvariant() : hudKillMarkDesign.Outline);
		}
		else
		{
			outline = null;
		}
		hudKillMarkDesign2.Outline = (string?)outline;
		hudKillMarkDesign2.Image = (FxKillSignStore.IsId(text) ? text : null);
		hudKillMarkDesign2.Place = Pick("place", Places, hudKillMarkDesign.Place);
		hudKillMarkDesign2.X = Grid(Num("x"), hudKillMarkDesign.X, FxLimits.SignX, 1);
		hudKillMarkDesign2.Y = Grid(Num("y"), hudKillMarkDesign.Y, FxLimits.SignY, 1);
		hudKillMarkDesign2.Size = Grid(Num("size"), hudKillMarkDesign.Size, FxLimits.SignSize, 4);
		hudKillMarkDesign2.DurationMs = Grid(Num("durationMs"), hudKillMarkDesign.DurationMs, FxLimits.SignDuration, 10);
		hudKillMarkDesign2.Anim = Pick("anim", Anims, hudKillMarkDesign.Anim);
		hudKillMarkDesign2.Opacity = Math.Clamp(Math.Round((Num("opacity") ?? 1.0) * 20.0, MidpointRounding.AwayFromZero) / 20.0, FxLimits.SignOpacity.Min, FxLimits.SignOpacity.Max);
		hudKillMarkDesign2.Emoji = ((str.Length > 0) ? str : hudKillMarkDesign.Emoji);
		hudKillMarkDesign2.Motion = fxKillSignPart?.Motion;
		hudKillMarkDesign2.GameCross = fxKillSignPart?.GameCross ?? false;
		hudKillMarkDesign2.GifSpeed = fxKillSignPart?.GifSpeed ?? 100;
		hudKillMarkDesign2.Loop = fxKillSignPart?.Loop ?? true;
		hudKillMarkDesign2.Streak = fxKillSignPart?.Streak;
		return hudKillMarkDesign2;
		static int Grid(double? v, int fallback, (double Min, double Max) range, int step)
		{
			return (int)Math.Clamp(Math.Round(Math.Round((v ?? ((double)fallback)) / (double)step, MidpointRounding.AwayFromZero) * (double)step), range.Min, range.Max);
		}
		double? Num(string n)
		{
			if (!e.TryGetProperty(n, out var value2) || value2.ValueKind != JsonValueKind.Number || !value2.TryGetDouble(out var value3) || double.IsNaN(value3) || double.IsInfinity(value3))
			{
				return null;
			}
			return value3;
		}
		string Pick(string n, string[] allowed, string fallback)
		{
			string text4 = Str(n);
			if (text4 == null || Array.IndexOf(allowed, text4) < 0)
			{
				return fallback;
			}
			return text4;
		}
		string? Str(string n)
		{
			if (!e.TryGetProperty(n, out var value2) || value2.ValueKind != JsonValueKind.String)
			{
				return null;
			}
			return value2.GetString();
		}
	}

	public FxKillSignPart ToSignPart(string imageId)
	{
		return new FxKillSignPart
		{
			Image = imageId,
			Place = ((Place == "custom") ? "center" : Place),
			Size = Size,
			DurationMs = DurationMs,
			Anim = Anim,
			Motion = ((Anim == "custom") ? (Motion ?? new FxSignMotion()) : null),
			Opacity = Opacity,
			X = ((Place == "custom") ? new int?(X) : ((int?)null)),
			Y = ((Place == "custom") ? new int?(Y) : ((int?)null)),
			GameCross = GameCross,
			GifSpeed = GifSpeed,
			Loop = Loop,
			Streak = Streak
		};
	}

	public string Json()
	{
		SortedDictionary<string, object> sortedDictionary = new SortedDictionary<string, object>(StringComparer.Ordinal)
		{
			["anim"] = Anim,
			["colour"] = Colour,
			["durationMs"] = DurationMs,
			["icon"] = Icon,
			["image"] = Image,
			["opacity"] = Opacity,
			["outline"] = Outline,
			["place"] = Place,
			["size"] = Size,
			["source"] = Source,
			["text"] = Text,
			["x"] = X,
			["y"] = Y
		};
		if (Source == "emoji" || Emoji != new HudKillMarkDesign().Emoji)
		{
			sortedDictionary["emoji"] = Emoji;
		}
		JsonObject jsonObject = JsonNode.Parse(FxDoc.KillSignJson(ToSignPart("ks_0000000000000000"))).AsObject();
		string[] array = new string[5] { "motion", "gameCross", "gifSpeed", "loop", "streak" };
		foreach (string text in array)
		{
			JsonNode jsonNode = jsonObject[text];
			if (jsonNode != null)
			{
				sortedDictionary[text] = jsonNode.DeepClone();
			}
		}
		return JsonSerializer.Serialize(sortedDictionary);
	}

	public JsonObject ToSignNode(string imageId)
	{
		return JsonNode.Parse(FxDoc.KillSignJson(ToSignPart(imageId))).AsObject();
	}
}
