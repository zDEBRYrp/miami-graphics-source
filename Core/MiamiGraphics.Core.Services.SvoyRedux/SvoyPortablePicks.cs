using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.SvoyRedux;

public static class SvoyPortablePicks
{
	public enum Reason
	{
		None,
		OwnFile,
		Local,
		Unpublished,
		TooBig,
		Unknown
	}

	private abstract record Spec;

	private sealed record Prim(string Kind) : Spec;

	private sealed record OneOf(string[] Values) : Spec;

	private sealed record Opt(Spec Inner) : Spec;

	private sealed record Arr(Spec Item, int Max) : Spec;

	private sealed record Seq(Spec[] Items) : Spec;

	private sealed class Walk
	{
		public int Nodes;

		public HashSet<string>? Allowed;
	}

	public const int MaxPicks = 128;

	public const int JsonStrMax = 240000;

	private const int IdMax = 128;

	private const int NameMax = 200;

	private const int TitleMax = 160;

	private const int StrMax = 70000;

	private const int DepthMax = 32;

	private const int NodesMax = 100000;

	private const int PropsMax = 2048;

	private const int ItemsMax = 8192;

	private const int B64Min = 2048;

	private const int FigureMaxChars = 160000;

	private const int FigureMaxSide = 1024;

	private const int CountsMax = 8;

	private const double NumMax = 10000000.0;

	private static readonly JsonDocumentOptions InnerOptions = new JsonDocumentOptions
	{
		MaxDepth = 1048576
	};

