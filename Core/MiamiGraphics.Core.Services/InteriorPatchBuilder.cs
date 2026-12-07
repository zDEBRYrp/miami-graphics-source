using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public static class InteriorPatchBuilder
{
	public sealed record Result(bool Success, string? ErrorMessage, string? PatchDirectory, IReadOnlyList<string> Changed, IReadOnlyList<string> Skipped);

	public const string MountPath = "x64/data/cdimages/moviesubs.rpf";

	public static Result Build(string gtaRoot, string workDir, IReadOnlyList<string>? ytyps = null, string? namesCachePath = null, string? vanillaCacheDir = null)
	{
		List<string> list = new List<string>();
		List<string> list2 = new List<string>();
		IReadOnlyList<string> readOnlyList = ytyps ?? InteriorClutterDetector.DefaultYtyps;
		Directory.CreateDirectory(workDir);
		string path = Path.Combine(workDir, "patch_files");
		List<PatchAction> list3 = new List<PatchAction>();
		Dictionary<string, byte[]> dictionary = InteriorVanillaSource.Find(gtaRoot, readOnlyList, vanillaCacheDir);
		foreach (string item in readOnlyList)
		{
			byte[] array = (dictionary.TryGetValue(item, out var value) ? value : null);
			if (array == null)
			{
				list2.Add(item + ": ванильного файла нет в архивах игры");
				continue;
			}
			IReadOnlyList<uint> readOnlyList2 = InteriorClutterStripper.HashesOf(array);
			if (readOnlyList2.Count == 0)
			{
				list2.Add(item + ": интерьер пуст либо не разобрался");
				continue;
			}
			IReadOnlyDictionary<uint, string> names = InteriorNameResolver.Resolve(gtaRoot, readOnlyList2, namesCachePath);
			InteriorClutterStripper.Result result = InteriorClutterStripper.Strip(array, names);
			if (result.Data == null)
			{
				list2.Add(item + ": " + result.ErrorMessage);
				continue;
			}
			string text = "x64/data/cdimages/moviesubs.rpf/" + item;
			string path2 = Path.Combine(path, text.Replace('/', Path.DirectorySeparatorChar));
			Directory.CreateDirectory(Path.GetDirectoryName(path2));
			File.WriteAllBytes(path2, result.Data);
			list3.Add(new PatchAction
			{
				Type = ActionType.Import,
				TargetPath = text,
				SourcePath = "patch_files/" + text,
				Size = result.Data.Length,
				Sha256 = Convert.ToHexString(SHA256.HashData(result.Data)).ToLowerInvariant(),
				IsWholeReplaceNestedRpf = false
			});
			int value2 = Enumerable.Count(readOnlyList2, (uint h) => names.ContainsKey(h));
			list.Add($"{item}: объектов {result.Before} -> {result.After}, имён развёрнуто {value2}/{readOnlyList2.Count}");
		}
		if (list3.Count == 0)
		{
			return new Result(Success: true, null, null, list, list2);
		}
		DiffManifest value3 = new DiffManifest
		{
			ReduxName = "interiors",
			ParsedAt = DateTime.UtcNow,
			TotalPatchSize = list3.Sum((PatchAction a) => a.Size),
			Actions = list3
		};
		File.WriteAllText(Path.Combine(workDir, "manifest.json"), JsonSerializer.Serialize(value3, new JsonSerializerOptions
		{
			WriteIndented = true,
			Converters = { (JsonConverter)new JsonStringEnumConverter() }
		}));
		return new Result(Success: true, null, workDir, list, list2);
	}
}
