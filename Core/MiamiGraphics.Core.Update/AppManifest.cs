using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Update;

public sealed class AppManifest
{
	private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions(JsonSerializerDefaults.Web)
	{
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	public static readonly string[] UntrackedPrefixes = new string[2] { "installed_manifest.json", "payload.tmp.zip" };

	public static readonly string[] UntrackedExtensions = new string[2] { ".log", ".tmp" };

	[JsonPropertyName("version")]
	public string Version { get; set; } = "";

	[JsonPropertyName("blobBaseUrl")]
	public string BlobBaseUrl { get; set; } = "";

	[JsonPropertyName("files")]
	public List<AppManifestFile> Files { get; set; } = new List<AppManifestFile>();

	public string ToJson()
	{
		return JsonSerializer.Serialize(this, JsonOpts);
	}

	public static AppManifest? FromJson(string json)
	{
		try
		{
			return JsonSerializer.Deserialize<AppManifest>(json, JsonOpts);
		}
		catch
		{
			return null;
		}
	}

	public static AppManifest? Load(string path)
	{
		try
		{
			return File.Exists(path) ? FromJson(File.ReadAllText(path)) : null;
		}
		catch
		{
			return null;
		}
	}

	public void Save(string path)
	{
		string directoryName = Path.GetDirectoryName(path);
		if (!string.IsNullOrEmpty(directoryName))
		{
			Directory.CreateDirectory(directoryName);
		}
		File.WriteAllText(path, ToJson());
	}

	public string BlobUrl(AppManifestFile f)
	{
		return BlobBaseUrl.TrimEnd('/') + "/" + f.Sha256.ToLowerInvariant();
	}

	private static bool IsUntracked(string relPath)
	{
		string[] untrackedPrefixes = UntrackedPrefixes;
		foreach (string value in untrackedPrefixes)
		{
			if (relPath.Equals(value, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		untrackedPrefixes = UntrackedExtensions;
		foreach (string value2 in untrackedPrefixes)
		{
			if (relPath.EndsWith(value2, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	public static string NormalizePath(string path)
	{
		return path.Replace('\\', '/').TrimStart('/');
	}

	public static AppManifest ComputeFromDirectory(string appDir, string version = "", string blobBaseUrl = "")
	{
		AppManifest appManifest = new AppManifest
		{
			Version = version,
			BlobBaseUrl = blobBaseUrl
		};
		IEnumerable<string> enumerable;
		try
		{
			enumerable = Directory.EnumerateFiles(appDir, "*", SearchOption.AllDirectories);
		}
		catch
		{
			return appManifest;
		}
		foreach (string item in enumerable)
		{
			string text;
			try
			{
				text = NormalizePath(Path.GetRelativePath(appDir, item));
			}
			catch
			{
				continue;
			}
			if (!IsUntracked(text))
			{
				try
				{
					FileInfo fileInfo = new FileInfo(item);
					appManifest.Files.Add(new AppManifestFile
					{
						Path = text,
						Sha256 = Sha256File(item),
						Size = fileInfo.Length
					});
				}
				catch
				{
				}
			}
		}
		appManifest.Files.Sort((AppManifestFile a, AppManifestFile b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
		return appManifest;
	}

	public static string Sha256File(string path)
	{
		using SHA256 sHA = SHA256.Create();
		using FileStream inputStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576);
		return Convert.ToHexString(sHA.ComputeHash(inputStream)).ToLowerInvariant();
	}

	public static ManifestDiff Diff(AppManifest? installed, AppManifest target)
	{
		Dictionary<string, AppManifestFile> dictionary = new Dictionary<string, AppManifestFile>(StringComparer.OrdinalIgnoreCase);
		if (installed != null)
		{
			foreach (AppManifestFile file in installed.Files)
			{
				dictionary[NormalizePath(file.Path)] = file;
			}
		}
		Dictionary<string, AppManifestFile> want = new Dictionary<string, AppManifestFile>(StringComparer.OrdinalIgnoreCase);
		List<AppManifestFile> list = new List<AppManifestFile>();
		foreach (AppManifestFile file2 in target.Files)
		{
			string key = NormalizePath(file2.Path);
			want[key] = file2;
			if (!dictionary.TryGetValue(key, out var value) || !string.Equals(value.Sha256, file2.Sha256, StringComparison.OrdinalIgnoreCase))
			{
				list.Add(file2);
			}
		}
		List<string> toDelete = dictionary.Keys.Where((string k) => !want.ContainsKey(k)).Select(NormalizePath).ToList();
		return new ManifestDiff(list, toDelete);
	}
}
