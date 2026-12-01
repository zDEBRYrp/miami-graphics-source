using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services;

public static class TimecycleSwapReset
{
	public const string PrimaryFlag = "tc_swap";

	private static readonly JsonSerializerOptions MapJson = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true
	};

	public static bool IsShared(string path)
	{
		string text = Norm(path);
		if (!TimecycleModsMerger.IsModsFile(Path.GetFileName(text)) && !text.EndsWith("common/data/visualsettings.dat", StringComparison.OrdinalIgnoreCase))
		{
			return text.EndsWith("x64/textures/graphics.ytd", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static Dictionary<string, byte[]> ReadDonorFiles(string donorRoot)
	{
		Dictionary<string, byte[]> dictionary = ReadDonorFilesMg(donorRoot);
		TweaksCoreShadow.RememberDonorRoot(dictionary, donorRoot);
		return dictionary;
	}

	private static Dictionary<string, byte[]> ReadDonorFilesMg(string donorRoot)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		string componentRoot = Path.Combine(donorRoot, "components", "timecycle");
		if (!Directory.Exists(componentRoot))
		{
			return dictionary;
		}
		List<string> list = new List<string>();
		try
		{
			string path = Path.Combine(donorRoot, "component_map.json");
			if (File.Exists(path))
			{
				ResolvedComponentMap resolvedComponentMap = JsonSerializer.Deserialize<ResolvedComponentMap>(File.ReadAllText(path), MapJson);
				if (resolvedComponentMap != null && resolvedComponentMap.Components != null && resolvedComponentMap.Components.TryGetValue("timecycle", out ComponentInfo value) && value != null && value.IsFound)
				{
					List<string> internalPaths = value.InternalPaths;
					if (internalPaths != null && internalPaths.Count > 0)
					{
						list = value.InternalPaths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
					}
				}
			}
		}
		catch
		{
		}
		string[] files = Directory.GetFiles(componentRoot, "*", SearchOption.AllDirectories);
		if (list.Count == 0)
		{
			list = files.Select((string f) => Path.GetRelativePath(componentRoot, f).Replace('\\', '/')).ToList();
		}
		ILookup<string, string> lookup = files.ToLookup((string f) => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase);
		foreach (string item in list)
		{
			string fileName = Path.GetFileName(item.Replace('/', '\\'));
			if (string.IsNullOrWhiteSpace(fileName) || TimecycleModsMerger.IsModsFile(fileName))
			{
				continue;
			}
			string text = lookup[fileName].FirstOrDefault();
			if (text == null)
			{
				string text2 = Path.Combine(componentRoot, item.Replace('/', '\\'));
				if (File.Exists(text2))
				{
					text = text2;
				}
			}
			if (text != null)
			{
				dictionary[Norm(item)] = File.ReadAllBytes(text);
			}
		}
		return dictionary;
	}

	public static List<KeyValuePair<string, byte[]>> Plan(IReadOnlyDictionary<string, byte[]> prevDonorFiles, Func<string, byte[]?> live, Func<string, byte[]?> stock, IEnumerable<string>? newDonorPaths = null)
	{
		List<string> newDonorPaths2 = newDonorPaths?.ToList();
		List<KeyValuePair<string, byte[]>> list = TweaksCoreShadow.SwapPlanPrimary(prevDonorFiles, live, stock, newDonorPaths2);
		if (list != null)
		{
			return list;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		List<KeyValuePair<string, byte[]>> list2 = PlanMg(prevDonorFiles, live, stock, newDonorPaths2);
		TweaksCoreShadow.SwapPlan(prevDonorFiles, live, stock, newDonorPaths2, list2, stopwatch.ElapsedMilliseconds);
		return list2;
	}

	public static Func<string, byte[]?> OverReduxOriginal(IReadOnlyDictionary<string, byte[]> reduxFiles, ICollection<string> reduxTouched, IReadOnlyDictionary<string, byte[]> stock)
	{
		return (string path) =>
		{
			string text = Norm(path);
			if (reduxFiles.TryGetValue(text, out byte[] value))
			{
				return value;
			}
			if (reduxTouched.Contains(text))
			{
				return (byte[]?)null;
			}
			byte[] value2;
			return (!stock.TryGetValue(text, out value2)) ? null : value2;
		};
	}

	public static List<KeyValuePair<string, byte[]>> PlanExtra(IReadOnlyDictionary<string, byte[]> prevExtraFiles, Func<string, byte[]?> live, Func<string, byte[]?> original)
	{
		return PlanMg(prevExtraFiles, live, original, null);
	}

	private static List<KeyValuePair<string, byte[]>> PlanMg(IReadOnlyDictionary<string, byte[]> prevDonorFiles, Func<string, byte[]?> live, Func<string, byte[]?> stock, IEnumerable<string>? newDonorPaths)
	{
		HashSet<string> hashSet = new HashSet<string>((newDonorPaths ?? Array.Empty<string>()).Select(Norm), StringComparer.OrdinalIgnoreCase);
		List<KeyValuePair<string, byte[]>> list = new List<KeyValuePair<string, byte[]>>();
		foreach (var (p, array2) in prevDonorFiles.OrderBy((KeyValuePair<string, byte[]> kv) => kv.Key, StringComparer.OrdinalIgnoreCase))
		{
			string text2 = Norm(p);
			if (hashSet.Contains(text2) || IsShared(text2))
			{
				continue;
			}
			byte[] array3 = live(text2);
			if (array3 != null && array3.AsSpan().SequenceEqual(array2))
			{
				byte[] array4 = stock(text2);
				if (array4 != null && !array4.AsSpan().SequenceEqual(array3))
				{
					list.Add(new KeyValuePair<string, byte[]>(text2, array4));
				}
			}
		}
		return list;
	}

	public static Dictionary<string, byte[]> ReadStock(string? cleanUpdateRpf, string? gtaRoot, IEnumerable<string> paths)
	{
		List<string> list = paths.Select(Norm).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		Dictionary<string, byte[]> result = ((!string.IsNullOrWhiteSpace(cleanUpdateRpf) && File.Exists(cleanUpdateRpf)) ? PatchCustomizationSupport.ExtractManyFromArchive(cleanUpdateRpf, list) : new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase));
		if (string.IsNullOrWhiteSpace(gtaRoot))
		{
			return result;
		}
		List<string> list2 = list.Where((string p) => !result.ContainsKey(p) && p.StartsWith("common/", StringComparison.OrdinalIgnoreCase)).ToList();
		if (list2.Count > 0)
		{
			Dictionary<string, byte[]> dictionary = PatchCustomizationSupport.ExtractManyFromArchive(Path.Combine(gtaRoot, "common.rpf"), list2.Select((string p) =>
			{
				int length2 = "common/".Length;
				return p.Substring(length2, p.Length - length2);
			}));
			foreach (string item in list2)
			{
				string text = item;
				int length = "common/".Length;
				if (dictionary.TryGetValue(text.Substring(length, text.Length - length), out var value))
				{
					result[item] = value;
				}
			}
		}
		string text2 = Path.Combine(gtaRoot, "x64a.rpf");
		List<string> list3 = list.Where((string p) => !result.ContainsKey(p) && p.StartsWith("x64/", StringComparison.OrdinalIgnoreCase)).ToList();
		if (list3.Count > 0 && File.Exists(text2))
		{
			Dictionary<string, byte[]> dictionary2 = PatchCustomizationSupport.ExtractManyFromArchive(text2, list3.Select((string p) =>
			{
				int length2 = "x64/".Length;
				return p.Substring(length2, p.Length - length2);
			}));
			foreach (string item2 in list3)
			{
				string text = item2;
				int length = "x64/".Length;
				if (dictionary2.TryGetValue(text.Substring(length, text.Length - length), out var value2))
				{
					result[item2] = value2;
				}
			}
		}
		return result;
	}

	private static string Norm(string p)
	{
		return (p ?? "").Replace('\\', '/').TrimStart('/');
	}
}
