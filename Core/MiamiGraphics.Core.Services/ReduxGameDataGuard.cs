using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public static class ReduxGameDataGuard
{
	public static readonly IReadOnlyList<string> StalePaths = new string[17]
	{
		"common/data/dlclist.xml", "common/data/extratitleupdatedata.meta", "common/data/scriptmetadata.meta", "common/data/mpstatscharactermappingdata.xml", "common/data/mpstatssetup.xml", "common/data/spstatssetup.xml", "common/data/playercardsetup.xml", "common/data/tunableobjects.meta", "common/data/tvplaylists.xml", "common/data/tvplaylists_x64.xml",
		"common/data/scaleformpreallocation.xml", "common/data/gen9_exclusive_assets_peds.meta", "common/data/gen9_exclusive_assets_vehicles.meta", "common/data/ui/pausemenu.xml", "common/data/ui/reportplayer.xml", "common/data/ui/dialoguecharacters.meta", "common/data/ui/gamestream.xml"
	};

	private static readonly HashSet<string> Set = new HashSet<string>(StalePaths, StringComparer.OrdinalIgnoreCase);

	private const uint Rpf7Magic = 1380992567u;

	public static string? InUpdateRpf(string? targetPath)
	{
		if (string.IsNullOrWhiteSpace(targetPath))
		{
			return null;
		}
		string text = targetPath.Trim();
		if (!string.Equals(RpfInjectEngine.ResolveRootRpf(text), "update\\update.rpf", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		if (text.StartsWith("update:", StringComparison.OrdinalIgnoreCase))
		{
			string text2 = text;
			int length = "update:".Length;
			text = text2.Substring(length, text2.Length - length);
		}
		return text.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
	}

	public static bool IsStale(string? targetPath)
	{
		string text = InUpdateRpf(targetPath);
		if (text != null)
		{
			return Set.Contains(text);
		}
		return false;
	}

	public static List<string> Strip(DiffManifest manifest)
	{
		List<string> removed = new List<string>();
		if (manifest?.Actions == null)
		{
			return removed;
		}
		manifest.Actions.RemoveAll((PatchAction a) =>
		{
			if (!IsStale(a?.TargetPath))
			{
				return false;
			}
			removed.Add(a.TargetPath);
			return true;
		});
		return removed;
	}

	public static List<string> StripFile(string manifestPath)
	{
		List<string> list = new List<string>();
		if (!(JsonNode.Parse(File.ReadAllText(manifestPath)) is JsonObject jsonObject))
		{
			return list;
		}
		string text = jsonObject.Select((KeyValuePair<string, JsonNode> kv) => kv.Key).FirstOrDefault((string k) => string.Equals(k, "actions", StringComparison.OrdinalIgnoreCase));
		if (text == null || !(jsonObject[text] is JsonArray jsonArray))
		{
			return list;
		}
		for (int num = jsonArray.Count - 1; num >= 0; num--)
		{
			if (jsonArray[num] is JsonObject jsonObject2)
			{
				string text2 = jsonObject2.Select((KeyValuePair<string, JsonNode> kv) => kv.Key).FirstOrDefault((string k) => string.Equals(k, "targetPath", StringComparison.OrdinalIgnoreCase));
				string text3 = ((text2 == null) ? null : jsonObject2[text2]?.GetValue<string>());
				if (IsStale(text3))
				{
					list.Insert(0, text3);
					jsonArray.RemoveAt(num);
				}
			}
		}
		if (list.Count > 0)
		{
			File.WriteAllText(manifestPath, jsonObject.ToJsonString(new JsonSerializerOptions
			{
				WriteIndented = true
			}));
		}
		return list;
	}

	public static bool IsBrokenArchive(string? targetPath, string? sourceFile)
	{
		if (string.IsNullOrWhiteSpace(targetPath) || !targetPath.Trim().EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		if (string.IsNullOrWhiteSpace(sourceFile) || !File.Exists(sourceFile))
		{
			return false;
		}
		try
		{
			using FileStream fileStream = new FileStream(sourceFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			byte[] array = new byte[4];
			int i;
			int num;
			for (i = 0; i < 4; i += num)
			{
				num = fileStream.Read(array, i, 4 - i);
				if (num <= 0)
				{
					break;
				}
			}
			return i < 4 || BitConverter.ToUInt32(array, 0) != 1380992567;
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			return false;
		}
	}

	private static string? SourceFile(string patchRoot, string? sourcePath)
	{
		if (!string.IsNullOrWhiteSpace(sourcePath))
		{
			return Path.Combine(patchRoot, sourcePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));
		}
		return null;
	}

	public static List<string> StripBrokenArchives(DiffManifest manifest, string patchRoot)
	{
		List<string> removed = new List<string>();
		if (manifest?.Actions == null)
		{
			return removed;
		}
		manifest.Actions.RemoveAll((PatchAction a) =>
		{
			if (a == null || !IsBrokenArchive(a.TargetPath, SourceFile(patchRoot, a.SourcePath)))
			{
				return false;
			}
			removed.Add(a.TargetPath);
			return true;
		});
		return removed;
	}

	public static List<string> StripBrokenArchivesFile(string manifestPath)
	{
		List<string> list = new List<string>();
		string patchRoot = Path.GetDirectoryName(Path.GetFullPath(manifestPath)) ?? ".";
		if (!(JsonNode.Parse(File.ReadAllText(manifestPath)) is JsonObject jsonObject))
		{
			return list;
		}
		string text = jsonObject.Select((KeyValuePair<string, JsonNode> kv) => kv.Key).FirstOrDefault((string k) => string.Equals(k, "actions", StringComparison.OrdinalIgnoreCase));
		if (text == null || !(jsonObject[text] is JsonArray jsonArray))
		{
			return list;
		}
		for (int num = jsonArray.Count - 1; num >= 0; num--)
		{
			if (jsonArray[num] is JsonObject a)
			{
				string text2 = Field(a, "targetPath");
				if (IsBrokenArchive(text2, SourceFile(patchRoot, Field(a, "sourcePath"))))
				{
					list.Insert(0, text2);
					jsonArray.RemoveAt(num);
				}
			}
		}
		if (list.Count > 0)
		{
			File.WriteAllText(manifestPath, jsonObject.ToJsonString(new JsonSerializerOptions
			{
				WriteIndented = true
			}));
		}
		return list;
		static string? Field(JsonObject jsonObject2, string name)
		{
			string text3 = jsonObject2.Select((KeyValuePair<string, JsonNode> kv) => kv.Key).FirstOrDefault((string k) => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
			if (text3 == null || !(jsonObject2[text3] is JsonValue jsonValue) || !jsonValue.TryGetValue<string>(out string value))
			{
				return null;
			}
			return value;
		}
	}
}
