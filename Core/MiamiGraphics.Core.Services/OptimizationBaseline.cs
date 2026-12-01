using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services;

public sealed class OptimizationBaseline
{
	public sealed class Snapshot
	{
		[JsonPropertyName("takenAt")]
		public DateTimeOffset TakenAt { get; set; }

		[JsonPropertyName("sourcePath")]
		public string SourcePath { get; set; } = "";

		[JsonPropertyName("values")]
		public Dictionary<string, string> Values { get; set; } = new Dictionary<string, string>();
	}

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.Never
	};

	private readonly string _path;

	private Snapshot? _cache;

	public string Path_ => _path;

	public bool Exists => File.Exists(_path);

	public OptimizationBaseline(string? path = null)
	{
		_path = path ?? DefaultPath();
	}

	public static string DefaultPath()
	{
		return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiamiGraphics"), "optimization_baseline.json");
	}

	public Snapshot? Load()
	{
		if (_cache != null)
		{
			return _cache;
		}
		if (!File.Exists(_path))
		{
			return null;
		}
		try
		{
			_cache = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(_path), Json);
			return _cache;
		}
		catch
		{
			return null;
		}
	}

	public bool EnsureCaptured(GtaSettingsModel current, string sourcePath)
	{
		if (Load() != null)
		{
			return false;
		}
		Snapshot snapshot = new Snapshot
		{
			TakenAt = DateTimeOffset.Now,
			SourcePath = sourcePath
		};
		foreach (string knownKey in GtaSettingsKeyMap.KnownKeys)
		{
			string text = GtaSettingsKeyMap.Read(current, knownKey);
			if (text != null)
			{
				snapshot.Values[knownKey] = text;
			}
		}
		string directoryName = Path.GetDirectoryName(_path);
		if (!string.IsNullOrEmpty(directoryName))
		{
			Directory.CreateDirectory(directoryName);
		}
		string text2 = _path + ".tmp";
		File.WriteAllText(text2, JsonSerializer.Serialize(snapshot, Json));
		if (File.Exists(_path))
		{
			File.Replace(text2, _path, null);
		}
		else
		{
			File.Move(text2, _path);
		}
		_cache = snapshot;
		return true;
	}

	public string? ValueOf(string key)
	{
		Snapshot snapshot = Load();
		if (snapshot == null || !snapshot.Values.TryGetValue(key, out string value))
		{
			return null;
		}
		return value;
	}
}
