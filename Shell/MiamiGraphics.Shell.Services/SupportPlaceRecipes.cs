using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Shell.Services;

internal static class SupportPlaceRecipes
{
	public sealed record Item(string Src, string ZipDir, long Size);

	public sealed record Plan(IReadOnlyList<Item> Files, string Manifest, IReadOnlyList<string> Skipped);

	public const long DefaultAssetBudget = 6291456L;

	public const long StateMax = 8388608L;

	private static readonly string[] AssetExts = new string[4] { "mesh", "png", "jpg", "webp" };

	private static readonly Regex IdRx = new Regex("(?<![0-9a-f])[0-9a-f]{64}(?![0-9a-f])", RegexOptions.Compiled);

	public static Plan Collect(string mgRoot, string sect, bool withAssets, long assetBudget = 6291456L)
	{
		List<Item> list = new List<Item>();
		List<string> list2 = new List<string>();
		string text = Path.Combine(mgRoot, "arena_works");
		string text2 = sect + "\\arena_works";
		List<FileInfo> list3 = new List<FileInfo>();
		try
		{
			if (Directory.Exists(text))
			{
				list3 = (from p in Directory.GetFiles(text, "*state.json")
					select new FileInfo(p) into f
					where f.Name.Equals("state.json", StringComparison.OrdinalIgnoreCase) || f.Name.EndsWith("_state.json", StringComparison.OrdinalIgnoreCase)
					select f).OrderBy((FileInfo f) => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
			}
		}
		catch
		{
		}
		Dictionary<string, List<string>> dictionary = new Dictionary<string, List<string>>(StringComparer.Ordinal);
		foreach (FileInfo item6 in list3)
		{
			if (item6.Length > 8388608)
			{
				list2.Add($"{text2}\\{item6.Name} {item6.Length / 1024:N0} KB (больше {8L} МБ)");
				continue;
			}
			list.Add(new Item(item6.FullName, text2, item6.Length));
			string input;
			try
			{
				input = ReadShared(item6.FullName);
			}
			catch
			{
				continue;
			}
			foreach (Match item7 in IdRx.Matches(input))
			{
				if (!dictionary.TryGetValue(item7.Value, out var value))
				{
					value = (dictionary[item7.Value] = new List<string>());
				}
				if (!value.Contains(item6.Name))
				{
					value.Add(item6.Name);
				}
			}
		}
		(string, string, string)[] array = new (string, string, string)[2]
		{
			(text, "majestic_dlc.json", text2),
			(mgRoot, "prebuild.json", sect)
		};
		for (int num = 0; num < array.Length; num++)
		{
			(string, string, string) tuple = array[num];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			string item3 = tuple.Item3;
			FileInfo fileInfo = new FileInfo(Path.Combine(item, item2));
			if (fileInfo.Exists && fileInfo.Length <= 8388608)
			{
				list.Add(new Item(fileInfo.FullName, item3, fileInfo.Length));
			}
		}
		string path = Path.Combine(text, "img");
		List<(string, FileInfo)> list5 = new List<(string, FileInfo)>();
		foreach (string item8 in dictionary.Keys.OrderBy((string x) => x, StringComparer.Ordinal))
		{
			FileInfo item4 = null;
			string[] assetExts = AssetExts;
			foreach (string text3 in assetExts)
			{
				FileInfo fileInfo2 = new FileInfo(Path.Combine(path, item8 + "." + text3));
				if (fileInfo2.Exists)
				{
					item4 = fileInfo2;
					break;
				}
			}
			list5.Add((item8, item4));
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		if (withAssets)
		{
			long num2 = 0L;
			foreach (var (item5, fileInfo3) in list5.Where(((string Id, FileInfo File) x) => x.File != null).OrderBy(((string Id, FileInfo File) x) => (!x.File.Extension.Equals(".mesh", StringComparison.OrdinalIgnoreCase)) ? 1 : 0).ThenBy(((string Id, FileInfo File) x) => x.File.Length))
			{
				if (num2 + fileInfo3.Length <= assetBudget)
				{
					num2 += fileInfo3.Length;
					hashSet.Add(item5);
					list.Add(new Item(fileInfo3.FullName, text2 + "\\img", fileInfo3.Length));
				}
			}
		}
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("Файлы рецептов мест (arena_works\\img): ").Append(list5.Count).Append(", на диске ")
			.Append(Enumerable.Count(list5, ((string Id, FileInfo File) x) => x.File != null))
			.Append(", в архиве ")
			.Append(hashSet.Count)
			.Append(withAssets ? $" (бюджет {assetBudget >> 20} МБ, сетки .mesh первыми)" : " (без файлов: архив больше потолка)")
			.Append("\r\n");
		foreach (var (text4, fileInfo4) in list5)
		{
			stringBuilder.Append((fileInfo4 == null) ? (text4 + "  НЕТ НА ДИСКЕ") : $"{fileInfo4.Name}  {fileInfo4.Length:N0} б  {(hashSet.Contains(text4) ? "в архиве" : "не вложен")}").Append("  <- ").Append(string.Join(", ", dictionary[text4]))
				.Append("\r\n");
		}
		return new Plan(list, stringBuilder.ToString(), list2);
	}

	private static string ReadShared(string path)
	{
		using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		using StreamReader streamReader = new StreamReader(stream);
		return streamReader.ReadToEnd();
	}
}
