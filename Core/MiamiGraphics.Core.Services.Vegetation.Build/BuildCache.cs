using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed class BuildCache
{
	public const int BuildVersion = 1;

	public const int FormatVersion = 1;

	public const string FileName = "build-index.json";

	private readonly ConcurrentDictionary<string, BuildCacheEntry> _entries = new ConcurrentDictionary<string, BuildCacheEntry>(StringComparer.Ordinal);

	public string? Path { get; }

	public int Generation { get; private set; }

	public int Count => _entries.Count;

	public IReadOnlyDictionary<string, BuildCacheEntry> Entries => _entries;

	private BuildCache(string? path)
	{
		Path = path;
	}

	public static BuildCache InMemory()
	{
		return new BuildCache(null);
	}

	public static BuildCache Load(string pathOrDir)
	{
		string path = ((Directory.Exists(pathOrDir) || !pathOrDir.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) ? global::System.IO.Path.Combine(pathOrDir, "build-index.json") : pathOrDir);
		BuildCache buildCache = new BuildCache(path);
		try
		{
			if (!File.Exists(path))
			{
				return buildCache;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllBytes(path));
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.GetProperty("version").GetInt32() != 1 || rootElement.GetProperty("build").GetInt32() != 1)
			{
				return buildCache;
			}
			buildCache.Generation = rootElement.GetProperty("generation").GetInt32();
			foreach (JsonProperty item in rootElement.GetProperty("entries").EnumerateObject())
			{
				JsonElement value = item.Value;
				buildCache._entries[item.Name] = new BuildCacheEntry(value.GetProperty("name").GetString() ?? "", value.GetProperty("sha256").GetString() ?? "", value.GetProperty("size").GetInt64(), value.GetProperty("generation").GetInt32(), value.TryGetProperty("header", out var value2) ? (value2.GetString() ?? "") : "");
			}
		}
		catch
		{
			buildCache._entries.Clear();
		}
		return buildCache;
	}

	public static string Key(VegJob job, string identity, string inventoryVersion, string greenSha)
	{
		return VegHash.Sha256(string.Join("\n", "v" + 1, job.Spec, job.Look, identity, inventoryVersion, greenSha));
	}

	public void BeginGeneration()
	{
		Generation++;
	}

	public BuildCacheEntry? Lookup(string key)
	{
		if (!_entries.TryGetValue(key, out BuildCacheEntry value))
		{
			return null;
		}
		return value;
	}

	public void Touch(string key)
	{
		if (_entries.TryGetValue(key, out BuildCacheEntry value) && value.Generation != Generation)
		{
			_entries[key] = value with
			{
				Generation = Generation
			};
		}
	}

	public void Remember(string key, string name, string? sha256, long size, string? header = null)
	{
		_entries[key] = new BuildCacheEntry(name, sha256 ?? "", size, Generation, header ?? "");
	}

	public static byte[]? Verify(BuildCacheEntry entry, byte[]? bytes)
	{
		if (bytes == null || bytes.LongLength != entry.Size || entry.Unchanged)
		{
			return null;
		}
		if (entry.Header.Length == 32 && bytes.Length >= 16)
		{
			Buffer.BlockCopy(Convert.FromHexString(entry.Header), 0, bytes, 0, 16);
		}
		if (!(VegHash.Sha256(bytes) == entry.Sha256))
		{
			return null;
		}
		return bytes;
	}

	public bool Forget(string key)
	{
		BuildCacheEntry value;
		return _entries.TryRemove(key, out value);
	}

	public void Save()
	{
		if (Path == null)
		{
			return;
		}
		string key;
		BuildCacheEntry value;
		foreach (KeyValuePair<string, BuildCacheEntry> entry in _entries)
		{
			entry.Deconstruct(out key, out value);
			string key2 = key;
			if (value.Generation < Generation - 1)
			{
				_entries.TryRemove(key2, out value);
			}
		}
		Directory.CreateDirectory(global::System.IO.Path.GetDirectoryName(Path));
		string text = Path + ".tmp";
		using (FileStream utf8Json = new FileStream(text, FileMode.Create, FileAccess.Write, FileShare.None))
		{
			using Utf8JsonWriter utf8JsonWriter = new Utf8JsonWriter(utf8Json, new JsonWriterOptions
			{
				Indented = false
			});
			utf8JsonWriter.WriteStartObject();
			utf8JsonWriter.WriteNumber("version", 1);
			utf8JsonWriter.WriteNumber("build", 1);
			utf8JsonWriter.WriteNumber("generation", Generation);
			utf8JsonWriter.WriteStartObject("entries");
			foreach (KeyValuePair<string, BuildCacheEntry> item in _entries.OrderBy((KeyValuePair<string, BuildCacheEntry> k) => k.Key, StringComparer.Ordinal))
			{
				item.Deconstruct(out key, out value);
				string propertyName = key;
				BuildCacheEntry buildCacheEntry = value;
				utf8JsonWriter.WriteStartObject(propertyName);
				utf8JsonWriter.WriteString("name", buildCacheEntry.Name);
				utf8JsonWriter.WriteString("sha256", buildCacheEntry.Sha256);
				utf8JsonWriter.WriteNumber("size", buildCacheEntry.Size);
				utf8JsonWriter.WriteNumber("generation", buildCacheEntry.Generation);
				if (buildCacheEntry.Header.Length > 0)
				{
					utf8JsonWriter.WriteString("header", buildCacheEntry.Header);
				}
				utf8JsonWriter.WriteEndObject();
			}
			utf8JsonWriter.WriteEndObject();
			utf8JsonWriter.WriteEndObject();
		}
		File.Move(text, Path, overwrite: true);
	}
}
