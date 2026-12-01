using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using MiamiGraphics.Core.Services.SvoyRedux;

namespace MiamiGraphics.Core.Services;

public static class BuilderRecipeSanitizer
{
	private enum RecipeKind
	{
		String,
		Bool,
		Object,
		ObjectOrNull,
		DayLook
	}

	private sealed class RecipeWalk
	{
		public int Nodes;

		public bool Changed;
	}

	public const int MaxBytes = 262144;

	private const int RecipeMaxDepth = 48;

	private const int RecipeMaxProps = 1024;

	private const int RecipeMaxItems = 4096;

	private const int RecipeMaxNodes = 200000;

	public static readonly JsonDocumentOptions DocOptions = new JsonDocumentOptions
	{
		MaxDepth = 64
	};

	private static readonly JsonDocumentOptions RecipeInnerDocOptions = new JsonDocumentOptions
	{
		MaxDepth = 1048576,
		AllowTrailingCommas = true,
		CommentHandling = JsonCommentHandling.Skip
	};

	private static readonly JsonSerializerOptions RecipeOutJson = new JsonSerializerOptions
	{
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
	};

	private static readonly Dictionary<string, RecipeKind> RecipeDraftKeys = new Dictionary<string, RecipeKind>(StringComparer.Ordinal)
	{
		["reduxId"] = RecipeKind.String,
		["baseVersionId"] = RecipeKind.String,
		["bloodfx"] = RecipeKind.Object,
		["crosshair"] = RecipeKind.Object,
		["timecycle"] = RecipeKind.Object,
		["armor"] = RecipeKind.Object,
		["arena"] = RecipeKind.Object,
		["minimap"] = RecipeKind.Object,
		["tracers"] = RecipeKind.Object,
		["killFx"] = RecipeKind.Object,
		["hits"] = RecipeKind.ObjectOrNull,
		["bigMap"] = RecipeKind.ObjectOrNull,
		["tcEdit"] = RecipeKind.ObjectOrNull,
		["tcExpert"] = RecipeKind.ObjectOrNull,
		["tcSky"] = RecipeKind.ObjectOrNull,
		["tcPro"] = RecipeKind.ObjectOrNull,
		["glow"] = RecipeKind.ObjectOrNull,
		["mapping"] = RecipeKind.ObjectOrNull,
		["majesticArena"] = RecipeKind.ObjectOrNull,
		["majesticPlaces"] = RecipeKind.ObjectOrNull,
		["tcWeatherLock"] = RecipeKind.Bool,
		["tcDayLook"] = RecipeKind.DayLook
	};

	private static readonly HashSet<string> RecipeDayLooks = new HashSet<string>(StringComparer.Ordinal) { "normal", "longSunset", "brightNight", "alwaysDay", "eternalSunset" };

	private static readonly HashSet<string> RecipeOptPresets = new HashSet<string>(StringComparer.Ordinal) { "keep", "miami", "balance", "fps" };

	private static readonly HashSet<string> RecipeOptChoices = new HashSet<string>(StringComparer.Ordinal) { "keep", "none", "miami", "super", "redux" };

	private static readonly string[] RecipeOverlayBools = new string[9] { "zalazy", "zapretki", "greenZone", "mcl", "capt", "prostrel", "carLogos", "noBackpack", "fastJoin" };

	private static readonly string[] RecipeCityKeys = new string[4] { "roads", "vegetation", "billboards", "flags" };

	private const int V2MaxParts = 256;

	private const int V2MaxSettings = 1024;

	private const int V2MaxScreenshots = 8;

	private const int V2TextMax = 2000;

	private static readonly HashSet<string> V2Servers = new HashSet<string>(StringComparer.Ordinal) { "majestic", "gta5rp" };

