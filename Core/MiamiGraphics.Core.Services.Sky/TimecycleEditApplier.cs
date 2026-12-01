using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services.Sky;

public static class TimecycleEditApplier
{
	public sealed record Op([property: JsonPropertyName("v")] string[] Vars, [property: JsonPropertyName("op")] string Kind, [property: JsonPropertyName("k")] double[] Keys, [property: JsonPropertyName("w")] string[]? Weathers = null, [property: JsonPropertyName("r")] string? Region = null);

	private static readonly Regex RegionTag = new Regex("<region\\s+name\\s*=\\s*\"(?<name>[^\"]*)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex WeatherKey = new Regex("^w_[a-z0-9_]+$", RegexOptions.Compiled);

	private static readonly Regex RegionKey = new Regex("^(GLOBAL|URBAN)$", RegexOptions.Compiled);

	public static readonly IReadOnlyList<string> VanillaWeathers = new string[14]
	{
		"w_clear", "w_clearing", "w_clouds", "w_extrasunny", "w_foggy", "w_halloween", "w_neutral", "w_overcast", "w_rain", "w_rainhalloween",
		"w_smog", "w_snowhalloween", "w_thunder", "w_xmas"
	};

	private static readonly Regex Line = new Regex("^(?<pre>\\s*<(?<var>[a-z0-9_]+)>)(?<vals>[^<]*)(?<post></\\k<var>>.*)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex GuardLocked = new Regex("^postfx_tonemap_filmic_", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex GuardExposure = new Regex("^postfx_exposure(_min|_max)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public const double ExposureMaxShift = 5.0;

	private static readonly Regex GuardFrame = new Regex("^postfx_(correct_col|grad_(top|middle|bottom)_col)_[rgb]$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public const double FrameMin = 0.02;

	private static readonly Regex GuardMie = new Regex("_miephase$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public const double MieMax = 0.99;

	public const double FarClipMin = 500.0;

	private static readonly Regex GuardNonNeg = new Regex("(_col_[rgba]|_inten|_iten|_hdr|_mult|_intensity)$|^sky_plane_[rgb]$|^postfx_intensity_bloom$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly IReadOnlyDictionary<string, string> CanonicalCycleNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["w_extrasunny"] = "EXTRASUNNY",
		["w_clear"] = "CLEAR",
		["w_clouds"] = "CLOUDS",
		["w_smog"] = "SMOG",
		["w_foggy"] = "FOGGY",
		["w_overcast"] = "OVERCAST",
		["w_rain"] = "RAIN",
		["w_thunder"] = "THUNDER",
		["w_clearing"] = "CLEARING",
		["w_neutral"] = "NEUTRAL",
		["w_snow"] = "SNOW",
		["w_blizzard"] = "BLIZZARD",
		["w_snowlight"] = "SNOWLIGHT",
		["w_xmas"] = "XMAS",
		["w_halloween"] = "HALLOWEEN",
		["w_rainhalloween"] = "RAIN_HALLOWEEN",
		["w_snowhalloween"] = "SNOW_HALLOWEEN"
	};

	private const string WeatherXmlPath = "common/data/levels/gta5/weather.xml";

	private static readonly Regex CycleTag = new Regex("<cycle\\s+name\\s*=\\s*\"(?<name>[^\"]*)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex XmlComment = new Regex("<!--.*?-->", RegexOptions.Compiled | RegexOptions.Singleline);

	private static readonly Regex WeatherTypeFile = new Regex("<Name>\\s*(?<name>[^<\\s]+)\\s*</Name>(?:(?!<Name>).)*?<TimeCycleFilename>\\s*(?<file>[^<]+?)\\s*</TimeCycleFilename>", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

	public static bool IsLockedVar(string var)
	{
		return GuardLocked.IsMatch(var);
	}

	public static double Guard(string var, double baseValue, double value)
	{
		if (!double.IsFinite(value) || IsLockedVar(var))
		{
			return baseValue;
		}
		if (GuardExposure.IsMatch(var))
		{
			return Math.Min(baseValue + 5.0, Math.Max(baseValue - 5.0, value));
		}
		if (GuardFrame.IsMatch(var))
		{
			return Math.Max(value, Math.Min(baseValue, 0.02));
		}
		if (GuardMie.IsMatch(var))
		{
			if (!(Math.Abs(baseValue) <= 0.99))
			{
				return value;
			}
			return Math.Min(0.99, Math.Max(-0.99, value));
		}
		if (string.Equals(var, "far_clip", StringComparison.OrdinalIgnoreCase))
		{
			return Math.Max(value, Math.Min(baseValue, 500.0));
		}
		if (GuardNonNeg.IsMatch(var))
		{
			return Math.Max(value, Math.Min(0.0, baseValue));
		}
		return value;
	}

	public static IReadOnlyList<Op> Parse(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return Array.Empty<Op>();
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(json);
		JsonElement jsonElement = ((jsonDocument.RootElement.ValueKind == JsonValueKind.Object && jsonDocument.RootElement.TryGetProperty("ops", out var value)) ? value : jsonDocument.RootElement);
		if (jsonElement.ValueKind != JsonValueKind.Array)
		{
			return Array.Empty<Op>();
		}
		return (from o in (JsonSerializer.Deserialize<List<Op>>(jsonElement.GetRawText()) ?? new List<Op>()).Where((Op o) =>
			{
				string[] vars = o.Vars;
				if (vars != null && vars.Length > 0)
				{
					double[] keys = o.Keys;
					if (keys != null && keys.Length == 13 && o.Keys.All(double.IsFinite))
					{
						if (!(o.Kind == "mul") && !(o.Kind == "add"))
						{
							if (o.Kind == "remap")
							{
								return o.Keys.All((double k) => k >= 0.0 && k <= 12.0);
							}
							return false;
						}
						return true;
					}
				}
				return false;
			})
			select (!(o.Kind == "remap")) ? o with
			{
				Vars = o.Vars.Where((string v) => !IsLockedVar(v)).ToArray()
			} : o into o
			select o with
			{
				Weathers = o.Weathers?.Select((string w) => (w ?? "").Trim().ToLowerInvariant()).Where((string w) => WeatherKey.IsMatch(w)).Distinct()
					.ToArray(),
				Region = o.Region?.Trim().ToUpperInvariant()
			} into o
			where (o.Weathers == null || o.Weathers.Length != 0) && (o.Region == null || RegionKey.IsMatch(o.Region))
			where o.Vars.Length != 0
			select o).ToList();
	}

	private static bool AppliesTo(Op o, string var)
	{
		return o.Vars.Any((string v) => v == "*" || string.Equals(v, var, StringComparison.OrdinalIgnoreCase));
	}

	private static bool InScope(Op o, string? weather, string? region)
	{
		if (o.Weathers == null || (weather != null && o.Weathers.Contains(weather, StringComparer.OrdinalIgnoreCase)))
		{
			if (o.Region != null)
			{
				if (region != null)
				{
					return string.Equals(o.Region, region, StringComparison.OrdinalIgnoreCase);
				}
				return false;
			}
			return true;
		}
		return false;
	}

	private static void Remap(double[] vals, double[] src)
	{
		double[] array = (double[])vals.Clone();
		bool flag = array.All((double x) => x == Math.Round(x));
		for (int num = 0; num < 13; num++)
		{
			double num2 = src[num];
			if (flag)
			{
				vals[num] = array[(int)Math.Round(num2, MidpointRounding.AwayFromZero)];
				continue;
			}
			int num3 = (int)Math.Floor(num2);
			int num4 = Math.Min(num3 + 1, 12);
			double num5 = num2 - (double)num3;
			vals[num] = array[num3] * (1.0 - num5) + array[num4] * num5;
		}
	}

	public static string? ParseWeatherLock(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return null;
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(json);
		if (jsonDocument.RootElement.ValueKind != JsonValueKind.Object || !jsonDocument.RootElement.TryGetProperty("weather", out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		string text = value.GetString().Trim().ToLowerInvariant();
		return VanillaWeathers.Contains(text) ? text : null;
	}

	public static IReadOnlyList<string> ParseWeatherOff(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return Array.Empty<string>();
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(json);
		if (jsonDocument.RootElement.ValueKind != JsonValueKind.Object || !jsonDocument.RootElement.TryGetProperty("weatherOff", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return Array.Empty<string>();
		}
		return (from x in value.EnumerateArray()
			where x.ValueKind == JsonValueKind.String
			select x.GetString().Trim().ToLowerInvariant() into n
			where n != "w_extrasunny" && VanillaWeathers.Contains(n)
			select n).Distinct().ToList();
	}

	public static string ApplyToXml(string xml, IReadOnlyList<Op> ops, out int changed, string? weather = null)
	{
		changed = 0;
		if (ops.Count == 0)
		{
			return xml;
		}
		string[] array = xml.Split('\n');
		string region = null;
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i];
			bool flag = text.EndsWith("\r");
			string text2;
			if (!flag)
			{
				text2 = text;
			}
			else
			{
				string text3 = text;
				text2 = text3.Substring(0, text3.Length - 1);
			}
			string input = text2;
			Match match = RegionTag.Match(input);
			if (match.Success)
			{
				region = match.Groups["name"].Value.Trim().ToUpperInvariant();
			}
			Match match2 = Line.Match(input);
			if (!match2.Success)
			{
				continue;
			}
			string name = match2.Groups["var"].Value;
			bool locked = IsLockedVar(name);
			List<Op> list = ops.Where((Op o) => AppliesTo(o, name) && InScope(o, weather, region) && (o.Kind == "remap" || !locked)).ToList();
			if (list.Count == 0)
			{
				continue;
			}
			string[] array2 = match2.Groups["vals"].Value.Replace('>', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
			if (array2.Length != 13)
			{
				continue;
			}
			double[] array3 = new double[13];
			bool flag2 = true;
			for (int num = 0; (num < 13) & flag2; num++)
			{
				flag2 = double.TryParse(array2[num], NumberStyles.Float, CultureInfo.InvariantCulture, out array3[num]);
			}
			if (!flag2)
			{
				continue;
			}
			double[] array4 = null;
			foreach (Op item in list)
			{
				if (item.Kind == "remap")
				{
					Remap(array3, item.Keys);
					if (array4 != null)
					{
						Remap(array4, item.Keys);
					}
					continue;
				}
				if (array4 == null)
				{
					array4 = (double[])array3.Clone();
				}
				for (int num2 = 0; num2 < 13; num2++)
				{
					array3[num2] = ((item.Kind == "mul") ? (array3[num2] * item.Keys[num2]) : (array3[num2] + item.Keys[num2]));
				}
			}
			if (array4 != null)
			{
				for (int num3 = 0; num3 < 13; num3++)
				{
					array3[num3] = Guard(name, array4[num3], array3[num3]);
				}
			}
			string text4 = Regex.Match(match2.Groups["vals"].Value, "^\\s*").Value + string.Join(" ", array3.Select(Num));
			array[i] = match2.Groups["pre"].Value + text4 + match2.Groups["post"].Value + (flag ? "\r" : "");
			changed++;
		}
		return string.Join("\n", array);
	}

	private static string Num(double v)
	{
		double num = Math.Round(v, 4);
		if (num == 0.0)
		{
			num = 0.0;
		}
		return num.ToString("0.0000", CultureInfo.InvariantCulture);
	}

	public static int ApplyToPatch(string patchDir, IReadOnlyList<Op> ops, Func<string, byte[]?>? vanilla)
	{
		if (ops.Count == 0)
		{
			return 0;
		}
		JsonSerializerOptions jsonSerializerOptions = new JsonSerializerOptions
		{
			PropertyNameCaseInsensitive = true,
			WriteIndented = true
		};
		jsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
		string path = Path.Combine(patchDir, "manifest.json");
		DiffManifest diffManifest = JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(path), jsonSerializerOptions) ?? throw new InvalidOperationException("manifest.json");
		string path2 = Path.Combine(patchDir, "patch_files");
		List<string> list = (from a in diffManifest.Actions
			where a.Type != ActionType.Delete
			select Norm(a.TargetPath) into input
			where Regex.IsMatch(input, "^common/data/timecycle/w_[^/]+\\.xml$")
			select input).Distinct().ToList();
		if (vanilla != null)
		{
			foreach (string vanillaWeather in VanillaWeathers)
			{
				string p = "common/data/timecycle/" + vanillaWeather + ".xml";
				if (!list.Contains(p) && !diffManifest.Actions.Any((PatchAction a) => Norm(a.TargetPath) == p))
				{
					list.Add(p);
				}
			}
		}
		int num = 0;
		foreach (string rel in list)
		{
			string path3 = Path.Combine(path2, RpfDiffEngine.DiskSafePath(rel).Replace('/', '\\'));
			bool flag = false;
			if (!File.Exists(path3))
			{
				byte[] array = vanilla?.Invoke(rel);
				if (array == null)
				{
					continue;
				}
				Directory.CreateDirectory(Path.GetDirectoryName(path3));
				File.WriteAllBytes(path3, array);
				flag = true;
			}
			string text = ApplyToXml(TimecycleModsMerger.ReadAllTextPreserving(path3, out var hadBom), ops, out var changed, Path.GetFileNameWithoutExtension(rel).ToLowerInvariant());
			if (changed == 0)
			{
				if (flag)
				{
					try
					{
						File.Delete(path3);
					}
					catch
					{
					}
				}
				continue;
			}
			TimecycleModsMerger.WriteAllTextPreserving(path3, text, hadBom);
			num += changed;
			byte[] array2 = File.ReadAllBytes(path3);
			PatchAction patchAction = diffManifest.Actions.FirstOrDefault((PatchAction a) => Norm(a.TargetPath) == rel);
			if (patchAction != null)
			{
				diffManifest.Actions.Remove(patchAction);
			}
			diffManifest.Actions.Add(new PatchAction
			{
				Type = (patchAction?.Type ?? ActionType.Import),
				TargetPath = rel,
				SourcePath = "patch_files/" + RpfDiffEngine.DiskSafePath(rel),
				Size = array2.LongLength,
				Sha256 = Convert.ToHexString(SHA256.HashData(array2)).ToLowerInvariant(),
				IsWholeReplaceNestedRpf = false
			});
		}
		diffManifest.TotalPatchSize = diffManifest.Actions.Where((PatchAction a) => a.Type != ActionType.Delete).Sum((PatchAction a) => a.Size);
		File.WriteAllText(path, JsonSerializer.Serialize(diffManifest, jsonSerializerOptions));
		return num;
		static string Norm(string text2)
		{
			return text2.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
		}
	}

	internal static Dictionary<string, string> CycleNamesFromWeatherXml(string? weatherXml)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		if (string.IsNullOrEmpty(weatherXml))
		{
			return dictionary;
		}
		foreach (Match item in WeatherTypeFile.Matches(XmlComment.Replace(weatherXml, "")))
		{
			string text = item.Groups["file"].Value.Replace('\\', '/');
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(text.Substring(text.LastIndexOf('/') + 1));
			if (fileNameWithoutExtension.Length > 0)
			{
				dictionary.TryAdd(fileNameWithoutExtension, item.Groups["name"].Value);
			}
		}
		return dictionary;
	}

	internal static byte[] WithCycleName(byte[] src, string? name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return src;
		}
		string text = Encoding.Latin1.GetString(src);
		Group obj = CycleTag.Match(text).Groups["name"];
		if (!obj.Success || string.Equals(obj.Value, name, StringComparison.Ordinal))
		{
			return src;
		}
		return Encoding.Latin1.GetBytes(text.Substring(0, obj.Index) + name + text.Substring(obj.Index + obj.Length));
	}

	public static int ApplyWeatherLock(string patchDir, string sourceWeather, Func<string, byte[]?>? vanilla, IReadOnlyCollection<string>? only = null)
	{
		JsonSerializerOptions jsonSerializerOptions = new JsonSerializerOptions
		{
			PropertyNameCaseInsensitive = true,
			WriteIndented = true
		};
		jsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
		string path = Path.Combine(patchDir, "manifest.json");
		DiffManifest diffManifest = JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(path), jsonSerializerOptions) ?? throw new InvalidOperationException("manifest.json");
		string patchFiles = Path.Combine(patchDir, "patch_files");
		string srcRel = "common/data/timecycle/" + sourceWeather + ".xml";
		string path2 = FileOf(srcRel);
		byte[] array = (File.Exists(path2) ? File.ReadAllBytes(path2) : vanilla?.Invoke(srcRel));
		if (array == null)
		{
			return 0;
		}
		List<string> list = (from p in (from a in diffManifest.Actions
				where a.Type != ActionType.Delete
				select Norm(a.TargetPath) into p
				where Regex.IsMatch(p, "^common/data/timecycle/w_[^/]+\\.xml$")
				select p).Concat(VanillaWeathers.Select((string w) => "common/data/timecycle/" + w + ".xml")).Distinct()
			where p != srcRel
			where only == null || only.Contains(Path.GetFileNameWithoutExtension(p), StringComparer.OrdinalIgnoreCase)
			select p).ToList();
		string path3 = FileOf("common/data/levels/gta5/weather.xml");
		byte[] array2 = (File.Exists(path3) ? File.ReadAllBytes(path3) : vanilla?.Invoke("common/data/levels/gta5/weather.xml"));
		Dictionary<string, string> cycleNames = CycleNamesFromWeatherXml((array2 == null) ? null : Encoding.UTF8.GetString(array2));
		int num = 0;
		using (List<string>.Enumerator enumerator = list.GetEnumerator())
		{
			PatchAction patchAction3;
			bool flag;
			PatchAction patchAction4 = default;
			PatchAction patchAction2;
			string rel;
			byte[] array3;
			List<PatchAction> actions;
			for (; enumerator.MoveNext(); patchAction3.Type = (flag ? patchAction4.Type : ActionType.Import), patchAction2.TargetPath = rel, patchAction2.SourcePath = "patch_files/" + RpfDiffEngine.DiskSafePath(rel), patchAction2.Size = array3.LongLength, patchAction2.Sha256 = Convert.ToHexString(SHA256.HashData(array3)).ToLowerInvariant(), patchAction2.IsWholeReplaceNestedRpf = false, actions.Add(patchAction2), num++)
			{
				rel = enumerator.Current;
				string text = FileOf(rel);
				array3 = WithCycleName(array, CycleNameFor(rel, text));
				Directory.CreateDirectory(Path.GetDirectoryName(text));
				File.WriteAllBytes(text, array3);
				PatchAction patchAction = diffManifest.Actions.FirstOrDefault((PatchAction a) => Norm(a.TargetPath) == rel);
				if (patchAction != null)
				{
					diffManifest.Actions.Remove(patchAction);
				}
				actions = diffManifest.Actions;
				patchAction2 = new PatchAction();
				patchAction3 = patchAction2;
				if (patchAction != null)
				{
					ActionType type = patchAction.Type;
					if ((uint)type <= 1u)
					{
						patchAction4 = patchAction;
						flag = true;
						continue;
					}
				}
				flag = false;
			}
		}
		diffManifest.TotalPatchSize = diffManifest.Actions.Where((PatchAction a) => a.Type != ActionType.Delete).Sum((PatchAction a) => a.Size);
		File.WriteAllText(path, JsonSerializer.Serialize(diffManifest, jsonSerializerOptions));
		return num;
		string? CycleNameFor(string path4, string file)
		{
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(path4);
			if (cycleNames.TryGetValue(fileNameWithoutExtension, out string value) || CanonicalCycleNames.TryGetValue(fileNameWithoutExtension, out value))
			{
				return value;
			}
			if (!File.Exists(file))
			{
				return null;
			}
			Group obj = CycleTag.Match(Encoding.Latin1.GetString(File.ReadAllBytes(file))).Groups["name"];
			if (!obj.Success)
			{
				return null;
			}
			return obj.Value;
		}
		string FileOf(string targetPath)
		{
			return Path.Combine(patchFiles, RpfDiffEngine.DiskSafePath(targetPath).Replace('/', '\\'));
		}
		static string Norm(string p)
		{
			return p.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
		}
	}
}
