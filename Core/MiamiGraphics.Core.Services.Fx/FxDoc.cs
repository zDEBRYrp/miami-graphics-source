using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Services.KillFx;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxDoc
{
	public const int Version = 1;

	public const string HitsBottomVanilla = "#cc2626";

	public const string HitsTopVanilla = "#991414";

	private static readonly Regex LookIdRx = new Regex("^[A-Za-z0-9_-]{1,16}$", RegexOptions.CultureInvariant);

	private static readonly Regex WeaponRx = new Regex("^WEAPON_[A-Z0-9_]{1,48}$", RegexOptions.CultureInvariant);

	private static readonly Regex KillBlockHead = new Regex("^<modifier\\s+name=\"([^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex SignIdRx = new Regex("^ks_[0-9a-f]{16}$", RegexOptions.CultureInvariant);

	private static readonly Regex Hex6 = new Regex("^#?([0-9a-fA-F]{6})$", RegexOptions.CultureInvariant);

	private static readonly Regex Hex3 = new Regex("^#?([0-9a-fA-F])([0-9a-fA-F])([0-9a-fA-F])$", RegexOptions.CultureInvariant);

	public const string SlotPrefix = "mg_tracer_";

	public int V { get; set; } = 1;

	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public long UpdatedAt { get; set; }

	public FxTracersPart? Tracers { get; set; }

	public FxKillPart? Kill { get; set; }

	public FxBloodPart? Blood { get; set; }

	public FxScreenHitsPart? ScreenHits { get; set; }

	public FxKillSignPart? KillSign { get; set; }

	public FxFirePart? Fire { get; set; }

	public FxMuzzlePart? Muzzle { get; set; }

	public bool IsEmpty
	{
		get
		{
			if (Tracers == null && Kill == null && Blood == null && ScreenHits == null && KillSign == null && Fire == null)
			{
				return Muzzle == null;
			}
			return false;
		}
	}

	public List<string> Parts()
	{
		List<string> list = new List<string>();
		if (Tracers != null)
		{
			list.Add("tracers");
		}
		if (Kill != null)
		{
			list.Add("kill");
		}
		if (Blood != null)
		{
			list.Add("blood");
		}
		if (ScreenHits != null)
		{
			list.Add("screenHits");
		}
		if (KillSign != null)
		{
			list.Add("killSign");
		}
		if (Fire != null)
		{
			list.Add("fire");
		}
		if (Muzzle != null)
		{
			list.Add("muzzle");
		}
		return list;
	}

	public FxDoc Without(IEnumerable<string> parts)
	{
		FxDoc fxDoc = Parse(ToJson(this), lab: true);
		foreach (string part in parts)
		{
			switch (part)
			{
			case "tracers":
				fxDoc.Tracers = null;
				break;
			case "kill":
				fxDoc.Kill = null;
				break;
			case "blood":
				fxDoc.Blood = null;
				break;
			case "screenHits":
				fxDoc.ScreenHits = null;
				break;
			case "killSign":
				fxDoc.KillSign = null;
				break;
			case "fire":
				fxDoc.Fire = null;
				break;
			case "muzzle":
				fxDoc.Muzzle = null;
				break;
			}
		}
		return fxDoc;
	}

	public static FxDoc Parse(string? json, bool lab)
	{
		FxDoc fxDoc = new FxDoc();
		if (string.IsNullOrWhiteSpace(json))
		{
			return fxDoc;
		}
		JsonDocument jsonDocument;
		try
		{
			jsonDocument = JsonDocument.Parse(json, new JsonDocumentOptions
			{
				AllowTrailingCommas = true,
				CommentHandling = JsonCommentHandling.Skip
			});
		}
		catch
		{
			return fxDoc;
		}
		using (jsonDocument)
		{
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object)
			{
				return fxDoc;
			}
			fxDoc.Id = Str(rootElement, "id") ?? "";
			fxDoc.Name = Cut((Str(rootElement, "name") ?? "").Trim(), 60);
			FxDoc fxDoc2 = fxDoc;
			long updatedAt;
			if (rootElement.TryGetProperty("updatedAt", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var value2))
			{
				updatedAt = value2;
			}
			else
			{
				updatedAt = ((rootElement.TryGetProperty("updatedAt", out var value3) && value3.ValueKind == JsonValueKind.Number) ? ((long)value3.GetDouble()) : 0);
			}
			fxDoc2.UpdatedAt = updatedAt;
			JsonElement? jsonElement = Obj(rootElement, "tracers");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
				fxDoc.Tracers = ParseTracers(valueOrDefault, lab);
			}
			jsonElement = Obj(rootElement, "kill");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
				fxDoc.Kill = ParseKill(valueOrDefault2, lab);
			}
			jsonElement = Obj(rootElement, "blood");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault3 = jsonElement.GetValueOrDefault();
				fxDoc.Blood = ParseBlood(valueOrDefault3);
			}
			jsonElement = Obj(rootElement, "screenHits");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault4 = jsonElement.GetValueOrDefault();
				fxDoc.ScreenHits = ParseHits(valueOrDefault4);
			}
			jsonElement = Obj(rootElement, "killSign");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault5 = jsonElement.GetValueOrDefault();
				fxDoc.KillSign = ParseKillSign(valueOrDefault5);
			}
			jsonElement = Obj(rootElement, "fire");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault6 = jsonElement.GetValueOrDefault();
				fxDoc.Fire = ParseFire(valueOrDefault6);
			}
			jsonElement = Obj(rootElement, "muzzle");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault7 = jsonElement.GetValueOrDefault();
				fxDoc.Muzzle = FxMuzzleJson.Parse(valueOrDefault7);
			}
		}
		return fxDoc;
	}

	private static string[]? Stops(JsonElement g)
	{
		if (g.ValueKind != JsonValueKind.Array || g.GetArrayLength() != 3)
		{
			return null;
		}
		string[] array = (from x in g.EnumerateArray()
			select (x.ValueKind != JsonValueKind.String) ? null : NormColour(x.GetString())).ToArray();
		if (!array.All((string x) => x != null))
		{
			return null;
		}
		return array;
	}

	private static FxTracersPart ParseTracers(JsonElement t, bool lab)
	{
		FxTracersPart fxTracersPart = new FxTracersPart();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		JsonElement? jsonElement;
		if (t.TryGetProperty("looks", out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (fxTracersPart.Looks.Count >= 16)
				{
					break;
				}
				if (item.ValueKind != JsonValueKind.Object)
				{
					continue;
				}
				string text = Str(item, "id") ?? "";
				if (!LookIdRx.IsMatch(text) || text == "none" || !hashSet.Add(text))
				{
					continue;
				}
				FxLook fxLook = new FxLook();
				fxLook.Id = text;
				fxLook.Name = Cut((Str(item, "name") ?? "").Trim(), 32);
				FxLook fxLook2 = fxLook;
				bool flag;
				switch (Str(item, "base"))
				{
				case "mg":
				case "rail":
				case "jet":
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				fxLook2.Base = (flag ? Str(item, "base") : "thin");
				fxLook.Colour = NormColour(Str(item, "colour"));
				fxLook.Thickness = Grid(Num(item, "thickness") ?? 1.0, FxLimits.Thickness, 20.0);
				fxLook.Brightness = Grid(Num(item, "brightness") ?? 1.0, FxLimits.Brightness, 20.0);
				fxLook.Smoke = ParseSmoke(Obj(item, "smoke"));
				double? num = Num(item, "chance");
				double? chance;
				if (num.HasValue)
				{
					double valueOrDefault = num.GetValueOrDefault();
					chance = Grid(valueOrDefault, FxLimits.Chance, 20.0);
				}
				else
				{
					chance = null;
				}
				fxLook.Chance = chance;
				jsonElement = Obj(item, "ownHidden");
				object ownHidden;
				if (jsonElement.HasValue)
				{
					JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
					ownHidden = new FxOwnHidden
					{
						From = Grid(Num(valueOrDefault2, "from") ?? 3.5, FxLimits.OwnFrom, 2.0)
					};
				}
				else
				{
					ownHidden = null;
				}
				fxLook.OwnHidden = (FxOwnHidden?)ownHidden;
				FxLook fxLook3 = fxLook;
				JsonElement? jsonElement2 = Obj(item, "lab");
				double? num2 = Num(item, "length");
				double? num3;
				if (!num2.HasValue)
				{
					if (jsonElement2.HasValue)
					{
						JsonElement valueOrDefault3 = jsonElement2.GetValueOrDefault();
						num3 = Num(valueOrDefault3, "length");
					}
					else
					{
						num3 = null;
					}
				}
				else
				{
					num3 = num2;
				}
				num = num3;
				if (num.HasValue)
				{
					double valueOrDefault4 = num.GetValueOrDefault();
					double num4 = Grid(valueOrDefault4, FxLimits.Length, 20.0);
					if (Math.Abs(num4 - 1.0) > 1E-09)
					{
						fxLook3.Length = num4;
					}
				}
				bool flag2 = item.TryGetProperty("gradient", out var value2) && value2.ValueKind != JsonValueKind.Null;
				FxLook fxLook4 = fxLook3;
				string[]? gradient;
				if (flag2)
				{
					gradient = Stops(value2);
				}
				else
				{
					gradient = ((jsonElement2.HasValue && jsonElement2.GetValueOrDefault().TryGetProperty("gradient", out var value3)) ? Stops(value3) : null);
				}
				fxLook4.Gradient = gradient;
				num = Num(item, "alpha");
				if (num.HasValue)
				{
					double valueOrDefault5 = num.GetValueOrDefault();
					double num5 = Grid(valueOrDefault5, FxLimits.Alpha, 20.0);
					if (Math.Abs(num5 - 1.0) > 1E-09)
					{
						fxLook3.Alpha = num5;
					}
				}
				num = Num(item, "flicker");
				if (num.HasValue)
				{
					double valueOrDefault6 = num.GetValueOrDefault();
					fxLook3.Flicker = Grid(valueOrDefault6, FxLimits.Flicker, 20.0);
				}
				fxTracersPart.Looks.Add(fxLook3);
			}
		}
		jsonElement = Obj(t, "weapons");
		if (jsonElement.HasValue)
		{
			foreach (JsonProperty item2 in jsonElement.GetValueOrDefault().EnumerateObject())
			{
				string text2 = item2.Name.Trim().ToUpperInvariant();
				if (WeaponRx.IsMatch(text2) && item2.Value.ValueKind == JsonValueKind.String)
				{
					string text3 = item2.Value.GetString() ?? "";
					if (text3 == "none" || hashSet.Contains(text3))
					{
						fxTracersPart.Weapons[text2] = text3;
					}
				}
			}
		}
		string text4 = Str(t, "rest");
		fxTracersPart.Rest = ((text4 != null && (text4 == "none" || hashSet.Contains(text4))) ? text4 : null);
		return fxTracersPart;
	}

	private static FxSmoke ParseSmoke(JsonElement? s)
	{
		if (s.HasValue)
		{
			JsonElement valueOrDefault = s.GetValueOrDefault();
			string text = Str(valueOrDefault, "mode");
			if (text == "off")
			{
				return new FxSmoke
				{
					Mode = "off"
				};
			}
			if (text == "tint")
			{
				string text2 = NormColour(Str(valueOrDefault, "colour"));
				if (text2 != null)
				{
					return new FxSmoke
					{
						Mode = "tint",
						Colour = text2
					};
				}
			}
			return new FxSmoke();
		}
		return new FxSmoke();
	}

	private static FxKillPart? ParseKill(JsonElement k, bool lab)
	{
		string text = Str(k, "mode");
		bool flag;
		switch (text)
		{
		case "vanilla":
		case "none":
		case "custom":
		case "donor":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			return null;
		}
		FxKillPart fxKillPart = new FxKillPart
		{
			Mode = text
		};
		JsonElement? jsonElement;
		if (text == "donor")
		{
			jsonElement = Obj(k, "donor");
			object donor;
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
				donor = ParseDonor(valueOrDefault);
			}
			else
			{
				donor = null;
			}
			fxKillPart.Donor = (FxBloodDonor?)donor;
			jsonElement = Obj(k, "blocks");
			object blocks;
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
				blocks = ParseKillBlocks(valueOrDefault2);
			}
			else
			{
				blocks = null;
			}
			fxKillPart.Blocks = (SortedDictionary<string, string>?)blocks;
			if (fxKillPart.Donor == null || fxKillPart.Blocks == null)
			{
				return null;
			}
		}
		KillFxSpec killFxSpec = new KillFxSpec();
		jsonElement = Obj(k, "spec");
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault3 = jsonElement.GetValueOrDefault();
			string text2 = Str(valueOrDefault3, "look");
			string text3 = Str(valueOrDefault3, "lens");
			FxKillPart fxKillPart2 = fxKillPart;
			string look = ((text2 != null && KillFxLook.All.Contains(text2)) ? text2 : killFxSpec.Look);
			double r = Unit(Num(valueOrDefault3, "r") ?? killFxSpec.R);
			double g = Unit(Num(valueOrDefault3, "g") ?? killFxSpec.G);
			double b = Unit(Num(valueOrDefault3, "b") ?? killFxSpec.B);
			double reach = Unit(Num(valueOrDefault3, "reach") ?? killFxSpec.Reach);
			double strength = Unit(Num(valueOrDefault3, "strength") ?? killFxSpec.Strength);
			double desaturation = Unit(Num(valueOrDefault3, "desaturation") ?? killFxSpec.Desaturation);
			double vignette = Unit(Num(valueOrDefault3, "vignette") ?? killFxSpec.Vignette);
			switch (text3)
			{
			case "off":
			case "vanilla":
			case "strong":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			fxKillPart2.Spec = new KillFxSpec(look, r, g, b, reach, strength, desaturation, vignette, flag ? text3 : killFxSpec.Lens);
		}
		else
		{
			fxKillPart.Spec = Canon(killFxSpec);
		}
		if (lab)
		{
			jsonElement = Obj(k, "lab");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault4 = jsonElement.GetValueOrDefault();
				double? num = Num(valueOrDefault4, "durationMs");
				if (num.HasValue)
				{
					double valueOrDefault5 = num.GetValueOrDefault();
					fxKillPart.LabDurationMs = GridMs(valueOrDefault5, FxLimits.KillDuration);
				}
			}
		}
		if (text == "custom")
		{
			jsonElement = Obj(k, "fx");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault6 = jsonElement.GetValueOrDefault();
				fxKillPart.Fx = KillFxLinesComposer.Parse(valueOrDefault6);
			}
		}
		if (text != "donor")
		{
			double? num = Num(k, "durationMs");
			if (num.HasValue)
			{
				double valueOrDefault7 = num.GetValueOrDefault();
				fxKillPart.DurationMs = GridMs(valueOrDefault7, FxLimits.KillDurationOpen);
			}
		}
		return fxKillPart;
	}

	private static KillFxSpec Canon(KillFxSpec s)
	{
		return s with
		{
			R = Unit(s.R),
			G = Unit(s.G),
			B = Unit(s.B),
			Reach = Unit(s.Reach),
			Strength = Unit(s.Strength),
			Desaturation = Unit(s.Desaturation),
			Vignette = Unit(s.Vignette)
		};
	}

	private static FxBloodPart? ParseBlood(JsonElement b)
	{
		string text = Str(b, "mode");
		JsonElement? jsonElement = Obj(b, "tune");
		object obj;
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
			obj = ParseHitTune(valueOrDefault);
		}
		else
		{
			obj = null;
		}
		FxHitTune tune = (FxHitTune)obj;
		if (text == "vanilla")
		{
			return new FxBloodPart
			{
				Mode = "vanilla",
				Tune = tune
			};
		}
		if (!(text != "donor"))
		{
			jsonElement = Obj(b, "donor");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
				FxBloodDonor fxBloodDonor = ParseDonor(valueOrDefault2);
				if (fxBloodDonor != null)
				{
					return new FxBloodPart
					{
						Mode = "donor",
						Donor = fxBloodDonor,
						Tune = tune
					};
				}
				return null;
			}
		}
		return null;
	}

	private static FxHitTune ParseHitTune(JsonElement t)
	{
		FxHitTune fxHitTune = new FxHitTune();
		JsonElement? jsonElement = Obj(t, "body");
		FxHitLayer body;
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
			body = ParseHitLayer(valueOrDefault);
		}
		else
		{
			body = new FxHitLayer();
		}
		fxHitTune.Body = body;
		FxHitTune fxHitTune2 = fxHitTune;
		if (t.TryGetProperty("head", out var value))
		{
			if (value.ValueKind == JsonValueKind.Object)
			{
				fxHitTune2.HeadMode = "own";
				fxHitTune2.Head = ParseHitLayer(value);
			}
			else if (value.ValueKind == JsonValueKind.String && value.GetString() == "none")
			{
				fxHitTune2.HeadMode = "none";
			}
		}
		if (t.TryGetProperty("layers", out var value2) && value2.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value2.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.Object)
				{
					FxHitExtra x = ParseHitExtra(item);
					if (x != null && Enumerable.Count(fxHitTune2.Extras, (FxHitExtra e) => e.Zone == x.Zone) < 5)
					{
						fxHitTune2.Extras.Add(x);
					}
				}
			}
		}
		fxHitTune2.BodyForm = !t.TryGetProperty("bodyForm", out var value3) || value3.ValueKind != JsonValueKind.False;
		jsonElement = Obj(t, "armourLight");
		object armourLight;
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
			armourLight = ParseHitArmour(valueOrDefault2);
		}
		else
		{
			armourLight = null;
		}
		fxHitTune2.ArmourLight = (FxHitArmour?)armourLight;
		jsonElement = Obj(t, "armourHeavy");
		object armourHeavy;
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault3 = jsonElement.GetValueOrDefault();
			armourHeavy = ParseHitArmour(valueOrDefault3);
		}
		else
		{
			armourHeavy = null;
		}
		fxHitTune2.ArmourHeavy = (FxHitArmour?)armourHeavy;
		return fxHitTune2;
	}

	private static FxHitLayer ParseHitLayer(JsonElement l)
	{
		string text = Str(l, "place");
		FxHitLayer fxHitLayer = new FxHitLayer
		{
			Size = Grid(Num(l, "size") ?? 1.0, FxLimits.HitSize, 20.0),
			Count = Grid(Num(l, "count") ?? 1.0, FxLimits.HitCount, 20.0),
			Life = Grid(Num(l, "life") ?? 1.0, FxLimits.HitLife, 20.0),
			Spread = Grid(Num(l, "spread") ?? 1.0, FxLimits.HitSpread, 20.0),
			Lift = Grid(Num(l, "lift").GetValueOrDefault(), FxLimits.HitLift, 100.0),
			Colour = NormColour(Str(l, "colour")),
			Place = ((text != null && FxHitPlace.All.Contains(text)) ? text : "donor"),
			Opacity = Grid(Num(l, "opacity") ?? 1.0, FxLimits.HitOpacity, 20.0)
		};
		double? num = Num(l, "reach");
		double? reach;
		if (num.HasValue)
		{
			double valueOrDefault = num.GetValueOrDefault();
			reach = Grid(valueOrDefault, FxLimits.HitReach, 0.1);
		}
		else
		{
			reach = null;
		}
		fxHitLayer.Reach = reach;
		return fxHitLayer;
	}

	private static FxHitExtra? ParseHitExtra(JsonElement l)
	{
		string text = FxHitCatalog.Canon(Str(l, "effect"));
		if (text == null)
		{
			return null;
		}
		string text2 = Str(l, "zone");
		string text3 = Str(l, "side");
		string text4 = Str(l, "state");
		List<string> list = null;
		if (l.TryGetProperty("groups", out var g) && g.ValueKind == JsonValueKind.Array)
		{
			list = FxHitGroup.All.Where((string a) => g.EnumerateArray().Any((JsonElement v) => v.ValueKind == JsonValueKind.String && v.GetString() == a)).ToList();
			if (list.Count == 0 || list.Count == FxHitGroup.All.Count)
			{
				list = null;
			}
		}
		JsonElement? jsonElement = Obj(l, "layer");
		FxHitLayer fxHitLayer;
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
			fxHitLayer = ParseHitLayer(valueOrDefault);
		}
		else
		{
			fxHitLayer = new FxHitLayer();
		}
		FxHitLayer fxHitLayer2 = fxHitLayer;
		fxHitLayer2.Place = "donor";
		fxHitLayer2.Reach = null;
		FxHitExtra fxHitExtra = new FxHitExtra();
		fxHitExtra.Zone = ((text2 != null && FxHitZone.All.Contains(text2)) ? text2 : "body");
		fxHitExtra.Side = ((text3 != null && FxHitSide.All.Contains(text3)) ? text3 : "front");
		fxHitExtra.Effect = text;
		fxHitExtra.Layer = fxHitLayer2;
		fxHitExtra.Groups = list;
		FxHitExtra fxHitExtra2 = fxHitExtra;
		bool flag = ((text4 == "alive" || text4 == "dead") ? true : false);
		fxHitExtra2.State = (flag ? text4 : null);
		return fxHitExtra;
	}

	private static FxHitArmour? ParseHitArmour(JsonElement a)
	{
		string text = Str(a, "mode");
		if (text == null || !FxHitArmour.Modes.Contains(text) || text == "same")
		{
			return null;
		}
		if (text != "own")
		{
			return new FxHitArmour
			{
				Mode = text
			};
		}
		string text2 = FxHitCatalog.Canon(Str(a, "effect"));
		if (text2 == null)
		{
			return null;
		}
		JsonElement? jsonElement = Obj(a, "layer");
		FxHitLayer fxHitLayer;
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
			fxHitLayer = ParseHitLayer(valueOrDefault);
		}
		else
		{
			fxHitLayer = new FxHitLayer();
		}
		FxHitLayer fxHitLayer2 = fxHitLayer;
		fxHitLayer2.Place = "donor";
		fxHitLayer2.Reach = null;
		return new FxHitArmour
		{
			Mode = text,
			Effect = text2,
			Layer = fxHitLayer2
		};
	}

	private static FxBloodDonor? ParseDonor(JsonElement dn)
	{
		string text = (Str(dn, "reduxId") ?? "").Trim();
		if (text.Length == 0)
		{
			return null;
		}
		string text2 = Str(dn, "versionId");
		return new FxBloodDonor
		{
			ReduxId = text,
			VersionId = (string.IsNullOrWhiteSpace(text2) ? null : text2.Trim()),
			Name = Cut((Str(dn, "name") ?? "").Trim(), 60)
		};
	}

	private static SortedDictionary<string, string>? ParseKillBlocks(JsonElement bl)
	{
		SortedDictionary<string, string> sortedDictionary = new SortedDictionary<string, string>(StringComparer.Ordinal);
		foreach (JsonProperty item in bl.EnumerateObject())
		{
			string text = item.Name.Trim().ToLowerInvariant();
			if (!KillFxModifiers.IsKillModifier(text) || item.Value.ValueKind != JsonValueKind.String)
			{
				continue;
			}
			string text2 = item.Value.GetString() ?? "";
			if (text2.Length <= 65536)
			{
				Match match = KillBlockHead.Match(text2);
				if (match.Success && string.Equals(match.Groups[1].Value, text, StringComparison.OrdinalIgnoreCase))
				{
					sortedDictionary[text] = text2;
				}
			}
		}
		if (sortedDictionary.Count <= 0)
		{
			return null;
		}
		return sortedDictionary;
	}

	private static FxScreenHitsPart? ParseHits(JsonElement h)
	{
		string text = Str(h, "mode");
		bool flag;
		switch (text)
		{
		case "game":
		case "quiet":
		case "none":
		case "custom":
		case "donor":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			return null;
		}
		FxScreenHitsPart fxScreenHitsPart = new FxScreenHitsPart
		{
			Mode = text
		};
		JsonElement? jsonElement;
		if (text == "donor")
		{
			jsonElement = Obj(h, "donor");
			object donor;
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
				donor = ParseDonor(valueOrDefault);
			}
			else
			{
				donor = null;
			}
			fxScreenHitsPart.Donor = (FxBloodDonor?)donor;
			string text2 = Str(h, "texture");
			fxScreenHitsPart.Texture = (FxHitsTextureStore.IsId(text2) ? text2 : null);
			SortedDictionary<string, double> sortedDictionary = new SortedDictionary<string, double>(StringComparer.Ordinal);
			jsonElement = Obj(h, "keys");
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
				if (valueOrDefault2.ValueKind == JsonValueKind.Object)
				{
					foreach (JsonProperty item in valueOrDefault2.EnumerateObject())
					{
						if (FxHitsKeys.IsKey(item.Name) && item.Value.ValueKind == JsonValueKind.Number && item.Value.TryGetDouble(out var value) && double.IsFinite(value) && Math.Abs(value) <= 100000.0)
						{
							sortedDictionary[item.Name] = Math.Round(value, 4, MidpointRounding.AwayFromZero);
						}
					}
				}
			}
			fxScreenHitsPart.Keys = sortedDictionary;
			if (fxScreenHitsPart.Donor != null && fxScreenHitsPart.Texture != null && sortedDictionary.Count != 0)
			{
				return fxScreenHitsPart;
			}
			return null;
		}
		if (text != "custom")
		{
			return fxScreenHitsPart;
		}
		FxHitsCustom fxHitsCustom = new FxHitsCustom();
		jsonElement = Obj(h, "custom");
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault3 = jsonElement.GetValueOrDefault();
			fxHitsCustom.Bottom = NormColour(Str(valueOrDefault3, "bottom")) ?? "#cc2626";
			fxHitsCustom.Top = NormColour(Str(valueOrDefault3, "top")) ?? "#991414";
			fxHitsCustom.Opacity = Grid(Num(valueOrDefault3, "opacity") ?? 0.4, FxLimits.HitsOpacity, 20.0);
			fxHitsCustom.Size = Grid(Num(valueOrDefault3, "size") ?? 1.0, FxLimits.HitsSize, 20.0);
			fxHitsCustom.RampUpMs = GridMs(Num(valueOrDefault3, "rampUpMs") ?? 75.0, FxLimits.RampUp);
			fxHitsCustom.HoldMs = GridMs(Num(valueOrDefault3, "holdMs") ?? 400.0, FxLimits.Hold);
			fxHitsCustom.RampDownMs = GridMs(Num(valueOrDefault3, "rampDownMs") ?? 200.0, FxLimits.RampDown);
			fxHitsCustom.FirstPerson = ((Str(valueOrDefault3, "firstPerson") == "game") ? "game" : "same");
			fxHitsCustom.Spread = Grid(Num(valueOrDefault3, "spread") ?? 1.0, FxLimits.HitsSpread, 20.0);
			string text3 = Str(valueOrDefault3, "shape");
			string text4 = Str(valueOrDefault3, "texture");
			FxHitsCustom fxHitsCustom2 = fxHitsCustom;
			string shape;
			if (text3 == "own")
			{
				shape = (FxHitsTextureStore.IsId(text4) ? "own" : "game");
			}
			else
			{
				shape = (FxHitsMasks.Shapes.Contains(text3 ?? "") ? text3 : "game");
			}
			fxHitsCustom2.Shape = shape;
			fxHitsCustom.Texture = ((fxHitsCustom.Shape == "own") ? text4 : null);
			fxHitsCustom.Count = ((fxHitsCustom.Shape == "game") ? 4 : ((int)Grid(Num(valueOrDefault3, "count") ?? 4.0, FxLimits.HitsMarks, 1.0)));
		}
		fxScreenHitsPart.Custom = fxHitsCustom;
		return fxScreenHitsPart;
	}

	private static FxFirePart? ParseFire(JsonElement f)
	{
		FxFirePart fxFirePart = new FxFirePart();
		JsonElement? jsonElement = Obj(f, "targets");
		if (jsonElement.HasValue)
		{
			foreach (JsonProperty item in jsonElement.GetValueOrDefault().EnumerateObject())
			{
				if (fxFirePart.Targets.Count >= 16)
				{
					break;
				}
				if (FxFireTargets.IsTarget(item.Name) && item.Value.ValueKind == JsonValueKind.Object)
				{
					FxFireLook fxFireLook = ParseFireLook(item.Value);
					if (!fxFireLook.Neutral)
					{
						fxFirePart.Targets[item.Name] = fxFireLook;
					}
				}
			}
		}
		if (fxFirePart.Targets.Count <= 0)
		{
			return null;
		}
		return fxFirePart;
	}

	public static FxFireLook ParseFireLook(JsonElement l)
	{
		FxFireLook fxFireLook = new FxFireLook
		{
			Scale = Grid(Num(l, "scale") ?? 1.0, FxFireLimits.Scale, 20.0)
		};
		JsonElement? jsonElement = Obj(l, "layers");
		if (jsonElement.HasValue)
		{
			foreach (JsonProperty item in jsonElement.GetValueOrDefault().EnumerateObject())
			{
				if (FxFireLayers.IsLayer(item.Name) && item.Value.ValueKind == JsonValueKind.Object)
				{
					JsonElement value = item.Value;
					FxFireLayer fxFireLayer = new FxFireLayer
					{
						Colour = NormColour(Str(value, "colour")),
						Brightness = Grid(Num(value, "brightness") ?? 1.0, FxFireLimits.Brightness, 20.0),
						Size = Grid(Num(value, "size") ?? 1.0, FxFireLimits.SizeOf(item.Name), 20.0),
						Count = Grid(Num(value, "count") ?? 1.0, FxFireLimits.CountOf(item.Name), 20.0),
						Life = Grid(Num(value, "life") ?? 1.0, FxFireLimits.LifeOf(item.Name), 20.0)
					};
					if (!fxFireLayer.Neutral)
					{
						fxFireLook.Layers[item.Name] = fxFireLayer;
					}
				}
			}
		}
		jsonElement = Obj(l, "donor");
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
			fxFireLook.Donor = ParseDonor(valueOrDefault);
		}
		return fxFireLook;
	}

	public static FxKillSignPart? ParseKillSignNode(JsonElement k)
	{
		if (k.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		return ParseKillSign(k);
	}

	private static FxKillSignPart? ParseKillSign(JsonElement k)
	{
		string text = Str(k, "image");
		if (text == null || !SignIdRx.IsMatch(text))
		{
			return null;
		}
		string text2 = Str(k, "place");
		string text3 = Str(k, "anim");
		text3 = ((text3 != null && Array.IndexOf(FxKillSignMotion.Anims, text3) >= 0) ? text3 : "pop");
		FxSignMotion motion = null;
		JsonElement? mo;
		if (text3 == "custom")
		{
			mo = Obj(k, "motion");
			FxSignMotion fxSignMotion = new FxSignMotion();
			motion = new FxSignMotion
			{
				In = Pick("in", FxSignMotion.Ins, fxSignMotion.In),
				Out = Pick("out", FxSignMotion.Outs, fxSignMotion.Out),
				Loop = Pick("loop", FxSignMotion.Loops, fxSignMotion.Loop),
				Spin = Grid(N("spin", fxSignMotion.Spin) / 15.0, (Min: FxLimits.SignSpin.Min / 15.0, Max: FxLimits.SignSpin.Max / 15.0), 1.0) * 15.0,
				Amp = Grid(N("amp", fxSignMotion.Amp), FxLimits.SignAmp, 20.0),
				Tempo = Grid(N("tempo", fxSignMotion.Tempo), FxLimits.SignTempo, 4.0)
			};
		}
		FxSignStreak streak = null;
		JsonElement? jsonElement = Obj(k, "streak");
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
			streak = new FxSignStreak
			{
				WindowMs = (int)(Grid((Num(valueOrDefault, "windowMs") ?? 4000.0) / 100.0, (Min: FxLimits.SignStreakWindow.Min / 100.0, Max: FxLimits.SignStreakWindow.Max / 100.0), 1.0) * 100.0),
				Boost = Grid(Num(valueOrDefault, "boost") ?? 0.25, FxLimits.SignStreakBoost, 20.0)
			};
		}
		FxKillSignPart fxKillSignPart = new FxKillSignPart();
		fxKillSignPart.Image = text;
		FxKillSignPart fxKillSignPart2 = fxKillSignPart;
		bool flag;
		switch (text2)
		{
		case "above":
		case "center":
		case "top":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		fxKillSignPart2.Place = (flag ? text2 : "bottom");
		fxKillSignPart.Size = (int)Grid(Num(k, "size") ?? 160.0, FxLimits.SignSize, 0.25);
		fxKillSignPart.DurationMs = GridMs(Num(k, "durationMs") ?? 1500.0, FxLimits.SignDuration);
		fxKillSignPart.Anim = text3;
		fxKillSignPart.Motion = motion;
		fxKillSignPart.Opacity = Grid(Num(k, "opacity") ?? 1.0, FxLimits.SignOpacity, 20.0);
		double? num = Num(k, "x");
		int? x;
		if (num.HasValue)
		{
			double valueOrDefault2 = num.GetValueOrDefault();
			if (Num(k, "y").HasValue)
			{
				x = (int)Grid(valueOrDefault2, FxLimits.SignX, 1.0);
				goto IL_03d2;
			}
		}
		x = null;
		goto IL_03d2;
		IL_03d2:
		fxKillSignPart.X = x;
		num = Num(k, "y");
		int? y;
		if (num.HasValue)
		{
			double valueOrDefault3 = num.GetValueOrDefault();
			if (Num(k, "x").HasValue)
			{
				y = (int)Grid(valueOrDefault3, FxLimits.SignY, 1.0);
				goto IL_0435;
			}
		}
		y = null;
		goto IL_0435;
		IL_0435:
		fxKillSignPart.Y = y;
		fxKillSignPart.GameCross = k.TryGetProperty("gameCross", out var value) && value.ValueKind == JsonValueKind.True;
		fxKillSignPart.GifSpeed = (int)(Grid((Num(k, "gifSpeed") ?? 100.0) / 5.0, (Min: FxLimits.SignGifSpeed.Min / 5.0, Max: FxLimits.SignGifSpeed.Max / 5.0), 1.0) * 5.0);
		fxKillSignPart.Loop = !k.TryGetProperty("loop", out var value2) || value2.ValueKind != JsonValueKind.False;
		fxKillSignPart.Streak = streak;
		return fxKillSignPart;
		double N(string n, double def)
		{
			if (mo.HasValue)
			{
				JsonElement valueOrDefault4 = mo.GetValueOrDefault();
				double? num2 = Num(valueOrDefault4, n);
				if (num2.HasValue)
				{
					return num2.GetValueOrDefault();
				}
			}
			return def;
		}
		string Pick(string n, string[] all, string def)
		{
			if (mo.HasValue)
			{
				JsonElement valueOrDefault4 = mo.GetValueOrDefault();
				string text4 = Str(valueOrDefault4, n);
				if (text4 != null && Array.IndexOf(all, text4) >= 0)
				{
					return text4;
				}
			}
			return def;
		}
	}

	public static double Grid(double v, (double Min, double Max) range, double perUnit)
	{
		if (double.IsNaN(v) || double.IsInfinity(v))
		{
			(v, _) = range;
		}
		v = Math.Clamp(v, range.Min, range.Max);
		double value = Math.Floor(v * perUnit + 0.5) / perUnit;
		value = Math.Clamp(value, range.Min, range.Max);
		if (value != 0.0)
		{
			return value;
		}
		return 0.0;
	}

	public static int GridMs(double v, (double Min, double Max) range)
	{
		if (double.IsNaN(v) || double.IsInfinity(v))
		{
			(v, _) = range;
		}
		v = Math.Clamp(v, range.Min, range.Max);
		return (int)Math.Clamp(Math.Floor(v / 10.0 + 0.5) * 10.0, range.Min, range.Max);
	}

	public static double Unit(double v)
	{
		return Grid(v, (Min: 0.0, Max: 1.0), 10000.0);
	}

	public static string? NormColour(string? s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return null;
		}
		s = s.Trim();
		Match match = Hex6.Match(s);
		if (match.Success)
		{
			return "#" + match.Groups[1].Value.ToLowerInvariant();
		}
		match = Hex3.Match(s);
		if (match.Success)
		{
			string value = match.Groups[1].Value;
			string value2 = match.Groups[2].Value;
			string value3 = match.Groups[3].Value;
			return ("#" + value + value + value2 + value2 + value3 + value3).ToLowerInvariant();
		}
		return null;
	}

	public static (double R, double G, double B) Rgb(string colour)
	{
		int num = int.Parse((NormColour(colour) ?? "#ffffff").AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		return (R: (double)((num >> 16) & 0xFF) / 255.0, G: (double)((num >> 8) & 0xFF) / 255.0, B: (double)(num & 0xFF) / 255.0);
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

	public static string CanonicalJson(FxDoc d)
	{
		return FxJson.Write(Tree(d, withMeta: false));
	}

	public static string ToJson(FxDoc d)
	{
		return FxJson.Write(Tree(d, withMeta: true));
	}

	public static string Hash(FxDoc d)
	{
		return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(CanonicalJson(d)))).ToLowerInvariant().Substring(0, 16);
	}

	private static SortedDictionary<string, object?> O()
	{
		return new SortedDictionary<string, object>(StringComparer.Ordinal);
	}

	private static SortedDictionary<string, object?> Tree(FxDoc d, bool withMeta)
	{
		SortedDictionary<string, object> sortedDictionary = O();
		sortedDictionary["v"] = 1.0;
		if (withMeta)
		{
			sortedDictionary["id"] = d.Id;
			sortedDictionary["updatedAt"] = (double)d.UpdatedAt;
		}
		sortedDictionary["name"] = d.Name;
		sortedDictionary["tracers"] = ((d.Tracers == null) ? null : TracersTree(d.Tracers));
		sortedDictionary["kill"] = ((d.Kill == null) ? null : KillTree(d.Kill));
		sortedDictionary["blood"] = ((d.Blood == null) ? null : BloodTree(d.Blood));
		sortedDictionary["screenHits"] = ((d.ScreenHits == null) ? null : HitsTree(d.ScreenHits));
		if (d.KillSign != null)
		{
			sortedDictionary["killSign"] = KillSignTree(d.KillSign);
		}
		if (d.Fire != null)
		{
			sortedDictionary["fire"] = FireTree(d.Fire);
		}
		if (d.Muzzle != null)
		{
			sortedDictionary["muzzle"] = FxMuzzleJson.Tree(d.Muzzle);
		}
		return sortedDictionary;
	}

	private static SortedDictionary<string, object?> KillSignTree(FxKillSignPart k)
	{
		SortedDictionary<string, object> sortedDictionary = O();
		sortedDictionary["image"] = k.Image;
		sortedDictionary["place"] = k.Place;
		sortedDictionary["size"] = (double)k.Size;
		sortedDictionary["durationMs"] = (double)k.DurationMs;
		sortedDictionary["anim"] = k.Anim;
		sortedDictionary["opacity"] = k.Opacity;
		int? x = k.X;
		if (x.HasValue)
		{
			int valueOrDefault = x.GetValueOrDefault();
			x = k.Y;
			if (x.HasValue)
			{
				int valueOrDefault2 = x.GetValueOrDefault();
				sortedDictionary["x"] = (double)valueOrDefault;
				sortedDictionary["y"] = (double)valueOrDefault2;
			}
		}
		if (k.Anim == "custom")
		{
			FxSignMotion motion = k.Motion;
			if (motion != null)
			{
				SortedDictionary<string, object> sortedDictionary2 = O();
				sortedDictionary2["in"] = motion.In;
				sortedDictionary2["out"] = motion.Out;
				sortedDictionary2["loop"] = motion.Loop;
				sortedDictionary2["spin"] = motion.Spin;
				sortedDictionary2["amp"] = motion.Amp;
				sortedDictionary2["tempo"] = motion.Tempo;
				sortedDictionary["motion"] = sortedDictionary2;
			}
		}
		if (k.GameCross)
		{
			sortedDictionary["gameCross"] = true;
		}
		if (k.GifSpeed != 100)
		{
			sortedDictionary["gifSpeed"] = (double)k.GifSpeed;
		}
		if (!k.Loop)
		{
			sortedDictionary["loop"] = false;
		}
		FxSignStreak streak = k.Streak;
		if (streak != null)
		{
			SortedDictionary<string, object> sortedDictionary3 = O();
			sortedDictionary3["windowMs"] = (double)streak.WindowMs;
			sortedDictionary3["boost"] = streak.Boost;
			sortedDictionary["streak"] = sortedDictionary3;
		}
		return sortedDictionary;
	}

	private static SortedDictionary<string, object?> FireTree(FxFirePart f)
	{
		SortedDictionary<string, object> sortedDictionary = O();
		SortedDictionary<string, object> sortedDictionary2 = O();
		foreach (var (key, l) in f.Targets)
		{
			sortedDictionary2[key] = FireLookTree(l);
		}
		sortedDictionary["targets"] = sortedDictionary2;
		return sortedDictionary;
	}

	private static SortedDictionary<string, object?> FireLookTree(FxFireLook l)
	{
		SortedDictionary<string, object> sortedDictionary = O();
		sortedDictionary["scale"] = l.Scale;
		SortedDictionary<string, object> sortedDictionary2 = O();
		foreach (var (key, fxFireLayer2) in l.Layers)
		{
			SortedDictionary<string, object> sortedDictionary3 = O();
			sortedDictionary3["colour"] = fxFireLayer2.Colour;
			sortedDictionary3["brightness"] = fxFireLayer2.Brightness;
			sortedDictionary3["size"] = fxFireLayer2.Size;
			sortedDictionary3["count"] = fxFireLayer2.Count;
			sortedDictionary3["life"] = fxFireLayer2.Life;
			sortedDictionary2[key] = sortedDictionary3;
		}
		sortedDictionary["layers"] = sortedDictionary2;
		if (l.Donor != null)
		{
			sortedDictionary["donor"] = DonorTree(l.Donor);
		}
		return sortedDictionary;
	}

	public static string FireLookJson(FxFireLook l)
	{
		return FxJson.Write(FireLookTree(l));
	}

	public static string FireJson(FxFirePart? f)
	{
		if (f != null)
		{
			return FxJson.Write(FireTree(f));
		}
		return "";
	}

	public static string KillSignJson(FxKillSignPart k)
	{
		return FxJson.Write(KillSignTree(k));
	}

	private static object TracersTree(FxTracersPart t)
	{
		SortedDictionary<string, object> sortedDictionary = O();
		sortedDictionary["looks"] = ((IEnumerable<FxLook>)t.Looks).Select((Func<FxLook, object>)((FxLook l) =>
		{
			SortedDictionary<string, object> sortedDictionary3 = O();
			sortedDictionary3["id"] = l.Id;
			sortedDictionary3["name"] = l.Name;
			sortedDictionary3["base"] = l.Base;
			sortedDictionary3["colour"] = l.Colour;
			sortedDictionary3["thickness"] = l.Thickness;
			sortedDictionary3["brightness"] = l.Brightness;
			SortedDictionary<string, object> sortedDictionary4 = O();
			sortedDictionary4["mode"] = l.Smoke.Mode;
			if (l.Smoke.Mode == "tint")
			{
				sortedDictionary4["colour"] = l.Smoke.Colour;
			}
			sortedDictionary3["smoke"] = sortedDictionary4;
			sortedDictionary3["chance"] = l.Chance;
			sortedDictionary3["ownHidden"] = ((l.OwnHidden == null) ? null : new SortedDictionary<string, object>(StringComparer.Ordinal) { ["from"] = l.OwnHidden.From });
			double? length = l.Length;
			if (length.HasValue)
			{
				double valueOrDefault = length.GetValueOrDefault();
				sortedDictionary3["length"] = valueOrDefault;
			}
			string[] gradient = l.Gradient;
			if (gradient != null)
			{
				sortedDictionary3["gradient"] = gradient.Cast<object>().ToList();
			}
			length = l.Alpha;
			if (length.HasValue)
			{
				double valueOrDefault2 = length.GetValueOrDefault();
				sortedDictionary3["alpha"] = valueOrDefault2;
			}
			length = l.Flicker;
			if (length.HasValue)
			{
				double valueOrDefault3 = length.GetValueOrDefault();
				sortedDictionary3["flicker"] = valueOrDefault3;
			}
			return sortedDictionary3;
		})).ToList();
		SortedDictionary<string, object> sortedDictionary2 = O();
		foreach (var (key, value) in t.Weapons)
		{
			sortedDictionary2[key] = value;
		}
		sortedDictionary["weapons"] = sortedDictionary2;
		sortedDictionary["rest"] = t.Rest;
		return sortedDictionary;
	}

	private static object KillTree(FxKillPart k)
	{
		SortedDictionary<string, object> sortedDictionary = O();
		sortedDictionary["mode"] = k.Mode;
		SortedDictionary<string, object> sortedDictionary2 = O();
		sortedDictionary2["look"] = k.Spec.Look;
		sortedDictionary2["r"] = k.Spec.R;
		sortedDictionary2["g"] = k.Spec.G;
		sortedDictionary2["b"] = k.Spec.B;
		sortedDictionary2["reach"] = k.Spec.Reach;
		sortedDictionary2["strength"] = k.Spec.Strength;
		sortedDictionary2["desaturation"] = k.Spec.Desaturation;
		sortedDictionary2["vignette"] = k.Spec.Vignette;
		sortedDictionary2["lens"] = k.Spec.Lens;
		sortedDictionary["spec"] = sortedDictionary2;
		int? labDurationMs = k.LabDurationMs;
		if (labDurationMs.HasValue)
		{
			int valueOrDefault = labDurationMs.GetValueOrDefault();
			sortedDictionary["lab"] = new SortedDictionary<string, object>(StringComparer.Ordinal) { ["durationMs"] = (double)valueOrDefault };
		}
		labDurationMs = k.DurationMs;
		if (labDurationMs.HasValue)
		{
			int valueOrDefault2 = labDurationMs.GetValueOrDefault();
			sortedDictionary["durationMs"] = (double)valueOrDefault2;
		}
		KillFxLines fx = k.Fx;
		if (fx != null)
		{
			sortedDictionary["fx"] = KillFxLinesComposer.Tree(fx);
		}
		if (k.Mode == "donor")
		{
			FxBloodDonor donor = k.Donor;
			if (donor != null)
			{
				SortedDictionary<string, string> blocks = k.Blocks;
				if (blocks != null)
				{
					sortedDictionary["donor"] = DonorTree(donor);
					SortedDictionary<string, object> sortedDictionary3 = O();
					foreach (var (key, value) in blocks)
					{
						sortedDictionary3[key] = value;
					}
					sortedDictionary["blocks"] = sortedDictionary3;
				}
			}
		}
		return sortedDictionary;
	}

	private static SortedDictionary<string, object?> DonorTree(FxBloodDonor dn)
	{
		SortedDictionary<string, object?> sortedDictionary = O();
		sortedDictionary["reduxId"] = dn.ReduxId;
		sortedDictionary["versionId"] = dn.VersionId;
		sortedDictionary["name"] = dn.Name;
		return sortedDictionary;
	}

	private static object BloodTree(FxBloodPart b)
	{
		SortedDictionary<string, object> sortedDictionary = O();
		sortedDictionary["mode"] = b.Mode;
		FxBloodDonor donor = b.Donor;
		if (donor != null)
		{
			sortedDictionary["donor"] = DonorTree(donor);
		}
		FxHitTune tune = b.Tune;
		if (tune != null)
		{
			SortedDictionary<string, object> sortedDictionary2 = O();
			sortedDictionary2["body"] = HitLayerTree(tune.Body);
			SortedDictionary<string, object> sortedDictionary3 = sortedDictionary2;
			object value;
			if (tune.HeadMode == "own")
			{
				value = HitLayerTree(tune.Head ?? new FxHitLayer());
			}
			else
			{
				value = ((tune.HeadMode == "none") ? "none" : "same");
			}
			sortedDictionary3["head"] = value;
			if (tune.Extras.Count > 0)
			{
				sortedDictionary2["layers"] = tune.Extras.Select(HitExtraTree).ToList();
			}
			if (!tune.BodyForm)
			{
				sortedDictionary2["bodyForm"] = false;
			}
			FxHitArmour armourLight = tune.ArmourLight;
			if (armourLight != null)
			{
				sortedDictionary2["armourLight"] = HitArmourTree(armourLight);
			}
			FxHitArmour armourHeavy = tune.ArmourHeavy;
			if (armourHeavy != null)
			{
				sortedDictionary2["armourHeavy"] = HitArmourTree(armourHeavy);
			}
			sortedDictionary["tune"] = sortedDictionary2;
		}
		return sortedDictionary;
	}

	private static SortedDictionary<string, object?> HitLayerTree(FxHitLayer l)
	{
		SortedDictionary<string, object> sortedDictionary = O();
		sortedDictionary["size"] = l.Size;
		sortedDictionary["count"] = l.Count;
		sortedDictionary["life"] = l.Life;
		sortedDictionary["spread"] = l.Spread;
		sortedDictionary["lift"] = l.Lift;
		sortedDictionary["colour"] = l.Colour;
		sortedDictionary["place"] = l.Place;
		if (Math.Abs(l.Opacity - 1.0) > 1E-09)
		{
			sortedDictionary["opacity"] = l.Opacity;
		}
		double? reach = l.Reach;
		if (reach.HasValue)
		{
			double valueOrDefault = reach.GetValueOrDefault();
			sortedDictionary["reach"] = valueOrDefault;
		}
		return sortedDictionary;
	}

	private static SortedDictionary<string, object?> HitExtraTree(FxHitExtra x)
	{
		SortedDictionary<string, object> sortedDictionary = O();
		sortedDictionary["zone"] = x.Zone;
		sortedDictionary["side"] = x.Side;
		sortedDictionary["effect"] = x.Effect;
		sortedDictionary["layer"] = HitLayerTree(x.Layer);
		if (x.Groups != null)
		{
			sortedDictionary["groups"] = x.Groups.ToList();
		}
		if (x.State != null)
		{
			sortedDictionary["state"] = x.State;
		}
		return sortedDictionary;
	}

	private static SortedDictionary<string, object?> HitArmourTree(FxHitArmour a)
	{
		SortedDictionary<string, object> sortedDictionary = O();
		sortedDictionary["mode"] = a.Mode;
		if (a.Mode == "own")
		{
			sortedDictionary["effect"] = a.Effect;
			sortedDictionary["layer"] = HitLayerTree(a.Layer ?? new FxHitLayer());
		}
		return sortedDictionary;
	}

	public static string HitLayerJson(FxHitLayer l)
	{
		return FxJson.Write(HitLayerTree(l));
	}

	public static string HitExtraJson(FxHitExtra x)
	{
		return FxJson.Write(HitExtraTree(x));
	}

	public static string HitTuneJson(FxHitTune? t)
	{
		if (t == null)
		{
			return "";
		}
		return FxJson.Write(((SortedDictionary<string, object>)BloodTree(new FxDoc
		{
			Blood = new FxBloodPart
			{
				Tune = t
			}
		}.Blood))["tune"]);
	}

	private static object HitsTree(FxScreenHitsPart h)
	{
		SortedDictionary<string, object> sortedDictionary = O();
		sortedDictionary["mode"] = h.Mode;
		FxHitsCustom custom = h.Custom;
		if (custom != null)
		{
			SortedDictionary<string, object> sortedDictionary2 = O();
			sortedDictionary2["bottom"] = custom.Bottom;
			sortedDictionary2["top"] = custom.Top;
			sortedDictionary2["opacity"] = custom.Opacity;
			sortedDictionary2["size"] = custom.Size;
			sortedDictionary2["rampUpMs"] = (double)custom.RampUpMs;
			sortedDictionary2["holdMs"] = (double)custom.HoldMs;
			sortedDictionary2["rampDownMs"] = (double)custom.RampDownMs;
			sortedDictionary2["firstPerson"] = custom.FirstPerson;
			if (custom.Spread != 1.0)
			{
				sortedDictionary2["spread"] = custom.Spread;
			}
			if (custom.Shape != "game")
			{
				sortedDictionary2["shape"] = custom.Shape;
				sortedDictionary2["count"] = (double)custom.Count;
				if (custom.Shape == "own" && custom.Texture != null)
				{
					sortedDictionary2["texture"] = custom.Texture;
				}
			}
			sortedDictionary["custom"] = sortedDictionary2;
		}
		if (h.Mode == "donor")
		{
			FxBloodDonor donor = h.Donor;
			if (donor != null)
			{
				SortedDictionary<string, double> keys = h.Keys;
				if (keys != null && h.Texture != null)
				{
					sortedDictionary["donor"] = DonorTree(donor);
					SortedDictionary<string, object> sortedDictionary3 = O();
					foreach (var (key, num2) in keys)
					{
						sortedDictionary3[key] = num2;
					}
					sortedDictionary["keys"] = sortedDictionary3;
					sortedDictionary["texture"] = h.Texture;
				}
			}
		}
		return sortedDictionary;
	}

	public static string SlotName(int i)
	{
		return "mg_tracer_" + i.ToString("00", CultureInfo.InvariantCulture);
	}

	public static Dictionary<string, string> AssignSlots(FxDoc d)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		if (d.Tracers == null)
		{
			return dictionary;
		}
		HashSet<string> hashSet = new HashSet<string>(d.Tracers.Weapons.Values, StringComparer.Ordinal);
		if (d.Tracers.Rest != null)
		{
			hashSet.Add(d.Tracers.Rest);
		}
		int num = 0;
		foreach (FxLook look in d.Tracers.Looks)
		{
			if (hashSet.Contains(look.Id))
			{
				dictionary[look.Id] = SlotName(num++);
			}
		}
		return dictionary;
	}
}