	public static string Sanitize(JsonElement root, int maxBytes = 262144)
	{
		if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("format", out var value) && value.ValueKind == JsonValueKind.String && value.GetString() == "MGR2")
		{
			return SanitizeV2(root, maxBytes);
		}
		if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var value2) || value2.ValueKind != JsonValueKind.String || value2.GetString() != "MGR1" || !root.TryGetProperty("draft", out var value3) || value3.ValueKind != JsonValueKind.Object)
		{
			throw new InvalidOperationException("MGR_BAD_RECIPE");
		}
		RecipeWalk walk = new RecipeWalk();
		JsonObject jsonObject = new JsonObject
		{
			["format"] = "MGR1",
			["name"] = RecipeText(root, "name", 80) ?? ""
		};
		if (root.TryGetProperty("createdAt", out var value4) && value4.ValueKind == JsonValueKind.String)
		{
			string text = value4.GetString();
			if (text != null && text.Length <= 40 && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var _))
			{
				jsonObject["createdAt"] = text;
			}
		}
		JsonObject jsonObject2 = new JsonObject();
		foreach (JsonProperty item in value3.EnumerateObject())
		{
			if (!RecipeDraftKeys.TryGetValue(item.Name, out var value5) || jsonObject2.ContainsKey(item.Name))
			{
				continue;
			}
			JsonElement value6 = item.Value;
			bool drop;
			switch (value5)
			{
			case RecipeKind.String:
			{
				string text2 = RecipeId(value6);
				if (text2 != null)
				{
					jsonObject2[item.Name] = text2;
				}
				break;
			}
			case RecipeKind.Bool:
			{
				JsonValueKind valueKind = value6.ValueKind;
				drop = valueKind - 5 <= JsonValueKind.Object;
				if (drop)
				{
					jsonObject2[item.Name] = value6.GetBoolean();
				}
				break;
			}
			case RecipeKind.DayLook:
				if (value6.ValueKind == JsonValueKind.Null)
				{
					jsonObject2[item.Name] = null;
				}
				else if (value6.ValueKind == JsonValueKind.String && RecipeDayLooks.Contains(value6.GetString()))
				{
					jsonObject2[item.Name] = value6.GetString();
				}
				break;
			case RecipeKind.Object:
			case RecipeKind.ObjectOrNull:
				if (value6.ValueKind == JsonValueKind.Object)
				{
					jsonObject2[item.Name] = RecipeClean(value6, 2, walk, out drop);
				}
				else if (value6.ValueKind == JsonValueKind.Null && value5 == RecipeKind.ObjectOrNull)
				{
					jsonObject2[item.Name] = null;
				}
				break;
			}
		}
		jsonObject["draft"] = jsonObject2;
		if (root.TryGetProperty("builder", out var value7) && value7.ValueKind == JsonValueKind.Object)
		{
			jsonObject["builder"] = RecipeCleanBuilder(value7, walk);
		}
		string text3 = jsonObject.ToJsonString(RecipeOutJson);
		if (Encoding.UTF8.GetByteCount(text3) > maxBytes)
		{
			throw new InvalidOperationException("MGR_TOO_BIG");
		}
		return text3;
	}

	private static bool V2KeyOk(string s)
	{
		int length = s.Length;
		if (length > 0 && length <= 64)
		{
			return s.All((char c) =>
			{
				switch (c)
				{
				case '.':
				case '0':
				case '1':
				case '2':
				case '3':
				case '4':
				case '5':
				case '6':
				case '7':
				case '8':
				case '9':
				case '_':
				case 'a':
				case 'b':
				case 'c':
				case 'd':
				case 'e':
				case 'f':
				case 'g':
				case 'h':
				case 'i':
				case 'j':
				case 'k':
				case 'l':
				case 'm':
				case 'n':
				case 'o':
				case 'p':
				case 'q':
				case 'r':
				case 's':
				case 't':
				case 'u':
				case 'v':
				case 'w':
				case 'x':
				case 'y':
				case 'z':
					return true;
				default:
					return false;
				}
			});
		}
		return false;
	}

	private static string? V2Token(JsonElement v, int max = 64)
	{
		if (v.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		string text = v.GetString();
		if (string.IsNullOrEmpty(text) || text.Length > max || text.Any(char.IsControl) || LooksLikeFsPath(text))
		{
			return null;
		}
		return text;
	}

	private static string? V2Url(JsonElement v)
	{
		if (v.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		string text = v.GetString()?.Trim();
		if (string.IsNullOrEmpty(text) || text.Length > 2048 || text.Any(char.IsControl))
		{
			return null;
		}
		if (!Uri.TryCreate(text, UriKind.Absolute, out Uri result) || !(result.Scheme == Uri.UriSchemeHttps))
		{
			return null;
		}
		return text;
	}

	private static JsonObject? V2Part(JsonElement v)
	{
		if (v.ValueKind != JsonValueKind.Object || !v.TryGetProperty("src", out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		switch (value.GetString())
		{
		case "default":
			return new JsonObject { ["src"] = "default" };
		case "redux":
		{
			string text3 = Field("version");
			if (text3 == null)
			{
				return null;
			}
			return new JsonObject
			{
				["src"] = "redux",
				["version"] = text3
			};
		}
		case "catalog":
		{
			string text2 = Field("workId", 128);
			if (text2 == null)
			{
				return null;
			}
			return new JsonObject
			{
				["src"] = "catalog",
				["workId"] = text2
			};
		}
		case "mine":
		{
			string text4 = Field("workId", 128);
			if (text4 == null)
			{
				return null;
			}
			return new JsonObject
			{
				["src"] = "mine",
				["workId"] = text4
			};
		}
		case "own":
		{
			JsonObject jsonObject = new JsonObject { ["src"] = "own" };
			string text5 = Field("workId", 128);
			if (text5 != null)
			{
				jsonObject["workId"] = text5;
			}
			return jsonObject;
		}
		case "others":
		{
			string text = Field("workId", 128);
			if (text == null)
			{
				return null;
			}
			return new JsonObject
			{
				["src"] = "others",
				["workId"] = text,
				["author"] = RecipeText(v, "author", 80) ?? ""
			};
		}
		default:
			return null;
		}
		string? Field(string name, int max = 64)
		{
			if (!v.TryGetProperty(name, out var value2))
			{
				return null;
			}
			return V2Token(value2, max);
		}
	}

	private static JsonNode? V2Setting(JsonElement v, out bool ok)
	{
		ok = true;
		switch (v.ValueKind)
		{
		case JsonValueKind.True:
			return true;
		case JsonValueKind.False:
			return false;
		case JsonValueKind.String:
		{
			string text3 = V2Token(v);
			if (text3 != null)
			{
				return text3;
			}
			break;
		}
		case JsonValueKind.Object:
		{
			if (v.TryGetProperty("like", out var value))
			{
				string text = V2Token(value);
				if (text != null)
				{
					return new JsonObject { ["like"] = text };
				}
			}
			if (v.TryGetProperty("custom", out var value2) && value2.ValueKind == JsonValueKind.Number && value2.TryGetDouble(out var value3) && double.IsFinite(value3) && Math.Abs(value3) <= 1000000.0)
			{
				return new JsonObject { ["custom"] = value3 };
			}
			if (v.TryGetProperty("asset", out var value4) && value4.ValueKind == JsonValueKind.String)
			{
				string text2 = value4.GetString();
				if (text2 != null && text2.Length == 64 && text2.All(char.IsAsciiHexDigit))
				{
					return new JsonObject
					{
						["asset"] = text2.ToLowerInvariant(),
						["name"] = RecipeText(v, "name", 120) ?? ""
					};
				}
			}
			break;
		}
		}
		ok = false;
		return null;
	}

	private static string SanitizeV2(JsonElement root, int maxBytes)
	{
		if (!root.TryGetProperty("recipe", out var value) || value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("v", out var value2) || value2.ValueKind != JsonValueKind.Number || !value2.TryGetInt32(out var value3) || value3 != 2 || !value.TryGetProperty("server", out var value4) || value4.ValueKind != JsonValueKind.String || !V2Servers.Contains(value4.GetString()))
		{
			throw new InvalidOperationException("MGR_BAD_RECIPE");
		}
		JsonObject jsonObject = new JsonObject();
		if (value.TryGetProperty("parts", out var value5) && value5.ValueKind == JsonValueKind.Object)
		{
			int num = 0;
			foreach (JsonProperty item in value5.EnumerateObject())
			{
				if (++num > 256)
				{
					throw new InvalidOperationException("MGR_BAD_RECIPE");
				}
				if (V2KeyOk(item.Name) && !jsonObject.ContainsKey(item.Name))
				{
					JsonObject jsonObject2 = V2Part(item.Value);
					if (jsonObject2 != null)
					{
						jsonObject[item.Name] = jsonObject2;
					}
				}
			}
		}
		JsonObject jsonObject3 = new JsonObject();
		if (value.TryGetProperty("settings", out var value6) && value6.ValueKind == JsonValueKind.Object)
		{
			int num2 = 0;
			foreach (JsonProperty item2 in value6.EnumerateObject())
			{
				if (++num2 > 1024)
				{
					throw new InvalidOperationException("MGR_BAD_RECIPE");
				}
				if (V2KeyOk(item2.Name) && !jsonObject3.ContainsKey(item2.Name))
				{
					JsonNode value7 = V2Setting(item2.Value, out var ok);
					if (ok)
					{
						jsonObject3[item2.Name] = value7;
					}
				}
			}
		}
		JsonObject jsonObject4 = new JsonObject
		{
			["name"] = "",
			["text"] = "",
			["screenshots"] = new JsonArray()
		};
		if (value.TryGetProperty("meta", out var value8) && value8.ValueKind == JsonValueKind.Object)
		{
			jsonObject4["name"] = RecipeText(value8, "name", 80) ?? "";
			if (value8.TryGetProperty("text", out var value9) && value9.ValueKind == JsonValueKind.String)
			{
				string text = new string((value9.GetString() ?? "").Where((char c) => c == '\n' || !char.IsControl(c)).ToArray()).Trim();
				jsonObject4["text"] = ((text.Length > 2000) ? text.Substring(0, 2000) : text);
			}
			if (value8.TryGetProperty("cover", out var value10))
			{
				string text2 = V2Url(value10);
				if (text2 != null)
				{
					jsonObject4["cover"] = text2;
				}
			}
			if (value8.TryGetProperty("video", out var value11))
			{
				string text3 = V2Url(value11);
				if (text3 != null)
				{
					jsonObject4["video"] = text3;
				}
			}
			if (value8.TryGetProperty("screenshots", out var value12) && value12.ValueKind == JsonValueKind.Array)
			{
				JsonArray jsonArray = (JsonArray)jsonObject4["screenshots"];
				foreach (JsonElement item3 in value12.EnumerateArray().Take(8))
				{
					string text4 = V2Url(item3);
					if (text4 != null)
					{
						jsonArray.Add(JsonValue.Create(text4));
					}
				}
			}
		}
		JsonObject jsonObject5 = new JsonObject
		{
			["v"] = 2,
			["server"] = value4.GetString(),
			["parts"] = jsonObject,
			["settings"] = jsonObject3,
			["microPreset"] = (value.TryGetProperty("microPreset", out var value13) ? V2Token(value13) : null),
			["meta"] = jsonObject4,
			["version"] = ((!value.TryGetProperty("version", out var value14) || value14.ValueKind != JsonValueKind.Number || !value14.TryGetInt32(out var value15) || value15 < 1 || value15 > 1000000) ? 1 : value15)
		};
		if (value.TryGetProperty("updated", out var value16) && value16.ValueKind == JsonValueKind.String)
		{
			string text5 = value16.GetString();
			if (text5 != null && text5.Length <= 40 && DateTimeOffset.TryParse(text5, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var _))
			{
				jsonObject5["updated"] = text5;
			}
		}
		if (value.TryGetProperty("groupSel", out var value17) && value17.ValueKind == JsonValueKind.Object)
		{
			JsonObject jsonObject6 = new JsonObject();
			foreach (JsonProperty item4 in value17.EnumerateObject().Take(16))
			{
				if (!V2KeyOk(item4.Name) || jsonObject6.ContainsKey(item4.Name) || item4.Value.ValueKind != JsonValueKind.Array)
				{
					continue;
				}
				JsonArray jsonArray2 = new JsonArray();
				foreach (JsonElement item5 in item4.Value.EnumerateArray().Take(3))
				{
					string text6 = V2Token(item5);
					if (text6 != null)
					{
						jsonArray2.Add(JsonValue.Create(text6));
					}
				}
				if (jsonArray2.Count > 0)
				{
					jsonObject6[item4.Name] = jsonArray2;
				}
			}
			if (jsonObject6.Count > 0)
			{
				jsonObject5["groupSel"] = jsonObject6;
			}
		}
		if (value.TryGetProperty("picks", out var value18) && value18.ValueKind == JsonValueKind.Array)
		{
			JsonArray jsonArray3 = SvoyPortablePicks.CleanPicks(value18, out var _);
			if (jsonArray3.Count > 0)
			{
				jsonObject5["picks"] = jsonArray3;
			}
			_ = 0;
		}
		string text7 = new JsonObject
		{
			["format"] = "MGR2",
			["recipe"] = jsonObject5
		}.ToJsonString(RecipeOutJson);
		if (Encoding.UTF8.GetByteCount(text7) > maxBytes)
		{
			throw new InvalidOperationException("MGR_TOO_BIG");
		}
		return text7;
	}

	private static JsonObject RecipeCleanBuilder(JsonElement b, RecipeWalk walk)
	{
		JsonObject jsonObject = new JsonObject();
		if (b.TryGetProperty("optimization", out var value) && value.ValueKind == JsonValueKind.Object)
		{
			JsonObject jsonObject2 = new JsonObject { ["preset"] = ((value.TryGetProperty("preset", out var value2) && value2.ValueKind == JsonValueKind.String && RecipeOptPresets.Contains(value2.GetString())) ? value2.GetString() : "keep") };
			JsonObject jsonObject3 = new JsonObject();
			if (value.TryGetProperty("selections", out var value3) && value3.ValueKind == JsonValueKind.Object)
			{
				foreach (JsonProperty item in value3.EnumerateObject().Take(1024))
				{
					if (RecipeKeyOk(item.Name) && !jsonObject3.ContainsKey(item.Name) && item.Value.ValueKind == JsonValueKind.Number && item.Value.TryGetDouble(out var value4) && double.IsFinite(value4) && Math.Abs(value4) <= 1000000.0)
					{
						jsonObject3[item.Name] = JsonValue.Create(item.Value.Clone());
					}
				}
			}
			jsonObject2["selections"] = jsonObject3;
			string[] array = new string[2] { "miamiMain", "miamiTex" };
			foreach (string propertyName in array)
			{
				bool flag = value.TryGetProperty(propertyName, out var value5);
				if (flag)
				{
					JsonValueKind valueKind = value5.ValueKind;
					bool flag2 = valueKind - 5 <= JsonValueKind.Object;
					flag = flag2;
				}
				if (flag)
				{
					jsonObject2[propertyName] = value5.GetBoolean();
				}
			}
			if (value.TryGetProperty("choice", out var value6) && value6.ValueKind == JsonValueKind.String && RecipeOptChoices.Contains(value6.GetString()))
			{
				jsonObject2["choice"] = value6.GetString();
				jsonObject2["donor"] = (value.TryGetProperty("donor", out var value7) ? RecipeOptDonor(value7) : null);
			}
			jsonObject["optimization"] = jsonObject2;
		}
		if (b.TryGetProperty("overlays", out var value8))
		{
			if (value8.ValueKind == JsonValueKind.Object)
			{
				JsonObject jsonObject4 = new JsonObject();
				string[] array = RecipeOverlayBools;
				bool flag;
				foreach (string propertyName2 in array)
				{
					flag = value8.TryGetProperty(propertyName2, out var value9);
					if (flag)
					{
						JsonValueKind valueKind = value9.ValueKind;
						bool flag2 = valueKind - 5 <= JsonValueKind.Object;
						flag = flag2;
					}
					if (flag)
					{
						jsonObject4[propertyName2] = value9.GetBoolean();
					}
				}
				flag = value8.TryGetProperty("zalazyServer", out var value10) && value10.ValueKind == JsonValueKind.String;
				if (flag)
				{
					string text = value10.GetString();
					bool flag2 = ((text == "gta5rp" || text == "majestic") ? true : false);
					flag = flag2;
				}
				if (flag)
				{
					jsonObject4["zalazyServer"] = value10.GetString();
				}
				jsonObject["overlays"] = jsonObject4;
			}
			else
			{
				jsonObject["overlays"] = null;
			}
		}
		if (b.TryGetProperty("textures", out var value11) && value11.ValueKind == JsonValueKind.Object)
		{
			JsonObject jsonObject5 = new JsonObject
			{
				["roads"] = (value11.TryGetProperty("roads", out var value12) ? RecipeId(value12) : null),
				["trees"] = (value11.TryGetProperty("trees", out var value13) ? RecipeId(value13) : null)
			};
			JsonObject jsonObject6 = new JsonObject();
			if (value11.TryGetProperty("improvements", out var value14) && value14.ValueKind == JsonValueKind.Object)
			{
				foreach (JsonProperty item2 in value14.EnumerateObject().Take(1024))
				{
					bool flag = RecipeKeyOk(item2.Name) && !jsonObject6.ContainsKey(item2.Name);
					if (flag)
					{
						JsonValueKind valueKind = item2.Value.ValueKind;
						bool flag2 = valueKind - 5 <= JsonValueKind.Object;
						flag = flag2;
					}
					if (flag)
					{
						jsonObject6[item2.Name] = item2.Value.GetBoolean();
					}
				}
			}
			jsonObject5["improvements"] = jsonObject6;
			jsonObject["textures"] = jsonObject5;
		}
		if (b.TryGetProperty("sounds", out var value15) && value15.ValueKind == JsonValueKind.Object)
		{
			bool flag = value15.TryGetProperty("choice", out var value16) && value16.ValueKind == JsonValueKind.String;
			if (flag)
			{
				bool flag2;
				switch (value16.GetString())
				{
				case "keep":
				case "vanilla":
				case "packs":
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = flag2;
			}
			string text2 = (flag ? value16.GetString() : "keep");
			JsonArray jsonArray = new JsonArray();
			if (text2 == "packs" && value15.TryGetProperty("packs", out var value17) && value17.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item3 in value17.EnumerateArray().Take(64))
				{
					JsonObject jsonObject7 = RecipeIdName(item3);
					if (jsonObject7 != null)
					{
						jsonArray.Add(jsonObject7);
					}
				}
			}
			jsonObject["sounds"] = new JsonObject
			{
				["choice"] = text2,
				["packs"] = jsonArray
			};
		}
		if (b.TryGetProperty("smoke", out var value18))
		{
			JsonObject jsonObject8 = jsonObject;
			JsonValueKind valueKind = value18.ValueKind;
			bool flag = valueKind - 5 <= JsonValueKind.Object;
			jsonObject8["smoke"] = (flag ? ((JsonNode)value18.GetBoolean()) : null);
		}
		if (b.TryGetProperty("tracer", out var value19))
		{
			JsonObject jsonObject8 = jsonObject;
			bool flag = value19.ValueKind == JsonValueKind.String;
			if (flag)
			{
				bool flag2;
				switch (value19.GetString())
				{
				case "all":
				case "others":
				case "none":
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = flag2;
			}
			jsonObject8["tracer"] = (flag ? value19.GetString() : null);
		}
		if (b.TryGetProperty("minimapLayout", out var value20))
		{
			JsonObject jsonObject9 = null;
			if (value20.ValueKind == JsonValueKind.Object)
			{
				string text3 = RecipeText(value20, "ratio", 16);
				if (text3 != null && text3.Length > 0 && value20.TryGetProperty("posX", out var value21) && value21.ValueKind == JsonValueKind.Number && value21.TryGetDouble(out var value22) && Math.Abs(value22) <= 100000.0 && value20.TryGetProperty("posY", out var value23) && value23.ValueKind == JsonValueKind.Number && value23.TryGetDouble(out var value24) && Math.Abs(value24) <= 100000.0)
				{
					jsonObject9 = new JsonObject
					{
						["ratio"] = text3,
						["posX"] = value22,
						["posY"] = value24,
						["transparent"] = value20.TryGetProperty("transparent", out var value25) && value25.ValueKind == JsonValueKind.True
					};
					string[] array = new string[2] { "scaleX", "scaleY" };
					foreach (string propertyName3 in array)
					{
						if (value20.TryGetProperty(propertyName3, out var value26) && value26.ValueKind == JsonValueKind.Number && value26.TryGetDouble(out var value27) && value27 > 0.0 && value27 <= 10.0)
						{
							jsonObject9[propertyName3] = value27;
						}
					}
				}
			}
			jsonObject["minimapLayout"] = jsonObject9;
		}
		if (b.TryGetProperty("city", out var value28) && value28.ValueKind == JsonValueKind.Object)
		{
			JsonObject jsonObject10 = new JsonObject();
			string[] array = RecipeCityKeys;
			foreach (string propertyName4 in array)
			{
				jsonObject10[propertyName4] = (value28.TryGetProperty(propertyName4, out var value29) ? RecipeCleanWorkPick(value29, walk) : null);
			}
			jsonObject["city"] = jsonObject10;
		}
		if (b.TryGetProperty("gunSounds", out var value30))
		{
			jsonObject["gunSounds"] = RecipeIdName(value30);
		}
		if (b.TryGetProperty("fonts", out var value31))
		{
			jsonObject["fonts"] = RecipeFontsPick(value31);
		}
		if (b.TryGetProperty("icons", out var value32))
		{
			jsonObject["icons"] = RecipeCleanWorkPick(value32, walk);
		}
		return jsonObject;
	}

	private static JsonObject? RecipeOptDonor(JsonElement d)
	{
		if (d.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		string text = (d.TryGetProperty("reduxId", out var value) ? RecipeId(value) : null);
		string text2 = (d.TryGetProperty("versionId", out var value2) ? RecipeId(value2) : null);
		if (text == null || text2 == null)
		{
			return null;
		}
		return new JsonObject
		{
			["reduxId"] = text,
			["versionId"] = text2,
			["name"] = RecipeText(d, "name", 200) ?? text
		};
	}

	private static JsonObject? RecipeFontsPick(JsonElement p)
	{
		if (p.ValueKind != JsonValueKind.Object || !p.TryGetProperty("kind", out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		if (value.GetString() == "stock")
		{
			return new JsonObject { ["kind"] = "stock" };
		}
		if (!(value.GetString() != "set"))
		{
			JsonObject jsonObject = RecipeIdName(p);
			if (jsonObject != null)
			{
				jsonObject["kind"] = "set";
				return jsonObject;
			}
		}
		return null;
	}

	private static JsonObject? RecipeCleanWorkPick(JsonElement p, RecipeWalk walk)
	{
		if (p.ValueKind != JsonValueKind.Object || !p.TryGetProperty("kind", out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		if (value.GetString() == "off")
		{
			return new JsonObject { ["kind"] = "off" };
		}
		if (!(value.GetString() != "work"))
		{
			JsonObject jsonObject = RecipeIdName(p);
			if (jsonObject != null)
			{
				jsonObject["kind"] = "work";
				JsonNode value2 = null;
				if (p.TryGetProperty("payload", out var value3) && value3.ValueKind == JsonValueKind.String)
				{
					JsonNode jsonNode = RecipeClean(value3, 2, walk, out var drop);
					if (!drop)
					{
						value2 = jsonNode;
					}
				}
				jsonObject["payload"] = value2;
				string text = null;
				if (p.TryGetProperty("thumb", out var value4) && value4.ValueKind == JsonValueKind.String)
				{
					string text2 = value4.GetString();
					if (text2 != null)
					{
						int length = text2.Length;
						if (length > 0 && length <= 2048 && !text2.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && !LooksLikeFsPath(text2))
						{
							text = text2;
						}
					}
				}
				jsonObject["thumb"] = text;
				if (p.TryGetProperty("at", out var value5) && value5.ValueKind == JsonValueKind.Number && value5.TryGetDouble(out var value6) && double.IsFinite(value6))
				{
					jsonObject["at"] = JsonValue.Create(value5.Clone());
				}
				return jsonObject;
			}
		}
		return null;
	}

	private static JsonObject? RecipeIdName(JsonElement v)
	{
		if (v.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		string text = (v.TryGetProperty("id", out var value) ? RecipeId(value) : null);
		string text2 = RecipeText(v, "name", 200);
		if (text != null && text2 != null)
		{
			return new JsonObject
			{
				["id"] = text,
				["name"] = text2
			};
		}
		return null;
	}

	private static string? RecipeId(JsonElement v)
	{
		if (v.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		string text = v.GetString();
		if (string.IsNullOrEmpty(text) || text.Length > 128 || text.Any(char.IsControl) || LooksLikeFsPath(text))
		{
			return null;
		}
		return text;
	}

	private static string? RecipeText(JsonElement obj, string prop, int max)
	{
		if (!obj.TryGetProperty(prop, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		string text = new string((value.GetString() ?? "").Where((char c) => !char.IsControl(c)).ToArray()).Trim();
		if (LooksLikeFsPath(text))
		{
			return null;
		}
		if (text.Length <= max)
		{
			return text;
		}
		return text.Substring(0, max);
	}

	private static bool RecipeKeyOk(string name)
	{
		int length = name.Length;
		if (length > 0 && length <= 128)
		{
			return !name.Any(char.IsControl);
		}
		return false;
	}

	public static bool LooksLikeFsPath(string s)
	{
		string text = s.TrimStart();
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

	private static JsonNode? RecipeClean(JsonElement v, int depth, RecipeWalk walk, out bool drop)
	{
		drop = false;
		if (depth > 48 || ++walk.Nodes > 200000)
		{
			throw new InvalidOperationException("MGR_BAD_RECIPE");
		}
		switch (v.ValueKind)
		{
		case JsonValueKind.Object:
		{
			JsonObject jsonObject = new JsonObject();
			int num = 0;
			{
				foreach (JsonProperty item2 in v.EnumerateObject())
				{
					if (++num > 1024)
					{
						throw new InvalidOperationException("MGR_BAD_RECIPE");
					}
					if (!RecipeKeyOk(item2.Name) || jsonObject.ContainsKey(item2.Name))
					{
						walk.Changed = true;
						continue;
					}
					JsonNode jsonNode2 = RecipeClean(item2.Value, depth + 1, walk, out var drop3);
					jsonObject[item2.Name] = (drop3 ? null : jsonNode2);
				}
				return jsonObject;
			}
		}
		case JsonValueKind.Array:
		{
			JsonArray jsonArray = new JsonArray();
			int num2 = 0;
			{
				foreach (JsonElement item3 in v.EnumerateArray())
				{
					if (++num2 > 4096)
					{
						throw new InvalidOperationException("MGR_BAD_RECIPE");
					}
					JsonNode item = RecipeClean(item3, depth + 1, walk, out var drop4);
					if (!drop4)
					{
						jsonArray.Add(item);
					}
				}
				return jsonArray;
			}
		}
		case JsonValueKind.String:
		{
			string text = v.GetString() ?? "";
			if (LooksLikeFsPath(text))
			{
				drop = true;
				walk.Changed = true;
				return null;
			}
			string text2 = text.TrimStart();
			if (text2.Length > 1 && (text2[0] == '{' || text2[0] == '['))
			{
				JsonDocument jsonDocument = null;
				try
				{
					jsonDocument = JsonDocument.Parse(text, RecipeInnerDocOptions);
				}
				catch (JsonException)
				{
				}
				if (jsonDocument != null)
				{
					using (jsonDocument)
					{
						RecipeWalk recipeWalk = new RecipeWalk
						{
							Nodes = walk.Nodes
						};
						JsonNode jsonNode = RecipeClean(jsonDocument.RootElement, depth + 1, recipeWalk, out var drop2);
						walk.Nodes = recipeWalk.Nodes;
						if (drop2)
						{
							drop = true;
							walk.Changed = true;
							return null;
						}
						if (recipeWalk.Changed)
						{
							walk.Changed = true;
							return JsonValue.Create(jsonNode?.ToJsonString(RecipeOutJson) ?? "null");
						}
					}
				}
			}
			return JsonValue.Create(text);
		}
		case JsonValueKind.Number:
			return JsonValue.Create(v.Clone());
		case JsonValueKind.True:
		case JsonValueKind.False:
			return JsonValue.Create(v.GetBoolean());
		default:
			return null;
		}
	}
}
