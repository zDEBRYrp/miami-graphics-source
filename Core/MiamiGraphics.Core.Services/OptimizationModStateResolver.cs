using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.Services.GunSounds;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class OptimizationModStateResolver
{
	private enum Fit
	{
		Match,
		Mismatch,
		Skipped
	}

	public const string PrimaryFlag = "opt_mod";

	internal static TimeSpan CoreTimeout { get; set; } = TimeSpan.FromSeconds(60.0);

	public static IReadOnlyDictionary<string, int?> Resolve(string gtaRoot, OptimizationCatalog catalog, IReadOnlyDictionary<string, string>? cleanSourceFor = null, Func<string, string>? archivePathFor = null, Func<string, string, string?>? reduxBaselineFor = null)
	{
		IReadOnlyDictionary<string, int?> readOnlyDictionary = ResolveCore(gtaRoot, catalog, cleanSourceFor, archivePathFor, reduxBaselineFor);
		if (readOnlyDictionary != null)
		{
			return readOnlyDictionary;
		}
		Dictionary<string, int?> dictionary = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
		List<OptimizationGroup> list = catalog.Groups.Where((OptimizationGroup g) => g.Methods.Contains("mod", StringComparer.OrdinalIgnoreCase)).ToList();
		if (list.Count == 0)
		{
			return dictionary;
		}
		Dictionary<string, List<string>> dictionary2 = (from e in list.SelectMany((OptimizationGroup g) => g.Options).SelectMany((OptimizationOption o) => o.FileEdits)
			where !e.IsPtfxCull && !e.IsInterior
			select e).GroupBy((OptimizationFileEdit e) => e.Archive, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, OptimizationFileEdit> g) => g.Key, (IGrouping<string, OptimizationFileEdit> g) => g.Select((OptimizationFileEdit e) => e.TargetPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), StringComparer.OrdinalIgnoreCase);
		Dictionary<string, Dictionary<string, string>> current = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> raw = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> opened = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		(HashSet<string> Wanted, Task<Dictionary<string, string?>> Task)? cleanPrefetch = PrefetchClean(cleanSourceFor, list);
		foreach (var (text2, list3) in dictionary2)
		{
			string text3 = archivePathFor?.Invoke(text2) ?? Path.Combine(gtaRoot, text2);
			if (!File.Exists(text3))
			{
				continue;
			}
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(text3);
				foreach (string item in list3)
				{
					string text4 = ModTextPatchBuilder.TryReadText(rageArchiveWrapper.Root, item);
					if (text4 != null)
					{
						raw[text2 + "|" + item] = text4;
						current[text2 + "|" + item] = ModTextPatchBuilder.ParseKeyValues(text4);
					}
				}
				opened.Add(text2);
			}
			catch
			{
			}
		}
		Dictionary<string, string[]> baselineCache = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
		ConcurrentDictionary<string, Fit> ptfxFit = new ConcurrentDictionary<string, Fit>(StringComparer.OrdinalIgnoreCase);
		ConcurrentDictionary<string, Lazy<PtfxEffectCuller.CullState>> inspected = new ConcurrentDictionary<string, Lazy<PtfxEffectCuller.CullState>>(StringComparer.Ordinal);
		OptimizationOption currentOption = null;
		Dictionary<string, List<string>> overlayCores = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
		foreach (OptimizationGroup item2 in list)
		{
			int? num = null;
			int num2 = 0;
			bool flag = false;
			foreach (OptimizationOption item3 in item2.Options.Where((OptimizationOption x) => x.FileEdits.Count > 0))
			{
				int num3 = 0;
				bool flag2 = false;
				currentOption = item3;
				foreach (OptimizationFileEdit item4 in item3.FileEdits.OrderBy((OptimizationFileEdit x) => x.IsPtfxCull ? 1 : 0).Concat(OverlayEdits(item3)))
				{
					if (!item4.IsInterior)
					{
						switch (Check(item4))
						{
						case Fit.Mismatch:
							flag2 = true;
							goto end_IL_03f4;
						case Fit.Match:
							num3++;
							break;
						}
					}
					continue;
					end_IL_03f4:
					break;
				}
				if (!flag2 && num3 != 0)
				{
					if (num3 > num2)
					{
						num = item3.Idx;
						num2 = num3;
						flag = false;
					}
					else if (num3 == num2)
					{
						flag = true;
					}
				}
			}
			dictionary[item2.Key] = (flag ? ((int?)null) : num);
		}
		return dictionary;
		Fit Check(OptimizationFileEdit e)
		{
			if (e.IsPtfxCull)
			{
				return PtfxFit(e);
			}
			if (!opened.Contains(e.Archive))
			{
				return Fit.Mismatch;
			}
			string key = e.Archive + "|" + e.TargetPath;
			if (!raw.TryGetValue(key, out string value))
			{
				return Fit.Skipped;
			}
			if (e.IsRegex)
			{
				(string, string)? tuple = OptimizationFileEdit.ParseRegexSpec(e.Value);
				if (!tuple.HasValue)
				{
					return Fit.Mismatch;
				}
				try
				{
					Regex regex = new Regex(tuple.Value.Item1, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(10.0));
					if (!regex.IsMatch(value))
					{
						return Fit.Skipped;
					}
					if (!string.Equals(regex.Replace(value, tuple.Value.Item2), value, StringComparison.Ordinal))
					{
						return Fit.Mismatch;
					}
				}
				catch
				{
					return Fit.Mismatch;
				}
				if (!IsBaseline(e, value))
				{
					return Fit.Match;
				}
				return Fit.Skipped;
			}
			if (e.IsWholeFile)
			{
				if (e.Key == "@replace")
				{
					if (!SameWeatherAware(e.TargetPath, value, e.Value))
					{
						return Fit.Mismatch;
					}
					return Fit.Match;
				}
				if (!IsBaseline(e, value))
				{
					return Fit.Mismatch;
				}
				return Fit.Match;
			}
			if (!current.TryGetValue(key, out Dictionary<string, string> value2) || !value2.TryGetValue(e.Key, out var value3))
			{
				return Fit.Skipped;
			}
			if (!SameValue(value3, e.Value))
			{
				return Fit.Mismatch;
			}
			return Fit.Match;
		}
		Fit ComputePtfxFit(OptimizationFileEdit e)
		{
			IReadOnlyList<string> names = PtfxEffectCuller.ParseNames(e.Value);
			if (names.Count != 0)
			{
				string work = Path.Combine(Path.GetTempPath(), "mg-ptfxstate-" + Guid.NewGuid().ToString("N"));
				string text5 = archivePathFor?.Invoke(e.Archive) ?? Path.Combine(gtaRoot, e.Archive);
				try
				{
					if (!File.Exists(text5))
					{
						return Fit.Mismatch;
					}
					byte[] bytes = PatchCustomizationSupport.ReadLiveFileBytes(text5, e.TargetPath);
					if (bytes == null)
					{
						return Fit.Skipped;
					}
					return inspected.GetOrAdd(Convert.ToHexString(SHA256.HashData(bytes)) + "|" + string.Join(",", names), (string _) => new Lazy<PtfxEffectCuller.CullState>(() => PtfxEffectCuller.Inspect(bytes, names, work))).Value switch
					{
						PtfxEffectCuller.CullState.Culled => Fit.Match, 
						PtfxEffectCuller.CullState.Absent => Fit.Skipped, 
						_ => Fit.Mismatch, 
					};
				}
				catch
				{
					return (PatchCustomizationSupport.ProbeLiveEntry(text5, e.TargetPath) != PatchCustomizationSupport.LiveEntry.NotRpf7) ? Fit.Mismatch : Fit.Skipped;
				}
				finally
				{
					try
					{
						if (Directory.Exists(work))
						{
							Directory.Delete(work, recursive: true);
						}
					}
					catch
					{
					}
				}
			}
			return Fit.Skipped;
		}
		bool IsBaseline(OptimizationFileEdit e, string a)
		{
			string text5 = e.Archive + "|" + e.TargetPath;
			if (!baselineCache.TryGetValue(text5, out string[] value))
			{
				string text6 = null;
				try
				{
					text6 = reduxBaselineFor?.Invoke(e.Archive, e.TargetPath);
				}
				catch
				{
				}
				string text7 = ((cleanPrefetch.HasValue && cleanPrefetch.Value.Wanted.Contains(text5)) ? cleanPrefetch.Value.Task.GetAwaiter().GetResult().GetValueOrDefault(text5) : ReadClean(cleanSourceFor, e.Archive, e.TargetPath));
				string text8 = ((text6 != null && WeatherVanillaRain.IsWeatherXml(e.TargetPath)) ? WeatherVanillaRain.Apply(text6, text7) : null);
				value = (baselineCache[text5] = new string[3] { text6, text8, text7 }.OfType<string>().ToArray());
			}
			return value.Any((string b) => SameWeatherAware(e.TargetPath, a, b));
		}
		IEnumerable<OptimizationFileEdit> OverlayEdits(OptimizationOption o)
		{
			foreach (IGrouping<string, OptimizationFileEdit> byArchive in o.FileEdits.Where((OptimizationFileEdit x) => x.IsPtfxCull).GroupBy((OptimizationFileEdit x) => x.Archive, StringComparer.OrdinalIgnoreCase))
			{
				if (!overlayCores.TryGetValue(byArchive.Key, out List<string> value))
				{
					string text5 = archivePathFor?.Invoke(byArchive.Key) ?? Path.Combine(gtaRoot, byArchive.Key);
					try
					{
						value = ((byArchive.Key.EndsWith("update.rpf", StringComparison.OrdinalIgnoreCase) && File.Exists(text5)) ? PtfxEffectCuller.OverlayCoreTargets(text5) : new List<string>());
					}
					catch
					{
						value = new List<string>();
					}
					overlayCores[byArchive.Key] = value;
				}
				if (value.Count != 0)
				{
					string names = string.Join(",", byArchive.SelectMany((OptimizationFileEdit x) => PtfxEffectCuller.ParseNames(x.Value)).Distinct(StringComparer.OrdinalIgnoreCase));
					OptimizationFileEdit first = byArchive.First();
					foreach (string core in value)
					{
						if (!byArchive.Any((OptimizationFileEdit x) => string.Equals(x.TargetPath, core, StringComparison.OrdinalIgnoreCase)))
						{
							yield return first with
							{
								TargetPath = core,
								Value = names
							};
						}
					}
				}
			}
		}
		static string PtfxAddr(OptimizationFileEdit x)
		{
			return x.Archive + "|" + x.TargetPath + "|" + x.Value;
		}
		Fit PtfxFit(OptimizationFileEdit e)
		{
			string key = PtfxAddr(e);
			if (ptfxFit.TryGetValue(key, out var value))
			{
				return value;
			}
			List<OptimizationFileEdit> list4 = currentOption?.FileEdits.Where((OptimizationFileEdit x) => x.IsPtfxCull).GroupBy(PtfxAddr, StringComparer.OrdinalIgnoreCase).Select((IGrouping<string, OptimizationFileEdit> g) => g.First())
				.Where((OptimizationFileEdit x) => !ptfxFit.ContainsKey(PtfxAddr(x)))
				.ToList();
			if (list4 != null && list4.Count > 1)
			{
				try
				{
					Parallel.ForEach(list4, new ParallelOptions
					{
						MaxDegreeOfParallelism = 3
					}, (OptimizationFileEdit x) =>
					{
						ptfxFit.GetOrAdd(PtfxAddr(x), (string _) => ComputePtfxFit(x));
					});
				}
				catch
				{
				}
			}
			return ptfxFit.GetOrAdd(key, (string _) => ComputePtfxFit(e));
		}
	}

	private static IReadOnlyDictionary<string, int?>? ResolveCore(string gtaRoot, OptimizationCatalog catalog, IReadOnlyDictionary<string, string>? cleanSourceFor, Func<string, string>? archivePathFor, Func<string, string, string?>? reduxBaselineFor)
	{
		List<OptimizationGroup> modGroups = catalog.Groups.Where((OptimizationGroup g) => g.Methods.Contains("mod", StringComparer.OrdinalIgnoreCase)).ToList();
		if (modGroups.Count == 0)
		{
			return null;
		}
		if (!TweaksCoreShadow.TryPrimary("opt_mod", "opt.mod_state", (string dir) =>
		{
			List<OptimizationFileEdit> source = modGroups.SelectMany((OptimizationGroup g) => g.Options).SelectMany((OptimizationOption o) => o.FileEdits).ToList();
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (string item in source.Select((OptimizationFileEdit e) => e.Archive).Distinct(StringComparer.OrdinalIgnoreCase))
			{
				string text = archivePathFor?.Invoke(item);
				if (text != null && !string.Equals(Path.GetFullPath(text), Path.GetFullPath(Path.Combine(gtaRoot, item)), StringComparison.OrdinalIgnoreCase))
				{
					dictionary[item] = text;
				}
			}
			List<Dictionary<string, string>> list = new List<Dictionary<string, string>>();
			if (reduxBaselineFor != null)
			{
				string text2 = Path.Combine(dir, "redux");
				Directory.CreateDirectory(text2);
				foreach (OptimizationFileEdit item2 in from g in source.Where((OptimizationFileEdit e) => e.IsRegex || e.Key == "@restore").GroupBy((OptimizationFileEdit e) => e.Archive + "|" + e.TargetPath, StringComparer.OrdinalIgnoreCase)
					select g.First())
				{
					string text3 = null;
					try
					{
						text3 = reduxBaselineFor(item2.Archive, item2.TargetPath);
					}
					catch
					{
					}
					if (text3 != null)
					{
						string text4 = Path.Combine(text2, list.Count + ".bin");
						File.WriteAllBytes(text4, Encoding.Latin1.GetBytes(text3));
						list.Add(new Dictionary<string, string>
						{
							["archive"] = item2.Archive,
							["target"] = item2.TargetPath,
							["file"] = text4
						});
					}
				}
			}
			string value2 = null;
			try
			{
				value2 = GunSoundKeys.FindKeysDir();
			}
			catch
			{
			}
			Dictionary<string, object> dictionary2 = new Dictionary<string, object>
			{
				["game"] = gtaRoot,
				["groups"] = modGroups.Select((OptimizationGroup g) => new Dictionary<string, object>
				{
					["key"] = g.Key,
					["enabled"] = g.Enabled,
					["options"] = g.Options.Select((OptimizationOption o) => new Dictionary<string, object>
					{
						["idx"] = o.Idx,
						["edits"] = o.FileEdits.Select((OptimizationFileEdit e) => new Dictionary<string, string>
						{
							["archive"] = e.Archive,
							["target"] = e.TargetPath,
							["key"] = e.Key,
							["value"] = e.Value
						}).ToArray()
					}).ToArray()
				}).ToArray()
			};
			IReadOnlyDictionary<string, string>? readOnlyDictionary = cleanSourceFor;
			dictionary2["clean"] = ((readOnlyDictionary != null) ? readOnlyDictionary.ToDictionary((KeyValuePair<string, string> kv) => kv.Key, (KeyValuePair<string, string> kv) => kv.Value) : null);
			dictionary2["live"] = ((dictionary.Count == 0) ? null : dictionary);
			dictionary2["redux"] = list.ToArray();
			dictionary2["keys"] = value2;
			return dictionary2;
		}, (JsonElement r, string _) =>
		{
			if (!r.TryGetProperty("state", out var value2) || value2.ValueKind != JsonValueKind.Array)
			{
				return ((bool Ok, IReadOnlyDictionary<string, int?> Value))(Ok: false, Value: null);
			}
			Dictionary<string, int?> res = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
			foreach (JsonElement item3 in value2.EnumerateArray())
			{
				string text = (item3.TryGetProperty("group", out var value3) ? value3.GetString() : null);
				if (text == null || !item3.TryGetProperty("option", out var value4))
				{
					return ((bool Ok, IReadOnlyDictionary<string, int?> Value))(Ok: false, Value: null);
				}
				if (value4.ValueKind == JsonValueKind.Null)
				{
					res[text] = null;
				}
				else
				{
					if (!value4.TryGetInt32(out var value5))
					{
						return ((bool Ok, IReadOnlyDictionary<string, int?> Value))(Ok: false, Value: null);
					}
					res[text] = value5;
				}
			}
			return ((bool Ok, IReadOnlyDictionary<string, int?> Value))((res.Count != modGroups.Count || modGroups.Any((OptimizationGroup g) => !res.ContainsKey(g.Key))) ? (Ok: false, Value: null) : (Ok: true, Value: res));
		}, out var value, "core.no_input", CoreTimeout))
		{
			return null;
		}
		return value;
	}

	public static bool UsesBaseline(OptimizationCatalog catalog, string archive, string targetPath)
	{
		return catalog.Groups.Where((OptimizationGroup g) => g.Methods.Contains("mod", StringComparer.OrdinalIgnoreCase)).SelectMany((OptimizationGroup g) => g.Options).SelectMany((OptimizationOption o) => o.FileEdits)
			.Any((OptimizationFileEdit e) => (e.IsRegex || e.Key == "@restore") && string.Equals(e.Archive, archive, StringComparison.OrdinalIgnoreCase) && string.Equals(e.TargetPath, targetPath, StringComparison.OrdinalIgnoreCase));
	}

	private static (HashSet<string> Wanted, Task<Dictionary<string, string?>> Task)? PrefetchClean(IReadOnlyDictionary<string, string>? cleanSourceFor, IEnumerable<OptimizationGroup> modGroups)
	{
		if (cleanSourceFor == null || cleanSourceFor.Count == 0)
		{
			return null;
		}
		List<IGrouping<string, OptimizationFileEdit>> byArchive = (from e in modGroups.SelectMany((OptimizationGroup g) => g.Options).SelectMany((OptimizationOption o) => o.FileEdits)
			where !e.IsPtfxCull && !e.IsInterior && (e.IsRegex || e.Key == "@restore") && cleanSourceFor.TryGetValue(e.Archive, out string value) && File.Exists(value)
			select e).GroupBy((OptimizationFileEdit e) => e.Archive, StringComparer.OrdinalIgnoreCase).ToList();
		if (byArchive.Count == 0)
		{
			return null;
		}
		HashSet<string> item = new HashSet<string>(byArchive.SelectMany((IGrouping<string, OptimizationFileEdit> g) => g.Select((OptimizationFileEdit e) => e.Archive + "|" + e.TargetPath)), StringComparer.OrdinalIgnoreCase);
		Task<Dictionary<string, string>> item2 = Task.Run(() =>
		{
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (IGrouping<string, OptimizationFileEdit> item3 in byArchive)
			{
				List<string> list = item3.Select((OptimizationFileEdit e) => e.TargetPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
				try
				{
					using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(cleanSourceFor[item3.Key]);
					foreach (string item4 in list)
					{
						try
						{
							dictionary[item3.Key + "|" + item4] = ModTextPatchBuilder.TryReadText(rageArchiveWrapper.Root, item4);
						}
						catch
						{
							dictionary[item3.Key + "|" + item4] = null;
						}
					}
				}
				catch
				{
					foreach (string item5 in list)
					{
						dictionary[item3.Key + "|" + item5] = null;
					}
				}
			}
			return dictionary;
		});
		return (item, item2);
	}

	public static string InputsKey(string gtaRoot, OptimizationCatalog catalog, IReadOnlyDictionary<string, string>? cleanSourceFor, Func<string, string>? archivePathFor, Func<string, string, string?>? reduxBaselineFor)
	{
		StringBuilder stringBuilder = new StringBuilder();
		List<(string, int, OptimizationFileEdit)> list = new List<(string, int, OptimizationFileEdit)>();
		foreach (OptimizationGroup item in catalog.Groups.Where((OptimizationGroup g) => g.Methods.Contains("mod", StringComparer.OrdinalIgnoreCase)))
		{
			foreach (OptimizationOption option in item.Options)
			{
				foreach (OptimizationFileEdit fileEdit in option.FileEdits)
				{
					list.Add((item.Key, option.Idx, fileEdit));
				}
			}
		}
		foreach (var (value, value2, optimizationFileEdit) in list)
		{
			stringBuilder.Append(value).Append('\u0001').Append(value2)
				.Append('\u0001')
				.Append(optimizationFileEdit.Archive)
				.Append('\u0001')
				.Append(optimizationFileEdit.TargetPath)
				.Append('\u0001')
				.Append(optimizationFileEdit.Key)
				.Append('\u0001')
				.Append(optimizationFileEdit.Value)
				.Append('\n');
		}
		foreach (string item2 in list.Select(((string Group, int Idx, OptimizationFileEdit Edit) x) => x.Edit.Archive).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
		{
			Stamp(stringBuilder, archivePathFor?.Invoke(item2) ?? Path.Combine(gtaRoot, item2));
			if (cleanSourceFor != null && cleanSourceFor.TryGetValue(item2, out string value3))
			{
				Stamp(stringBuilder, value3);
			}
		}
		if (reduxBaselineFor != null)
		{
			foreach (var item3 in from x in (from e in list.Select(((string Group, int Idx, OptimizationFileEdit Edit) x) => x.Edit)
					where e.IsRegex || e.Key == "@restore"
					select (Archive: e.Archive, TargetPath: e.TargetPath)).Distinct()
				orderby x.Archive, x.TargetPath
				select x)
			{
				string text = null;
				try
				{
					text = reduxBaselineFor(item3.Archive, item3.TargetPath);
				}
				catch
				{
				}
				stringBuilder.Append(item3.Archive).Append('|').Append(item3.TargetPath)
					.Append('|')
					.Append((text == null) ? "-" : (text.Length + ":" + Convert.ToHexString(SHA256.HashData(Encoding.Latin1.GetBytes(text)))))
					.Append('\n');
			}
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString())));
		static void Stamp(StringBuilder s, string path)
		{
			try
			{
				FileInfo fileInfo = new FileInfo(path);
				if (fileInfo.Exists)
				{
					s.Append(path).Append('|').Append(fileInfo.Length)
						.Append('|')
						.Append(fileInfo.LastWriteTimeUtc.Ticks)
						.Append('\n');
				}
				else
				{
					s.Append(path).Append("|нет\n");
				}
			}
			catch
			{
				s.Append(path).Append("|?\n");
			}
		}
	}

	private static string? ReadClean(IReadOnlyDictionary<string, string>? cleanSourceFor, string archive, string targetPath)
	{
		if (cleanSourceFor == null || !cleanSourceFor.TryGetValue(archive, out string value) || !File.Exists(value))
		{
			return null;
		}
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(value);
			return ModTextPatchBuilder.TryReadText(rageArchiveWrapper.Root, targetPath);
		}
		catch
		{
			return null;
		}
	}

	private static bool SameWeatherAware(string target, string a, string b)
	{
		if (!WeatherVanillaRain.IsWeatherXml(target))
		{
			return SameContent(a, b);
		}
		return SameContent(OtherTweaksRules.WithoutLightning(a), OtherTweaksRules.WithoutLightning(b));
	}

	private static bool SameContent(string a, string b)
	{
		return string.Equals(Squeeze(a), Squeeze(b), StringComparison.Ordinal);
		static string Squeeze(string s)
		{
			StringBuilder stringBuilder = new StringBuilder(s.Length);
			foreach (char c in s)
			{
				if (!char.IsWhiteSpace(c) && c != '\ufeff')
				{
					stringBuilder.Append(c);
				}
			}
			return stringBuilder.ToString();
		}
	}

	private static bool SameValue(string a, string b)
	{
		if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var result2))
		{
			return Math.Abs(result - result2) < 1E-06;
		}
		return false;
	}
}
