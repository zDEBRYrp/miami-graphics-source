using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services.Sky;

public static class TimecycleStudioPlan
{
	public sealed record Result(List<KeyValuePair<string, byte[]>> Files, List<string> Notes, bool ByCore);

	public enum Installed
	{
		None,
		Intact,
		Covered
	}

	public const string PrimaryFlag = "sky_studio";

	public static readonly IReadOnlyList<string> SkyExtraPaths = new string[3] { "common/data/clouds.xml", "common/data/cloudkeyframes.xml", "x64/textures/skydome.ytd" };

	public static List<string> Targets(IEnumerable<string>? journalPaths)
	{
		return TimecycleProBase.Paths(TimecycleProBase.ParticleFiles).Concat(SkyExtraPaths).Concat(journalPaths ?? Enumerable.Empty<string>())
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();
	}

	public static Installed StateOf(IReadOnlyDictionary<string, string> written, IReadOnlyDictionary<string, byte[]> live)
	{
		if (written.Count == 0)
		{
			return Installed.None;
		}
		if (!written.All((KeyValuePair<string, string> kv) => live.TryGetValue(kv.Key, out byte[] value) && string.Equals(TweaksCoreShadow.Sha(value), kv.Value, StringComparison.OrdinalIgnoreCase)))
		{
			return Installed.Covered;
		}
		return Installed.Intact;
	}

	public static Result Build(string? tcJson, string? vsJson, IReadOnlyList<string> targets, IReadOnlyDictionary<string, byte[]> live, Func<string, byte[]?> baseOf, Func<string, bool> isOurs, bool vanillaBase)
	{
		Result result = Core(tcJson, vsJson, targets, live, baseOf, isOurs, vanillaBase);
		if ((object)result != null)
		{
			return result;
		}
		return BuildMg(tcJson, vsJson, targets, live, baseOf, isOurs, vanillaBase);
	}

	private static Result? Core(string? tcJson, string? vsJson, IReadOnlyList<string> targets, IReadOnlyDictionary<string, byte[]> live, Func<string, byte[]?> baseOf, Func<string, bool> isOurs, bool vanillaBase)
	{
		Dictionary<string, string> known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (string target in targets)
		{
			known[Norm(target)] = Norm(target);
		}
		if (!TweaksCoreShadow.TryPrimary("sky_studio", "sky.studio_apply", (string dir) =>
		{
			string text = Path.Combine(dir, "base");
			string text2 = Path.Combine(dir, "live");
			foreach (string target2 in targets)
			{
				string text3 = Norm(target2);
				byte[] array = baseOf(text3);
				if (array != null)
				{
					PutAt(text, text3, array);
				}
				if (live.TryGetValue(target2, out byte[] value2))
				{
					PutAt(text2, text3, value2);
				}
			}
			Directory.CreateDirectory(text);
			Directory.CreateDirectory(text2);
			return new Dictionary<string, object>
			{
				["tc"] = (string.IsNullOrWhiteSpace(tcJson) ? null : tcJson),
				["vs"] = (string.IsNullOrWhiteSpace(vsJson) ? null : vsJson),
				["base_dir"] = text,
				["out_dir"] = Path.Combine(dir, "out"),
				["live_dir"] = text2,
				["journal"] = targets.Select(Norm).ToArray(),
				["ours"] = targets.Select(Norm).Where(isOurs).ToArray(),
				["vanilla_base"] = vanillaBase
			};
		}, (JsonElement r, string dir) =>
		{
			if (!r.TryGetProperty("files", out var value2) || value2.ValueKind != JsonValueKind.Array)
			{
				return ((bool Ok, Result Value))(Ok: false, Value: null);
			}
			List<KeyValuePair<string, byte[]>> list = new List<KeyValuePair<string, byte[]>>();
			foreach (JsonElement item in value2.EnumerateArray())
			{
				string text = Norm(item.GetProperty("path").GetString() ?? "");
				string text2 = ((item.TryGetProperty("restore", out var value3) && value3.ValueKind == JsonValueKind.True) ? (known.GetValueOrDefault(text) ?? text) : text.ToLowerInvariant());
				string text3 = item.GetProperty("out").GetString();
				if (text2.Length == 0 || text3 == null || !File.Exists(text3))
				{
					return ((bool Ok, Result Value))(Ok: false, Value: null);
				}
				byte[] array = File.ReadAllBytes(text3);
				if (!string.Equals(item.GetProperty("sha256").GetString(), TweaksCoreShadow.Sha(array), StringComparison.OrdinalIgnoreCase))
				{
					return ((bool Ok, Result Value))(Ok: false, Value: null);
				}
				list.Add(new KeyValuePair<string, byte[]>(text2, array));
			}
			List<string> notes = ((r.TryGetProperty("notes", out var value4) && value4.ValueKind == JsonValueKind.Array) ? (from x in value4.EnumerateArray()
				select (x.ValueKind != JsonValueKind.String) ? x.GetRawText() : x.GetString()).ToList() : new List<string>());
			return (Ok: true, Value: new Result(list, notes, ByCore: true));
		}, out var value))
		{
			return null;
		}
		return value;
	}

