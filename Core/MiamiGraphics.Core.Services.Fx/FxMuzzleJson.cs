using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxMuzzleJson
{
	private static readonly Regex LookIdRx = new Regex("^[A-Za-z0-9_-]{1,16}$", RegexOptions.CultureInvariant);

	private static readonly Regex WeaponRx = new Regex("^WEAPON_[A-Z0-9_]{1,48}$", RegexOptions.CultureInvariant);

	private static readonly Regex ShapeRx = new Regex("^muz_[a-z0-9_]{1,40}$", RegexOptions.CultureInvariant);

	private static readonly Regex ShellRx = new Regex("^eject_[a-z0-9_]{1,40}$", RegexOptions.CultureInvariant);

	public static FxMuzzlePart? Parse(JsonElement m)
	{
		FxMuzzlePart fxMuzzlePart = new FxMuzzlePart();
		HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
		JsonElement? jsonElement;
		if (m.TryGetProperty("looks", out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (fxMuzzlePart.Looks.Count >= 6)
				{
					break;
				}
				if (item.ValueKind != JsonValueKind.Object)
				{
					continue;
				}
				string text = Str(item, "id") ?? "";
				if (LookIdRx.IsMatch(text) && !(text == "none") && ids.Add(text))
				{
					FxMuzzleLook fxMuzzleLook = new FxMuzzleLook();
					fxMuzzleLook.Id = text;
					fxMuzzleLook.Name = Cut((Str(item, "name") ?? "").Trim(), 32);
					fxMuzzleLook.Flash = ParseFlash(Obj(item, "flash"));
					FxMuzzleLook fxMuzzleLook2 = fxMuzzleLook;
					string text2 = Str(item, "alt");
					bool flag = ((text2 == "game" || text2 == "off") ? true : false);
					fxMuzzleLook2.Alt = (flag ? Str(item, "alt") : "look");
					fxMuzzleLook.Light = ParseLight(Obj(item, "light"));
					fxMuzzleLook.Smoke = ParseSmoke(Obj(item, "smoke"), fp: false);
					fxMuzzleLook.Shell = ParseShell(item);
					FxMuzzleLook fxMuzzleLook3 = fxMuzzleLook;
					jsonElement = Obj(item, "fp");
					if (jsonElement.HasValue)
					{
						JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
						fxMuzzleLook3.Fp = "own";
						fxMuzzleLook3.FpView = new FxMuzzleView
						{
							Flash = ParseFlash(Obj(valueOrDefault, "flash")),
							Smoke = ParseSmoke(Obj(valueOrDefault, "smoke"), fp: true),
							Shell = ParseShell(valueOrDefault)
						};
					}
					else
					{
						fxMuzzleLook3.Fp = ((Str(item, "fp") == "game") ? "game" : "same");
					}
					fxMuzzlePart.Looks.Add(fxMuzzleLook3);
				}
			}
		}
		jsonElement = Obj(m, "weapons");
		if (jsonElement.HasValue)
		{
			foreach (JsonProperty item2 in jsonElement.GetValueOrDefault().EnumerateObject())
			{
				string text3 = item2.Name.Trim().ToUpperInvariant();
				if (WeaponRx.IsMatch(text3))
				{
					string text4 = Target(item2.Value);
					if (text4 != null)
					{
						fxMuzzlePart.Weapons[text3] = text4;
					}
				}
			}
		}
		jsonElement = Obj(m, "groups");
		if (jsonElement.HasValue)
		{
			foreach (JsonProperty item3 in jsonElement.GetValueOrDefault().EnumerateObject())
			{
				if (FxMuzzleGroups.IsGroup(item3.Name))
				{
					string text5 = Target(item3.Value);
					if (text5 != null)
					{
						fxMuzzlePart.Groups[item3.Name] = text5;
					}
				}
			}
		}
		if (m.TryGetProperty("rest", out var value2))
		{
			fxMuzzlePart.Rest = Target(value2);
		}
		jsonElement = Obj(m, "suppressor");
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
			FxMuzzleFlash fxMuzzleFlash = ParseFlash(valueOrDefault2);
			if (fxMuzzleFlash != null && !(fxMuzzleFlash.Mode == "game"))
			{
				fxMuzzlePart.Suppressor = fxMuzzleFlash;
			}
		}
		if (fxMuzzlePart.Looks.Count != 0 || fxMuzzlePart.Weapons.Count != 0 || fxMuzzlePart.Groups.Count != 0 || fxMuzzlePart.Rest != null || fxMuzzlePart.Suppressor != null)
		{
			return fxMuzzlePart;
		}
		return null;
		string? Target(JsonElement v)
		{
			if (v.ValueKind == JsonValueKind.String)
			{
				string text6 = v.GetString();
				if (text6 != null && (text6 == "none" || ids.Contains(text6)))
				{
					return text6;
				}
			}
			return null;
		}
	}

	private static FxMuzzleFlash ParseFlash(JsonElement? e)
	{
		FxMuzzleFlash fxMuzzleFlash = new FxMuzzleFlash();
		if (e.HasValue)
		{
			JsonElement valueOrDefault = e.GetValueOrDefault();
			fxMuzzleFlash.Mode = Mode(Str(valueOrDefault, "mode"));
			string text = Str(valueOrDefault, "shape")?.Trim().ToLowerInvariant();
			fxMuzzleFlash.Shape = ((text != null && ShapeRx.IsMatch(text)) ? text : null);
			fxMuzzleFlash.Colour = FxDoc.NormColour(Str(valueOrDefault, "colour"));
			fxMuzzleFlash.Count = FxDoc.Grid(Num(valueOrDefault, "count") ?? 1.0, FxMuzzleLimits.Count, 20.0);
			fxMuzzleFlash.Speed = FxDoc.Grid(Num(valueOrDefault, "speed") ?? 1.0, FxMuzzleLimits.Speed, 20.0);
			fxMuzzleFlash.Size = FxDoc.Grid(Num(valueOrDefault, "size") ?? 1.0, FxMuzzleLimits.Size, 20.0);
			return fxMuzzleFlash;
		}
		return fxMuzzleFlash;
	}

	private static FxMuzzleSmoke ParseSmoke(JsonElement? e, bool fp)
	{
		FxMuzzleSmoke fxMuzzleSmoke = new FxMuzzleSmoke();
		if (e.HasValue)
		{
			JsonElement valueOrDefault = e.GetValueOrDefault();
			fxMuzzleSmoke.Mode = Mode(Str(valueOrDefault, "mode"));
			fxMuzzleSmoke.Colour = FxDoc.NormColour(Str(valueOrDefault, "colour"));
			fxMuzzleSmoke.Count = FxDoc.Grid(Num(valueOrDefault, "count") ?? 1.0, FxMuzzleLimits.Count, 20.0);
			fxMuzzleSmoke.Speed = FxDoc.Grid(Num(valueOrDefault, "speed") ?? 1.0, FxMuzzleLimits.Speed, 20.0);
			fxMuzzleSmoke.Inc = (fp ? 1.0 : FxDoc.Grid(Num(valueOrDefault, "inc") ?? 1.0, FxMuzzleLimits.Inc, 20.0));
			return fxMuzzleSmoke;
		}
		return fxMuzzleSmoke;
	}

	private static FxMuzzleLight ParseLight(JsonElement? e)
	{
		FxMuzzleLight fxMuzzleLight = new FxMuzzleLight();
		if (e.HasValue)
		{
			JsonElement valueOrDefault = e.GetValueOrDefault();
			fxMuzzleLight.Mode = Mode(Str(valueOrDefault, "mode"));
			fxMuzzleLight.Colour = FxDoc.NormColour(Str(valueOrDefault, "colour"));
			fxMuzzleLight.Intensity = FxDoc.Grid(Num(valueOrDefault, "intensity") ?? 1.0, FxMuzzleLimits.Intensity, 20.0);
			fxMuzzleLight.Range = FxDoc.Grid(Num(valueOrDefault, "range") ?? 1.0, FxMuzzleLimits.Range, 20.0);
			return fxMuzzleLight;
		}
		return fxMuzzleLight;
	}

	private static string? ParseShell(JsonElement o)
	{
		string text = Str(o, "shell")?.Trim().ToLowerInvariant();
		if (!(text == "none"))
		{
			if (text == null || !ShellRx.IsMatch(text))
			{
				return null;
			}
			return text;
		}
		return "none";
	}

	private static string Mode(string? s)
	{
		if ((!(s == "off") && !(s == "own")) || 1 == 0)
		{
			return "game";
		}
		return s;
	}

	private static SortedDictionary<string, object?> O()
	{
		return new SortedDictionary<string, object>(StringComparer.Ordinal);
	}

	public static SortedDictionary<string, object?> Tree(FxMuzzlePart m)
	{
		SortedDictionary<string, object> sortedDictionary = O();
		sortedDictionary["looks"] = ((IEnumerable<FxMuzzleLook>)m.Looks).Select((Func<FxMuzzleLook, object>)((FxMuzzleLook l) =>
		{
			SortedDictionary<string, object> sortedDictionary4 = O();
			sortedDictionary4["id"] = l.Id;
			sortedDictionary4["name"] = l.Name;
			sortedDictionary4["flash"] = FlashTree(l.Flash);
			sortedDictionary4["alt"] = l.Alt;
			sortedDictionary4["light"] = LightTree(l.Light);
			sortedDictionary4["smoke"] = SmokeTree(l.Smoke);
			sortedDictionary4["shell"] = l.Shell;
			if (l.Fp == "own")
			{
				FxMuzzleView fpView = l.FpView;
				if (fpView != null)
				{
					SortedDictionary<string, object> sortedDictionary5 = O();
					sortedDictionary5["flash"] = FlashTree(fpView.Flash);
					sortedDictionary5["smoke"] = SmokeTree(fpView.Smoke);
					sortedDictionary5["shell"] = fpView.Shell;
					sortedDictionary4["fp"] = sortedDictionary5;
					goto IL_0122;
				}
			}
			sortedDictionary4["fp"] = ((l.Fp == "game") ? "game" : "same");
			goto IL_0122;
			IL_0122:
			return sortedDictionary4;
		})).ToList();
		SortedDictionary<string, object> sortedDictionary2 = O();
		string value;
		string key;
		foreach (KeyValuePair<string, string> weapon in m.Weapons)
		{
			weapon.Deconstruct(out value, out key);
			string key2 = value;
			string value2 = key;
			sortedDictionary2[key2] = value2;
		}
		sortedDictionary["weapons"] = sortedDictionary2;
		SortedDictionary<string, object> sortedDictionary3 = O();
		foreach (KeyValuePair<string, string> group in m.Groups)
		{
			group.Deconstruct(out key, out value);
			string key3 = key;
			string value3 = value;
			sortedDictionary3[key3] = value3;
		}
		sortedDictionary["groups"] = sortedDictionary3;
		sortedDictionary["rest"] = m.Rest;
		if (m.Suppressor != null)
		{
			sortedDictionary["suppressor"] = FlashTree(m.Suppressor);
		}
		return sortedDictionary;
	}

	private static SortedDictionary<string, object?> FlashTree(FxMuzzleFlash f)
	{
		SortedDictionary<string, object?> sortedDictionary = O();
		sortedDictionary["mode"] = f.Mode;
		sortedDictionary["shape"] = f.Shape;
		sortedDictionary["colour"] = f.Colour;
		sortedDictionary["count"] = f.Count;
		sortedDictionary["speed"] = f.Speed;
		sortedDictionary["size"] = f.Size;
		return sortedDictionary;
	}

	private static SortedDictionary<string, object?> SmokeTree(FxMuzzleSmoke s)
	{
		SortedDictionary<string, object?> sortedDictionary = O();
		sortedDictionary["mode"] = s.Mode;
		sortedDictionary["colour"] = s.Colour;
		sortedDictionary["count"] = s.Count;
		sortedDictionary["speed"] = s.Speed;
		sortedDictionary["inc"] = s.Inc;
		return sortedDictionary;
	}

	private static SortedDictionary<string, object?> LightTree(FxMuzzleLight l)
	{
		SortedDictionary<string, object?> sortedDictionary = O();
		sortedDictionary["mode"] = l.Mode;
		sortedDictionary["colour"] = l.Colour;
		sortedDictionary["intensity"] = l.Intensity;
		sortedDictionary["range"] = l.Range;
		return sortedDictionary;
	}

	public static string Json(FxMuzzlePart? m)
	{
		if (m != null)
		{
			return FxJson.Write(Tree(m));
		}
		return "";
	}

	private static string Cut(string s, int max)
	{
		if (s.Length > max)
		{
			return s.Substring(0, max);
		}
		return s;
	}

	private static string? Str(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}

	private static double? Num(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return null;
		}
		return value.GetDouble();
	}

	private static JsonElement? Obj(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		return value;
	}
}
