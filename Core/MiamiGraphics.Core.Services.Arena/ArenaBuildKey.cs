using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Arena;

public static class ArenaBuildKey
{
	private static readonly Regex ImageIdRx = new Regex("\"([0-9a-f]{64})\"", RegexOptions.Compiled);

	public static string Of(string placeId, string baseDir, string recipeJson, Func<string, string?> imageExt, IReadOnlyCollection<string>? rejected, string builder)
	{
		string text = Path.Combine(baseDir, "outside");
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append(placeId).Append('\n').Append(typeof(ArenaBuilder).Assembly.ManifestModule.ModuleVersionId)
			.Append('\n')
			.Append(typeof(RageArchiveWrapper7).Assembly.ManifestModule.ModuleVersionId)
			.Append('\n')
			.Append(ArenaBuilder.Options.OwnTxds)
			.Append(ArenaBuilder.Options.AnimScreens)
			.Append(ArenaBuilder.Options.AddModels)
			.Append('\n')
			.Append(Path.GetFullPath(baseDir).ToLowerInvariant())
			.Append('\n')
			.Append(Stamp(Path.Combine(baseDir, "dlc.rpf")))
			.Append('|')
			.Append(Stamp(Path.Combine(baseDir, "scene.json")))
			.Append('|')
			.Append(Stamp(Path.Combine(baseDir, "vanilla", "vanilla.json")))
			.Append('|')
			.Append(Stamp(Path.Combine(baseDir, "lod", "lods.json")))
			.Append('|')
			.Append(ArenaOutsideSources.VersionOf(text))
			.Append(':')
			.Append(Stamp(Path.Combine(text, "outside.v")))
			.Append(':')
			.Append(Directory.Exists(text) ? Directory.EnumerateFiles(text, "*", SearchOption.AllDirectories).Count() : (-1))
			.Append('\n');
		foreach (string item in (from m in ImageIdRx.Matches(recipeJson)
			select m.Groups[1].Value).Distinct().OrderBy((string x) => x, StringComparer.Ordinal))
		{
			stringBuilder.Append(item).Append(':').Append(imageExt(item) ?? "-")
				.Append('\n');
		}
		stringBuilder.Append(recipeJson);
		if (rejected != null && rejected.Count > 0)
		{
			stringBuilder.Append("\nrejected:").Append(string.Join(",", rejected.Select((string x) => x.ToLowerInvariant()).OrderBy((string x) => x, StringComparer.Ordinal)));
		}
		stringBuilder.Append("\nbuilder:").Append(builder);
		return placeId + "-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString()))).Substring(0, 24).ToLowerInvariant();
		static string Stamp(string f)
		{
			if (File.Exists(f))
			{
				return $"{new FileInfo(f).Length}:{File.GetLastWriteTimeUtc(f).Ticks}";
			}
			return "-";
		}
	}
}