	public static string ProBaseJson(Func<string, byte[]?> read, string source)
	{
		List<string> paths = TimecycleProBase.Paths(TimecycleProBase.ParticleFiles).ToList();
		Dictionary<string, byte[]?> cache = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		if (TweaksCoreShadow.TryPrimary("sky_studio", "sky.studio_base", (string dir) =>
		{
			string text = Path.Combine(dir, "files");
			Directory.CreateDirectory(text);
			foreach (string item in paths)
			{
				byte[] array = Read(item);
				if (array != null)
				{
					PutAt(text, item, array);
				}
			}
			return new Dictionary<string, object>
			{
				["dir"] = text,
				["source"] = source,
				["out"] = Path.Combine(dir, "base.json")
			};
		}, (JsonElement r, string dir) =>
		{
			string path = Path.Combine(dir, "base.json");
			if (!File.Exists(path))
			{
				return ((bool Ok, string Value))(Ok: false, Value: null);
			}
			string text = File.ReadAllText(path);
			using JsonDocument jsonDocument = JsonDocument.Parse(text);
			return (jsonDocument.RootElement.ValueKind == JsonValueKind.Object) ? (Ok: true, Value: text) : (Ok: false, Value: null);
		}, out var value) && value != null)
		{
			return value;
		}
		return TimecycleProBase.BuildJson(Read, source);
		byte[]? Read(string p)
		{
			if (!cache.TryGetValue(p, out byte[] value2))
			{
				return cache[p] = read(p);
			}
			return value2;
		}
	}

	internal static Result BuildMg(string? tcJson, string? vsJson, IReadOnlyList<string> targets, IReadOnlyDictionary<string, byte[]> live, Func<string, byte[]?> baseOf, Func<string, bool> isOurs, bool vanillaBase)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_tc_studio_" + Guid.NewGuid().ToString("N"));
		List<KeyValuePair<string, byte[]>> list = new List<KeyValuePair<string, byte[]>>();
		List<string> list2 = new List<string>();
		try
		{
			Directory.CreateDirectory(Path.Combine(text, "patch_files"));
			File.WriteAllText(Path.Combine(text, "manifest.json"), "{\"Actions\":[]}");
			if (!string.IsNullOrWhiteSpace(tcJson))
			{
				IReadOnlyList<TimecycleEditApplier.Op> ops = TimecycleEditApplier.Parse(tcJson);
				int value = TimecycleEditApplier.ApplyToPatch(text, ops, BaseOf);
				string text2 = TimecycleEditApplier.ParseWeatherLock(tcJson);
				IReadOnlyList<string> readOnlyList = TimecycleEditApplier.ParseWeatherOff(tcJson);
				int value2 = ((text2 != null) ? TimecycleEditApplier.ApplyWeatherLock(text, text2, BaseOf) : ((readOnlyList.Count > 0) ? TimecycleEditApplier.ApplyWeatherLock(text, "w_extrasunny", BaseOf, readOnlyList) : 0));
				list2.Add($"строк {value}, погод под образец {value2}");
				SkyExtrasApplier.Extras extras = SkyExtrasApplier.Parse(tcJson);
				if ((object)extras != null)
				{
					list2.AddRange(SkyExtrasApplier.ApplyToPatch(text, extras, BaseOf));
				}
				GameXmlEditApplier.Edits edits = GameXmlEditApplier.Parse(tcJson);
				if (edits.Any)
				{
					list2.AddRange(GameXmlEditApplier.ApplyToPatch(text, edits, BaseOf));
				}
			}
			if (!string.IsNullOrWhiteSpace(vsJson))
			{
				IReadOnlyList<VisualSettingsEditApplier.Op> ops2 = VisualSettingsEditApplier.Parse(vsJson);
				int value3 = VisualSettingsEditApplier.ApplyToPatch(text, ops2, BaseOf);
				list2.Add($"visualsettings: строк {value3}");
			}
			using (JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(text, "manifest.json"))))
			{
				foreach (JsonElement item in jsonDocument.RootElement.GetProperty("Actions").EnumerateArray())
				{
					string text3 = (item.TryGetProperty("TargetPath", out var value4) ? value4.GetString() : null)?.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
					string text4 = (item.TryGetProperty("SourcePath", out var value5) ? value5.GetString() : null);
					if (text3 != null && text4 != null)
					{
						string path = Path.Combine(text, text4.Replace('/', '\\'));
						if (File.Exists(path))
						{
							list.Add(new KeyValuePair<string, byte[]>(text3, File.ReadAllBytes(path)));
						}
					}
				}
			}
			HashSet<string> hashSet = new HashSet<string>(list.Select((KeyValuePair<string, byte[]> r) => r.Key), StringComparer.OrdinalIgnoreCase);
			foreach (string target in targets)
			{
				if (hashSet.Contains(target))
				{
					continue;
				}
				bool flag = isOurs(target);
				bool flag2 = vanillaBase && (target.StartsWith("common/data/timecycle/w_") || SkyExtraPaths.Contains(target, StringComparer.OrdinalIgnoreCase));
				if (flag || flag2)
				{
					byte[] array = BaseOf(target);
					if (array != null && (!live.TryGetValue(target, out byte[] value6) || !value6.AsSpan().SequenceEqual(array)) && (live.ContainsKey(target) || flag))
					{
						list.Add(new KeyValuePair<string, byte[]>(target, array));
					}
				}
			}
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
		return new Result(list, list2, ByCore: false);
		byte[]? BaseOf(string p)
		{
			return baseOf(p.Replace('\\', '/').TrimStart('/').ToLowerInvariant());
		}
	}

	private static string Norm(string p)
	{
		return p.Replace('\\', '/').TrimStart('/');
	}

	private static void PutAt(string root, string path, byte[] bytes)
	{
		string fullPath = Path.GetFullPath(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)));
		if (fullPath.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase))
		{
			Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
			File.WriteAllBytes(fullPath, bytes);
		}
	}
}
