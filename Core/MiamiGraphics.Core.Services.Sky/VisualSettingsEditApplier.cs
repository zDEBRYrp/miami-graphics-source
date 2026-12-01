using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services.Sky;

public static class VisualSettingsEditApplier
{
	public sealed record Op([property: JsonPropertyName("key")] string Key, [property: JsonPropertyName("op")] string Kind, [property: JsonPropertyName("v")] double Value);

	public const string TargetPath = "common/data/visualsettings.dat";

	public const double MinMul = 0.05;

	private static readonly Regex KeyRx = new Regex("^[A-Za-z0-9_.]{3,120}$", RegexOptions.Compiled);

	private static readonly Regex LineRx = new Regex("^(?<lead>\\s*)(?<key>[A-Za-z0-9_.]+)(?<sep>\\s+)(?<num>[-+]?\\d*\\.?\\d+(?:[eE][-+]?\\d+)?)(?<tail>.*)$", RegexOptions.Compiled);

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
		return (from x in JsonSerializer.Deserialize<List<Op>>(jsonElement.GetRawText()) ?? new List<Op>()
			where x.Key != null && KeyRx.IsMatch(x.Key) && double.IsFinite(x.Value) && (x.Kind == "mul" || x.Kind == "set")
			select (!(x.Kind == "mul") || !(x.Value < 0.05)) ? x : x with
			{
				Value = 0.05
			}).ToList();
	}

	public static string ApplyToText(string text, IReadOnlyList<Op> ops, out int changed)
	{
		changed = 0;
		if (ops.Count == 0)
		{
			return text;
		}
		Dictionary<string, List<Op>> dictionary = ops.GroupBy((Op o) => o.Key, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, Op> g) => g.Key, (IGrouping<string, Op> g) => g.ToList(), StringComparer.OrdinalIgnoreCase);
		string[] array = text.Split('\n');
		for (int num = 0; num < array.Length; num++)
		{
			string text2 = array[num];
			bool flag = text2.EndsWith("\r");
			string text3;
			if (!flag)
			{
				text3 = text2;
			}
			else
			{
				string text4 = text2;
				text3 = text4.Substring(0, text4.Length - 1);
			}
			string text5 = text3;
			if (text5.TrimStart().StartsWith("#"))
			{
				continue;
			}
			Match match = LineRx.Match(text5);
			if (!match.Success)
			{
				continue;
			}
			string value = match.Groups["key"].Value;
			string key = Regex.Replace(value, "\\.(x64|xb1|ps4|xbsx|ps5)$", "", RegexOptions.IgnoreCase);
			if (!dictionary.TryGetValue(key, out var value2) || !double.TryParse(match.Groups["num"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				continue;
			}
			foreach (Op item in value2)
			{
				result = ((item.Kind == "mul") ? (result * item.Value) : item.Value);
			}
			array[num] = match.Groups["lead"].Value + value + match.Groups["sep"].Value + Num(result) + match.Groups["tail"].Value + (flag ? "\r" : "");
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
		return num.ToString("0.0###", CultureInfo.InvariantCulture);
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
		string path2 = Path.Combine(patchDir, "patch_files", RpfDiffEngine.DiskSafePath("common/data/visualsettings.dat").Replace('/', '\\'));
		bool flag = false;
		if (!File.Exists(path2))
		{
			byte[] array = vanilla?.Invoke("common/data/visualsettings.dat");
			if (array == null)
			{
				return 0;
			}
			Directory.CreateDirectory(Path.GetDirectoryName(path2));
			File.WriteAllBytes(path2, array);
			flag = true;
		}
		string text = ApplyToText(TimecycleModsMerger.ReadAllTextPreserving(path2, out var hadBom), ops, out var changed);
		if (changed == 0)
		{
			if (flag)
			{
				try
				{
					File.Delete(path2);
				}
				catch
				{
				}
			}
			return 0;
		}
		TimecycleModsMerger.WriteAllTextPreserving(path2, text, hadBom);
		byte[] array2 = File.ReadAllBytes(path2);
		PatchAction patchAction = diffManifest.Actions.FirstOrDefault((PatchAction a) => Norm(a.TargetPath) == "common/data/visualsettings.dat");
		if (patchAction != null)
		{
			diffManifest.Actions.Remove(patchAction);
		}
		List<PatchAction> actions = diffManifest.Actions;
		PatchAction patchAction2 = new PatchAction();
		PatchAction patchAction3 = patchAction2;
		PatchAction patchAction4 = default;
		bool flag2;
		if (patchAction != null)
		{
			ActionType type = patchAction.Type;
			if ((uint)type <= 1u)
			{
				patchAction4 = patchAction;
				flag2 = true;
				goto IL_0158;
			}
		}
		flag2 = false;
		goto IL_0158;
		IL_0158:
		patchAction3.Type = (flag2 ? patchAction4.Type : ActionType.Import);
		patchAction2.TargetPath = "common/data/visualsettings.dat";
		patchAction2.SourcePath = "patch_files/" + RpfDiffEngine.DiskSafePath("common/data/visualsettings.dat");
		patchAction2.Size = array2.LongLength;
		patchAction2.Sha256 = Convert.ToHexString(SHA256.HashData(array2)).ToLowerInvariant();
		patchAction2.IsWholeReplaceNestedRpf = false;
		actions.Add(patchAction2);
		diffManifest.TotalPatchSize = diffManifest.Actions.Where((PatchAction a) => a.Type != ActionType.Delete).Sum((PatchAction a) => a.Size);
		File.WriteAllText(path, JsonSerializer.Serialize(diffManifest, jsonSerializerOptions));
		return changed;
		static string Norm(string p)
		{
			return p.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
		}
	}
}