	private static readonly Regex FileRef = new Regex("[\\\\/][^\\\\/]*\\.(png|jpe?g|webp|gif|bmp|dds|ytd|ydd|ydr|yft|rpf|wav|mp3|ogg|ttf|otf|ttc|gfx|glb|gltf|fbx|obj|zip|mesh)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex B64 = new Regex("^[A-Za-z0-9+/=_-]+$", RegexOptions.CultureInvariant);

	private static readonly Regex UrlRx = new Regex("^[a-z][a-z0-9+.-]{0,15}://", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex UuidRx = new Regex("^[A-Za-z0-9_-]{1,64}$", RegexOptions.CultureInvariant);

	private static readonly Regex ColorRx = new Regex("^#?[0-9A-Fa-f]{6}(?:[0-9A-Fa-f]{2})?$", RegexOptions.CultureInvariant);

	private static readonly Regex KeyRx = new Regex("^[A-Za-z0-9_:.#@-]{1,128}$", RegexOptions.CultureInvariant);

	private static readonly Regex PartRx = new Regex("^[a-z0-9_]{1,32}$", RegexOptions.CultureInvariant);

	private static readonly Regex FigureIdRx = new Regex("^[a-z0-9_-]{1,32}$", RegexOptions.CultureInvariant);

	private static readonly Regex PngDataUrl = new Regex("^data:image/png;base64,[A-Za-z0-9+/=]+$", RegexOptions.CultureInvariant);

	private static readonly Regex OwnFont = new Regex("^own:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly HashSet<string> OurHosts = new HashSet<string>(StringComparer.Ordinal) { "miamigraphicsstorage.uk", "miamigraphicsrusweb.s3.regru.cloud", "pub-f3641b214c164277964c1e92c826b19b.r2.dev" };

	private static readonly Spec Id = new Prim("id");

	private static readonly Spec Name = new Prim("name");

	private static readonly Spec Bool = new Prim("bool");

	private static readonly Spec Num = new Prim("num");

	private static readonly Spec Color = new Prim("color");

	private static readonly Spec Uuid = new Prim("uuid");

	private static readonly Spec Json = new Prim("json");

	private static readonly Spec JsonStr = new Prim("jsonStr");

	private static readonly string[] TweakIds = new string[17]
	{
		"gates", "blizzard", "snow", "wheelsmoke", "thunder", "ambience", "collisions", "alwaysday", "alwaysnight", "water",
		"norain", "nopuddles", "puddles", "rainsky", "explshake", "noblood", "nomods"
	};

	private static readonly string[] TweakLevels = new string[6] { "quiet", "quieter", "off", "light", "clear", "crystal" };

	private static readonly string[] Servers = new string[2] { "gta5rp", "majestic" };

	private static readonly string[] CaptVariants = new string[3] { "both", "capt", "arena" };

	private static readonly Spec[] MapPrepare = new Spec[7]
	{
		Id,
		Bool,
		Bool,
		Bool,
		Bool,
		O(Id),
		O(Id)
	};

	private static readonly Spec[] MapInstall = new Spec[10]
	{
		Json,
		O(Name),
		O(Name),
		A(Json, 64),
		Json,
		O(Bool),
		O(Id),
		O(Json),
		O(A(Id, 64)),
		O(Json)
	};

	private static readonly Dictionary<string, Spec[]> Portable = new Dictionary<string, Spec[]>(StringComparer.Ordinal)
	{
		["timecycleInstall"] = new Spec[3]
		{
			Id,
			O(Name),
			O(Id)
		},
		["timecycleStudioApply"] = new Spec[2]
		{
			JsonStr,
			O(Name)
		},
		["fxInstall"] = new Spec[6]
		{
			En("tracers", "bloodfx"),
			Id,
			O(Name),
			O(Id),
			O(Bool),
			O(Bool)
		},
		["fxMixInstall"] = new Spec[1] { A(Json, 64) },
		["fxWorkshopApply"] = new Spec[1] { JsonStr },
		["armorLibraryInstall"] = new Spec[4]
		{
			Id,
			O(Bool),
			O(Bool),
			O(Bool)
		},
		["armorInstallStandalone"] = new Spec[4]
		{
			Id,
			O(Id),
			O(Bool),
			O(Bool)
		},
		["armorCommunityInstall"] = new Spec[2]
		{
			Id,
			O(Bool)
		},
		["reduxApplyMinimap"] = new Spec[3]
		{
			En("redux", "library"),
			Id,
			O(Name)
		},
		["minimapApplyTweaks"] = new Spec[1] { Json },
		["minimapLayoutApply"] = new Spec[5]
		{
			Id,
			Id,
			Bool,
			O(Num),
			O(Num)
		},
		["minimapLayoutApplyCustom"] = new Spec[6]
		{
			Id,
			Num,
			Num,
			Bool,
			O(Num),
			O(Num)
		},
		["minimapSetRangeRings"] = new Spec[1] { A(Num, 32) },
		["minimapMarkersToolApply"] = new Spec[1] { O(Json) },
		["reduxApplyReticle"] = new Spec[3]
		{
			En("redux", "library"),
			Id,
			O(Name)
		},
		["reticleApplyCustom"] = new Spec[1] { Json },
		["reticleAmmoApply"] = new Spec[1] { O(Json) },
		["gameFontsInstall"] = new Spec[1] { Json },
		["bigMapInstall"] = new Spec[1] { Id },
		["@bigmap"] = new Spec[2] { Id, Num },
		["mapCreatorInstall"] = MapInstall,
		["@mapcreator"] = new Spec[3]
		{
			O(new Seq(MapPrepare)),
			new Seq(MapInstall),
			O(Num)
		},
		["pauseMapZoomApply"] = new Spec[1] { Num },
		["mappingInstallRedux"] = new Spec[5]
		{
			Id,
			Id,
			O(Id),
			Id,
			O(Name)
		},
		["mappingInstallVanilla"] = new Spec[1] { Id },
		["mappingWorkInstall"] = new Spec[2]
		{
			Uuid,
			O(Id)
		},
		["arenaInstall"] = new Spec[3]
		{
			Id,
			O(Name),
			O(Id)
		},
		["flagsInstall"] = new Spec[1] { Json },
		["captZonesEditorApply"] = new Spec[2]
		{
			O(Json),
			O(En(CaptVariants))
		},
		["prostrelSetLook"] = new Spec[1] { O(Json) },
		["climbsApply"] = new Spec[1] { Json },
		["vegetationApply"] = new Spec[1] { JsonStr },
		["customRoadsInstall"] = new Spec[3]
		{
			JsonStr,
			O(Name),
			O(Id)
		},
		["optReduxInstall"] = new Spec[3]
		{
			Id,
			Id,
			O(Name)
		},
		["improvementInstall"] = new Spec[1] { Id },
		["otherSetTweak"] = new Spec[3]
		{
			En(TweakIds),
			Bool,
			O(En(TweakLevels))
		},
		["otherSetZalazy"] = new Spec[2]
		{
			Bool,
			En(Servers)
		},
		["otherSetZapretki"] = new Spec[2]
		{
			Bool,
			En(Servers)
		},
		["otherSetFastJoin"] = new Spec[1] { Bool },
		["otherSetGreenZone"] = new Spec[4]
		{
			Bool,
			O(Color),
			O(Num),
			O(Num)
		},
		["otherSetMcl"] = new Spec[2]
		{
			Bool,
			O(En("lines", "mono"))
		},
		["otherSetGpsRoutes"] = new Spec[1] { Bool },
		["otherSetCaptZones"] = new Spec[2]
		{
			Bool,
			O(En(CaptVariants))
		},
		["otherSetMatkaZones"] = new Spec[4]
		{
			Bool,
			O(Color),
			O(Num),
			O(Num)
		},
		["otherSetCarLogos"] = new Spec[1] { Bool },
		["otherSetNoDirt"] = new Spec[1] { Bool },
		["otherSetProstrel"] = new Spec[1] { Bool },
		["otherSetRukzak"] = new Spec[1] { Bool },
		["otherApplyBackpack"] = new Spec[1] { En("remove", "vanilla") },
		["otherSetSmoke"] = new Spec[1] { Bool },
		["otherSetTracerOwn"] = new Spec[1] { O(En("all", "others")) },
		["otherSetNoTracer"] = new Spec[3]
		{
			Bool,
			O(A(En("normal", "vehicle", "mk2ammo"), 8)),
			O(Bool)
		},
		["otherSetMiamiOpt"] = new Spec[3]
		{
			Bool,
			Bool,
			O(Bool)
		},
		["otherRemoveForeignOverlay"] = new Spec[2]
		{
			En("zalazy", "greenzone", "backpack", "prostrel", "mcl", "zapretki"),
			O(Bool)
		},
		["otherRemoveForeignGpsRoutes"] = Array.Empty<Spec>(),
		["otherRemoveForeignCaptZones"] = new Spec[1] { O(Bool) },
		["otherRemoveForeignTweak"] = new Spec[1] { En(TweakIds) },
		["soundPackInstall"] = new Spec[3]
		{
			Id,
			O(Name),
			O(A(Json, 512))
		},
		["gunSoundPackInstall"] = new Spec[1] { Id },
		["gunSoundApply"] = new Spec[2]
		{
			Json,
			O(Json)
		},
		["ambientMixApply"] = new Spec[1] { Json },
		["@guns"] = new Spec[1] { Json },
		["@settings"] = new Spec[1] { Json }
	};

	private static readonly Dictionary<string, Reason> NotPortable = new Dictionary<string, Reason>(StringComparer.Ordinal)
	{
		["armorWorkInstall"] = Reason.OwnFile,
		["armorTypeInstall"] = Reason.OwnFile,
		["minimapInstallFont"] = Reason.OwnFile,
		["arenaApply"] = Reason.OwnFile,
		["billboardsApply"] = Reason.OwnFile,
		["hitSoundsApply"] = Reason.OwnFile,
		["ambientWorkApply"] = Reason.OwnFile,
		["ambientReplaceApply"] = Reason.Local
	};

	private static Spec O(Spec s)
	{
		return new Opt(s);
	}

	private static Spec En(params string[] v)
	{
		return new OneOf(v);
	}

	private static Spec A(Spec s, int max)
	{
		return new Arr(s, max);
	}

	public static bool IsPortable(string method)
	{
		return Portable.ContainsKey(method);
	}

	private static string TrimStartJs(string s)
	{
		int i;
		for (i = 0; i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == '\ufeff'); i++)
		{
		}
		if (i != 0)
		{
			int num = i;
			return s.Substring(num, s.Length - num);
		}
		return s;
	}

	private static string TrimJs(string s)
	{
		string text = TrimStartJs(s);
		int num = text.Length;
		while (num > 0 && (char.IsWhiteSpace(text[num - 1]) || text[num - 1] == '\ufeff'))
		{
			num--;
		}
		if (num != text.Length)
		{
			return text.Substring(0, num);
		}
		return text;
	}

	public static bool LooksLikeFsPath(string s)
	{
		string text = TrimStartJs(s);
		if (text.Length >= 2 && (text[0] == '\\' || text[0] == '/') && (text[1] == '\\' || text[1] == '/'))
		{
			return true;
		}
		if (text.StartsWith("\\??\\", StringComparison.Ordinal) || text.StartsWith("/??/", StringComparison.Ordinal))
		{
			return true;
		}
		if (text.Length >= 3 && char.IsAsciiLetter(text[0]) && text[1] == ':' && (text[2] == '\\' || text[2] == '/'))
		{
			return true;
		}
		return text.StartsWith("file:", StringComparison.OrdinalIgnoreCase);
	}

	private static bool HasControl(string s, bool allowBreaks)
	{
		foreach (char c in s)
		{
			bool flag = char.IsControl(c);
			if (flag)
			{
				bool flag2 = allowBreaks;
				if (flag2)
				{
					bool flag3;
					switch (c)
					{
					case '\t':
					case '\n':
					case '\r':
						flag3 = true;
						break;
					default:
						flag3 = false;
						break;
					}
					flag2 = flag3;
				}
				flag = !flag2;
			}
			if (flag)
			{
				return true;
			}
		}
		return false;
	}

	private static bool StartsData(string s)
	{
		return TrimStartJs(s).StartsWith("data:", StringComparison.OrdinalIgnoreCase);
	}

	public static bool IsOurUrl(string s)
	{
		if (s.Length > 2048 || HasControl(s, allowBreaks: false) || s.Any(char.IsWhiteSpace) || s.Contains('\\'))
		{
			return false;
		}
		if (!Uri.TryCreate(s, UriKind.Absolute, out Uri result) || result.Scheme != Uri.UriSchemeHttps || result.UserInfo.Length > 0 || !result.IsDefaultPort)
		{
			return false;
		}
		string text = result.IdnHost.ToLowerInvariant();
		if (!OurHosts.Contains(text))
		{
			return text.EndsWith(".miamigraphicsstorage.uk", StringComparison.Ordinal);
		}
		return true;
	}

	private static Reason PlainString(string s, HashSet<string>? allowed)
	{
		if (allowed != null && allowed.Contains(s))
		{
			return Reason.None;
		}
		if (HasControl(s, allowBreaks: true))
		{
			return Reason.Unknown;
		}
		if (LooksLikeFsPath(s))
		{
			return Reason.OwnFile;
		}
		string text = TrimStartJs(s);
		if (text.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
		{
			return Reason.OwnFile;
		}
		if (UrlRx.IsMatch(text))
		{
			if (!IsOurUrl(text))
			{
				return Reason.Unknown;
			}
			return Reason.None;
		}
		if (FileRef.IsMatch(s))
		{
			return Reason.OwnFile;
		}
		if (s.Length >= 2048 && B64.IsMatch(s))
		{
			return Reason.OwnFile;
		}
		if (s.Length <= 70000)
		{
			return Reason.None;
		}
		return Reason.TooBig;
	}

	private static JsonDocument? InnerJson(string s)
	{
		string text = TrimStartJs(s);
		if (text.Length < 2 || (text[0] != '{' && text[0] != '['))
		{
			return null;
		}
		try
		{
			JsonDocument jsonDocument = JsonDocument.Parse(s, InnerOptions);
			JsonValueKind valueKind = jsonDocument.RootElement.ValueKind;
			if (valueKind - 1 <= JsonValueKind.Object)
			{
				return jsonDocument;
			}
			jsonDocument.Dispose();
		}
		catch (JsonException)
		{
		}
		return null;
	}

	private static Reason Deep(JsonElement v, int depth, Walk w)
	{
		if (depth > 32 || ++w.Nodes > 100000)
		{
			return Reason.TooBig;
		}
		switch (v.ValueKind)
		{
		case JsonValueKind.True:
		case JsonValueKind.False:
		case JsonValueKind.Null:
			return Reason.None;
		case JsonValueKind.Number:
		{
			if (!v.TryGetDouble(out var value) || !double.IsFinite(value))
			{
				return Reason.Unknown;
			}
			return Reason.None;
		}
		case JsonValueKind.String:
		{
			string s = v.GetString() ?? "";
			using JsonDocument jsonDocument = InnerJson(s);
			return (jsonDocument != null) ? Deep(jsonDocument.RootElement, depth + 1, w) : PlainString(s, w.Allowed);
		}
		case JsonValueKind.Array:
			if (v.GetArrayLength() > 8192)
			{
				return Reason.TooBig;
			}
			foreach (JsonElement item in v.EnumerateArray())
			{
				Reason reason2 = Deep(item, depth + 1, w);
				if (reason2 != Reason.None)
				{
					return reason2;
				}
			}
			return Reason.None;
		case JsonValueKind.Object:
		{
			int num = 0;
			foreach (JsonProperty item2 in v.EnumerateObject())
			{
				_ = item2;
				num++;
			}
			if (num > 2048)
			{
				return Reason.TooBig;
			}
			foreach (JsonProperty item3 in v.EnumerateObject())
			{
				int length = item3.Name.Length;
				bool flag = ((length > 128 || length == 0) ? true : false);
				if (flag || HasControl(item3.Name, allowBreaks: false))
				{
					return Reason.Unknown;
				}
				Reason reason = Deep(item3.Value, depth + 1, w);
				if (reason != Reason.None)
				{
					return reason;
				}
			}
			return Reason.None;
		}
		default:
			return Reason.Unknown;
		}
	}

	private static bool IdOk(string s)
	{
		int length = s.Length;
		if (length > 0 && length <= 128 && !HasControl(s, allowBreaks: false) && !s.Contains('\\') && !LooksLikeFsPath(s) && !UrlRx.IsMatch(s))
		{
			return !StartsData(s);
		}
		return false;
	}

	private static Reason Check(Spec spec, JsonElement v, int depth, Walk w)
	{
		JsonValueKind valueKind;
		if (!(spec is Opt opt))
		{
			if (!(spec is OneOf oneOf))
			{
				if (!(spec is Arr arr))
				{
					if (!(spec is Seq seq))
					{
						if (spec is Prim prim)
						{
							switch (prim.Kind)
							{
							case "id":
							{
								if (v.ValueKind != JsonValueKind.String)
								{
									return Reason.Unknown;
								}
								string text3 = v.GetString() ?? "";
								if (!IdOk(text3))
								{
									if (!LooksLikeFsPath(text3) && !FileRef.IsMatch(text3))
									{
										return Reason.Unknown;
									}
									return Reason.OwnFile;
								}
								return Reason.None;
							}
							case "uuid":
								if (v.ValueKind != JsonValueKind.String || !UuidRx.IsMatch(v.GetString() ?? ""))
								{
									return Reason.Unknown;
								}
								return Reason.None;
							case "name":
							{
								if (v.ValueKind != JsonValueKind.String)
								{
									return Reason.Unknown;
								}
								string text2 = v.GetString() ?? "";
								if (text2.Length <= 200 && !HasControl(text2, allowBreaks: false) && !LooksLikeFsPath(text2) && !StartsData(text2))
								{
									return Reason.None;
								}
								if (!LooksLikeFsPath(text2))
								{
									return Reason.Unknown;
								}
								return Reason.OwnFile;
							}
							case "bool":
								valueKind = v.ValueKind;
								if (valueKind - 5 > JsonValueKind.Object)
								{
									return Reason.Unknown;
								}
								return Reason.None;
							case "num":
							{
								if (v.ValueKind != JsonValueKind.Number || !v.TryGetDouble(out var value) || !double.IsFinite(value) || !(Math.Abs(value) <= 10000000.0))
								{
									return Reason.Unknown;
								}
								return Reason.None;
							}
							case "color":
								if (v.ValueKind != JsonValueKind.String || !ColorRx.IsMatch(v.GetString() ?? ""))
								{
									return Reason.Unknown;
								}
								return Reason.None;
							case "json":
								valueKind = v.ValueKind;
								if (valueKind - 1 > JsonValueKind.Object)
								{
									return Reason.Unknown;
								}
								return Deep(v, depth, w);
							case "jsonStr":
							{
								if (v.ValueKind != JsonValueKind.String)
								{
									return Reason.Unknown;
								}
								string text = v.GetString() ?? "";
								if (text.Length > 240000)
								{
									return Reason.TooBig;
								}
								using JsonDocument jsonDocument = InnerJson(text);
								return (jsonDocument == null) ? Reason.Unknown : Deep(jsonDocument.RootElement, depth + 1, w);
							}
							}
						}
						return Reason.Unknown;
					}
					if (v.ValueKind != JsonValueKind.Array)
					{
						return Reason.Unknown;
					}
					return Positional(seq.Items, v, depth + 1, w);
				}
				if (v.ValueKind != JsonValueKind.Array || v.GetArrayLength() > arr.Max)
				{
					return Reason.Unknown;
				}
				foreach (JsonElement item in v.EnumerateArray())
				{
					Reason reason = Check(arr.Item, item, depth + 1, w);
					if (reason != Reason.None)
					{
						return reason;
					}
				}
				return Reason.None;
			}
			if (v.ValueKind != JsonValueKind.String || !Enumerable.Contains(oneOf.Values, v.GetString()))
			{
				return Reason.Unknown;
			}
			return Reason.None;
		}
		valueKind = v.ValueKind;
		if ((valueKind != JsonValueKind.Undefined && valueKind != JsonValueKind.Null) || 1 == 0)
		{
			return Check(opt.Inner, v, depth, w);
		}
		return Reason.None;
	}

	private static Reason Positional(Spec[] specs, JsonElement args, int depth, Walk w)
	{
		int arrayLength = args.GetArrayLength();
		if (arrayLength > specs.Length)
		{
			return Reason.Unknown;
		}
		for (int i = 0; i < specs.Length; i++)
		{
			Reason reason = Check(specs[i], (i < arrayLength) ? args[i] : default(JsonElement), depth, w);
			if (reason != Reason.None)
			{
				return reason;
			}
		}
		return Reason.None;
	}

	private static bool IsObj(JsonElement e)
	{
		return e.ValueKind == JsonValueKind.Object;
	}

	private static JsonElement Prop(JsonElement o, string name)
	{
		if (o.ValueKind != JsonValueKind.Object || !o.TryGetProperty(name, out var value))
		{
			return default;
		}
		return value;
	}

	private static bool Present(JsonElement v)
	{
		JsonValueKind valueKind = v.ValueKind;
		bool flag = ((valueKind == JsonValueKind.Undefined || valueKind == JsonValueKind.Null) ? true : false);
		return !flag;
	}

	private static bool NonEmptyString(JsonElement v)
	{
		if (v.ValueKind == JsonValueKind.String)
		{
			return (v.GetString() ?? "").Length > 0;
		}
		return false;
	}

	private static JsonElement Arg(JsonElement args, int i)
	{
		if (args.ValueKind != JsonValueKind.Array || args.GetArrayLength() <= i)
		{
			return default;
		}
		return args[i];
	}

	private static T WithParsed<T>(JsonElement v, Func<JsonElement, T> f)
	{
		if (v.ValueKind != JsonValueKind.String)
		{
			return f(v);
		}
		using JsonDocument jsonDocument = InnerJson(v.GetString() ?? "");
		return f(jsonDocument?.RootElement ?? default(JsonElement));
	}

	public static List<string> FxOwnFileKeys(JsonElement doc)
	{
		List<string> list = new List<string>();
		if (!IsObj(doc))
		{
			return list;
		}
		if (Present(Prop(doc, "killSign")))
		{
			list.Add("killSign");
		}
		JsonElement jsonElement = Prop(doc, "screenHits");
		if (IsObj(jsonElement))
		{
			JsonElement jsonElement2 = Prop(jsonElement, "custom");
			bool flag = IsObj(jsonElement2);
			if (!NonEmptyString(Prop(jsonElement, "texture")))
			{
				if (!flag)
				{
					goto IL_00b0;
				}
				if (!NonEmptyString(Prop(jsonElement2, "texture")))
				{
					JsonElement jsonElement3 = Prop(jsonElement2, "shape");
					if (jsonElement3.ValueKind != JsonValueKind.String || !(jsonElement3.GetString() == "own"))
					{
						goto IL_00b0;
					}
				}
			}
			list.Add("screenHits");
		}
		goto IL_00b0;
		IL_00b0:
		return list;
	}

	private static bool FigurePngOk(string dataUrl)
	{
		if (dataUrl.Length > 160000 || !PngDataUrl.IsMatch(dataUrl))
		{
			return false;
		}
		int num = dataUrl.IndexOf(',') + 1;
		string text = dataUrl.Substring(num, Math.Min(32, dataUrl.Length - num));
		byte[] head;
		try
		{
			head = Convert.FromBase64String((text.Length % 4 == 0) ? text : text.Substring(0, text.Length / 4 * 4));
			long U(int k)
			{
				return (long)(((ulong)head[k] << 24) | ((ulong)head[k + 1] << 16) | ((ulong)head[k + 2] << 8) | head[k + 3]);
			}
		}
		catch (FormatException)
		{
			return false;
		}
		if (head.Length < 24)
		{
			return false;
		}
		byte[] array = new byte[8] { 137, 80, 78, 71, 13, 10, 26, 10 };
		for (int i = 0; i < 8; i++)
		{
			if (head[i] != array[i])
			{
				return false;
			}
		}
		if (head[12] != 73 || head[13] != 72 || head[14] != 68 || head[15] != 82)
		{
			return false;
		}
		long num2 = U(16);
		long num3 = U(20);
		if (num2 >= 1 && num3 >= 1 && num2 <= 1024)
		{
			return num3 <= 1024;
		}
		return false;
	}

	private static Reason TcWorkCheck(JsonElement work, HashSet<string> allowed)
	{
		if (!IsObj(work))
		{
			return Reason.Unknown;
		}
		JsonElement jsonElement = Prop(work, "base");
		if (IsObj(jsonElement))
		{
			JsonElement jsonElement2 = Prop(jsonElement, "kind");
			if (jsonElement2.ValueKind == JsonValueKind.String && jsonElement2.GetString() == "game")
			{
				return Reason.Local;
			}
		}
		JsonElement jsonElement3 = Prop(work, "sky");
		JsonElement jsonElement4 = (IsObj(jsonElement3) ? Prop(jsonElement3, "figure") : default(JsonElement));
		if (!Present(jsonElement4))
		{
			return Reason.None;
		}
		JsonElement jsonElement5 = Prop(jsonElement4, "png");
		if (!IsObj(jsonElement4) || jsonElement5.ValueKind != JsonValueKind.String)
		{
			return Reason.Unknown;
		}
		JsonElement jsonElement6 = Prop(jsonElement4, "id");
		if (jsonElement6.ValueKind != JsonValueKind.String || jsonElement6.GetString() == "custom" || !FigureIdRx.IsMatch(jsonElement6.GetString() ?? ""))
		{
			return Reason.OwnFile;
		}
		string text = jsonElement5.GetString() ?? "";
		if (!FigurePngOk(text))
		{
			return Reason.Unknown;
		}
		allowed.Add(text);
		return Reason.None;
	}

	private static bool HasUserSound(JsonElement v, int depth)
	{
		if (depth > 32)
		{
			return false;
		}
		if (v.ValueKind == JsonValueKind.Array)
		{
			return v.EnumerateArray().Any((JsonElement x) => HasUserSound(x, depth + 1));
		}
		if (!IsObj(v))
		{
			return false;
		}
		JsonElement jsonElement = Prop(v, "kind");
		if (jsonElement.ValueKind == JsonValueKind.String && jsonElement.GetString() == "user")
		{
			return true;
		}
		return v.EnumerateObject().Any((JsonProperty p) => HasUserSound(p.Value, depth + 1));
	}

	private static bool HasRoadImage(JsonElement v, int depth)
	{
		if (depth > 32)
		{
			return false;
		}
		if (v.ValueKind == JsonValueKind.Array)
		{
			return v.EnumerateArray().Any((JsonElement x) => HasRoadImage(x, depth + 1));
		}
		if (!IsObj(v))
		{
			return false;
		}
		foreach (JsonProperty item in v.EnumerateObject())
		{
			if (item.Name.Equals("imageid", StringComparison.OrdinalIgnoreCase) && NonEmptyString(item.Value))
			{
				return true;
			}
			if (HasRoadImage(item.Value, depth + 1))
			{
				return true;
			}
		}
		return false;
	}

	private static int PhotosOf(JsonElement inst)
	{
		JsonElement jsonElement = Arg(inst, 3);
		if (jsonElement.ValueKind != JsonValueKind.Array)
		{
			return 0;
		}
		return jsonElement.GetArrayLength();
	}

	private static Reason Detect(string method, JsonElement a, HashSet<string> allowed)
	{
		switch (method)
		{
		case "timecycleStudioApply":
			return WithParsed(Arg(a, 0), (JsonElement w) => TcWorkCheck(w, allowed));
		case "fxWorkshopApply":
			return WithParsed(Arg(a, 0), (JsonElement d) => (FxOwnFileKeys(d).Count > 0) ? Reason.OwnFile : Reason.None);
		case "minimapApplyTweaks":
		{
			JsonElement jsonElement = Prop(Arg(a, 0), "digitsFont");
			if (jsonElement.ValueKind != JsonValueKind.String || !OwnFont.IsMatch(jsonElement.GetString() ?? ""))
			{
				return Reason.None;
			}
			return Reason.OwnFile;
		}
		case "gameFontsInstall":
		{
			JsonElement jsonElement3 = Arg(a, 0);
			if (!IsObj(jsonElement3))
			{
				return Reason.Unknown;
			}
			JsonElement jsonElement4 = Prop(jsonElement3, "kind");
			bool flag = jsonElement4.ValueKind != JsonValueKind.String;
			if (!flag)
			{
				string text = jsonElement4.GetString();
				bool flag2 = ((text == "redux" || text == "stock") ? true : false);
				flag = !flag2;
			}
			if (flag)
			{
				return Reason.OwnFile;
			}
			JsonElement jsonElement5 = Prop(jsonElement3, "nametags");
			if ((jsonElement5.ValueKind != JsonValueKind.String || !(jsonElement5.GetString() == "own")) && !Present(Prop(jsonElement3, "ownId")) && !Present(Prop(jsonElement3, "nametagOwnId")))
			{
				return Reason.None;
			}
			return Reason.OwnFile;
		}
		case "mapCreatorInstall":
			if (PhotosOf(a) <= 0)
			{
				return Reason.None;
			}
			return Reason.OwnFile;
		case "@mapcreator":
			if (PhotosOf(Arg(a, 1)) <= 0)
			{
				return Reason.None;
			}
			return Reason.OwnFile;
		case "flagsInstall":
		{
			JsonElement jsonElement2 = Prop(Arg(a, 0), "items");
			if (jsonElement2.ValueKind != JsonValueKind.Array || !jsonElement2.EnumerateArray().Any((JsonElement i) => IsObj(i) && Present(Prop(i, "png"))))
			{
				return Reason.None;
			}
			return Reason.OwnFile;
		}
		case "climbsApply":
		{
			JsonElement e = Prop(Arg(a, 0), "slots");
			if (!IsObj(e) || !e.EnumerateObject().Any((JsonProperty s) => IsObj(s.Value) && Present(Prop(s.Value, "png"))))
			{
				return Reason.None;
			}
			return Reason.OwnFile;
		}
		case "customRoadsInstall":
			return WithParsed(Arg(a, 0), (JsonElement d) => HasRoadImage(d, 0) ? Reason.OwnFile : Reason.None);
		case "gunSoundApply":
			if (!HasUserSound(Arg(a, 0), 0))
			{
				return Reason.None;
			}
			return Reason.OwnFile;
		default:
			return Reason.None;
		}
	}

	private static bool IsLocalRef(JsonElement args)
	{
		if (args.ValueKind == JsonValueKind.Array && args.GetArrayLength() == 1 && IsObj(args[0]))
		{
			return Prop(args[0], "$svoyRef").ValueKind == JsonValueKind.String;
		}
		return false;
	}

	public static Reason CheckArgs(string method, JsonElement args)
	{
		if (args.ValueKind != JsonValueKind.Array)
		{
			return Reason.Unknown;
		}
		if (NotPortable.TryGetValue(method, out var value))
		{
			return value;
		}
		if (!Portable.TryGetValue(method, out Spec[] value2))
		{
			return Reason.Unknown;
		}
		if (IsLocalRef(args))
		{
			return Reason.TooBig;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		Reason reason = Detect(method, args, hashSet);
		if (reason != Reason.None)
		{
			return reason;
		}
		return Positional(value2, args, 0, new Walk
		{
			Allowed = ((hashSet.Count > 0) ? hashSet : null)
		});
	}

	public static bool ArgsOk(string method, JsonElement args)
	{
		return CheckArgs(method, args) == Reason.None;
	}

	public static string Title(JsonElement v)
	{
		if (v.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		string text = TrimJs(new string((v.GetString() ?? "").Where((char c) => !char.IsControl(c)).ToArray()));
		if (LooksLikeFsPath(text))
		{
			return "";
		}
		if (text.Length <= 160)
		{
			return text;
		}
		return text.Substring(0, 160);
	}

	public static JsonObject? CleanPick(JsonElement raw)
	{
		if (!IsObj(raw))
		{
			return null;
		}
		JsonElement jsonElement = Prop(raw, "key");
		JsonElement jsonElement2 = Prop(raw, "part");
		JsonElement jsonElement3 = Prop(raw, "method");
		JsonElement args = Prop(raw, "args");
		if (jsonElement.ValueKind != JsonValueKind.String || !KeyRx.IsMatch(jsonElement.GetString()) || jsonElement2.ValueKind != JsonValueKind.String || !PartRx.IsMatch(jsonElement2.GetString()) || jsonElement3.ValueKind != JsonValueKind.String || args.ValueKind != JsonValueKind.Array)
		{
			return null;
		}
		if (CheckArgs(jsonElement3.GetString(), args) != Reason.None)
		{
			return null;
		}
		JsonNode value;
		try
		{
			value = JsonNode.Parse(args.GetRawText());
		}
		catch (Exception ex) when ((ex is JsonException || ex is ArgumentException || ex is InvalidOperationException) ? true : false)
		{
			return null;
		}
		JsonObject jsonObject = new JsonObject
		{
			["key"] = jsonElement.GetString(),
			["part"] = jsonElement2.GetString(),
			["method"] = jsonElement3.GetString(),
			["args"] = value,
			["title"] = Title(Prop(raw, "title"))
		};
		List<string> list = new List<string>();
		JsonElement jsonElement4 = Prop(raw, "parts");
		if (jsonElement4.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in jsonElement4.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.String && PartRx.IsMatch(item.GetString()))
				{
					list.Add(item.GetString());
				}
				if (list.Count >= 8)
				{
					break;
				}
			}
		}
		if (list.Count > 1)
		{
			jsonObject["parts"] = new JsonArray(((IEnumerable<string>)list).Select((Func<string, JsonNode>)((string x) => JsonValue.Create(x))).ToArray());
		}
		JsonArray jsonArray = new JsonArray();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		JsonElement jsonElement5 = Prop(raw, "counts");
		if (jsonElement5.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item2 in jsonElement5.EnumerateArray())
			{
				object obj;
				if (item2.ValueKind != JsonValueKind.String)
				{
					JsonElement jsonElement6 = Prop(item2, "id");
					obj = ((jsonElement6.ValueKind == JsonValueKind.String) ? jsonElement6.GetString() : null);
				}
				else
				{
					obj = item2.GetString();
				}
				string text = (string)obj;
				if (text != null && UuidRx.IsMatch(text) && hashSet.Add(text))
				{
					jsonArray.Add(new JsonObject { ["id"] = text });
				}
				if (jsonArray.Count >= 8)
				{
					break;
				}
			}
		}
		if (jsonArray.Count > 0)
		{
			jsonObject["counts"] = jsonArray;
		}
		JsonElement jsonElement7 = Prop(raw, "partNames");
		if (jsonElement7.ValueKind == JsonValueKind.Object)
		{
			List<string> list2 = ((list.Count > 0) ? list : new List<string> { jsonElement2.GetString() });
			JsonObject jsonObject2 = new JsonObject();
			foreach (JsonProperty item3 in jsonElement7.EnumerateObject().Take(8))
			{
				string text2 = Title(item3.Value);
				if (text2.Length > 80)
				{
					text2 = text2.Substring(0, 80);
				}
				if (PartRx.IsMatch(item3.Name) && text2.Length > 0 && list2.Contains(item3.Name) && !jsonObject2.ContainsKey(item3.Name))
				{
					jsonObject2[item3.Name] = text2;
				}
			}
			if (jsonObject2.Count > 0)
			{
				jsonObject["partNames"] = jsonObject2;
			}
		}
		return jsonObject;
	}

	public static JsonArray CleanPicks(JsonElement picks, out int dropped)
	{
		dropped = 0;
		List<(string, JsonObject)> list = new List<(string, JsonObject)>();
		if (picks.ValueKind != JsonValueKind.Array)
		{
			return new JsonArray();
		}
		int num = 0;
		foreach (JsonElement item in picks.EnumerateArray())
		{
			if (num++ >= 128)
			{
				dropped++;
				continue;
			}
			JsonObject jsonObject = CleanPick(item);
			if (jsonObject == null)
			{
				dropped++;
				continue;
			}
			string key = (string?)jsonObject["key"];
			int num2 = list.FindIndex(((string Key, JsonObject Pick) x) => x.Key == key);
			if (num2 >= 0)
			{
				list.RemoveAt(num2);
				dropped++;
			}
			list.Add((key, jsonObject));
		}
		return new JsonArray(((IEnumerable<(string, JsonObject)>)list).Select((Func<(string, JsonObject), JsonNode>)(((string Key, JsonObject Pick) x) => x.Pick)).ToArray());
	}
}
