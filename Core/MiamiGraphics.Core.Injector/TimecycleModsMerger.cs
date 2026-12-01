using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Injector;

public static class TimecycleModsMerger
{
	private static readonly Regex ModifierBlock = new Regex("<modifier\\s+name=\"(?<name>[^\"]+)\"[^>]*?(?:/>|>[\\s\\S]*?</modifier>)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public static bool IsModsFile(string fileName)
	{
		return Regex.IsMatch(fileName, "^timecycle_mods_.*\\.xml$", RegexOptions.IgnoreCase);
	}

	public static Dictionary<string, string> CollectDonorModifierBlocks(string donorComponentRoot)
	{
		Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		if (!Directory.Exists(donorComponentRoot))
		{
			return result;
		}
		IOrderedEnumerable<string> orderedEnumerable = (from p in Directory.GetFiles(donorComponentRoot, "*.xml", SearchOption.AllDirectories)
			where IsModsFile(Path.GetFileName(p))
			select p).OrderBy((string p) => p, StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		foreach (string item in orderedEnumerable)
		{
			try
			{
				list.Add(ReadAllTextPreserving(item, out var _));
			}
			catch
			{
			}
		}
		return CollectModifierBlocks(list);
	}

	public static Dictionary<string, string> CollectModifierBlocks(IEnumerable<string> modsXmlTexts)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (string modsXmlText in modsXmlTexts)
		{
			foreach (Match item in ModifierBlock.Matches(modsXmlText))
			{
				string value = item.Groups["name"].Value;
				if (!dictionary.ContainsKey(value))
				{
					dictionary[value] = item.Value;
				}
			}
		}
		return dictionary;
	}

	public static string? MergeModsXml(string baseXml, IReadOnlyDictionary<string, string> donorBlocksByName, out int replacedCount, out string? error)
	{
		replacedCount = 0;
		error = null;
		List<string> list = (from m in ModifierBlock.Matches(baseXml)
			select m.Groups["name"].Value).ToList();
		if (list.Count == 0)
		{
			error = Loc.T("error.timecycleMerge.noModifiers");
			return null;
		}
		int replaced = 0;
		string text = ModifierBlock.Replace(baseXml, (Match m) =>
		{
			string value = m.Groups["name"].Value;
			if (donorBlocksByName.TryGetValue(value, out string value2))
			{
				replaced++;
				return value2;
			}
			return m.Value;
		});
		replacedCount = replaced;
		if (replaced == 0)
		{
			return null;
		}
		List<string> list2 = (from m in ModifierBlock.Matches(text)
			select m.Groups["name"].Value).ToList();
		if (!list2.SequenceEqual(list, StringComparer.Ordinal))
		{
			error = Loc.T("error.timecycleMerge.postCheckFailed", ("count", list.Count), ("count2", list2.Count));
			return null;
		}
		return text;
	}

	public static string ReadAllTextPreserving(string path, out bool hadBom)
	{
		byte[] array = File.ReadAllBytes(path);
		hadBom = array.Length >= 3 && array[0] == 239 && array[1] == 187 && array[2] == 191;
		return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(hadBom ? array.AsSpan(3).ToArray() : array);
	}

	public static void WriteAllTextPreserving(string path, string text, bool hadBom)
	{
		File.WriteAllText(path, text, new UTF8Encoding(hadBom));
	}
}
