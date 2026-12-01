using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Shell.Services;

public static class DownloadSourceStore
{
	private sealed record SourceFile([property: JsonPropertyName("source")] string Source, [property: JsonPropertyName("setAt")] string SetAt, [property: JsonPropertyName("ruStorage")] string? RuStorage = null);

	public const string RuVpsHost = "ru.miamigraphicsstorage.uk";

	private const string FileName = "download_source.json";

	private const string SubDir = "config";

	private const string AppDir = "MiamiGraphics";

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	public static string ConfigFilePath { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config", "download_source.json");

	public static bool QueueEnabled => Effective() == DownloadSource.Ru2;

	private static string RuShareFilePath => Path.Combine(Path.GetDirectoryName(ConfigFilePath), "ru_storage_share.txt");

	private static SourceFile? Read()
	{
		try
		{
			if (!File.Exists(ConfigFilePath))
			{
				return null;
			}
			return JsonSerializer.Deserialize<SourceFile>(File.ReadAllText(ConfigFilePath), Json);
		}
		catch
		{
			return null;
		}
	}

	public static DownloadSource Effective()
	{
		try
		{
			if (File.Exists(ConfigFilePath))
			{
				SourceFile sourceFile = JsonSerializer.Deserialize<SourceFile>(File.ReadAllText(ConfigFilePath), Json);
				if (!string.IsNullOrWhiteSpace(sourceFile?.Source))
				{
					return Parse(sourceFile.Source);
				}
			}
		}
		catch
		{
		}
		if (ServerRegionStore.EffectiveRegion() != ServerRegion.Ru)
		{
			return DownloadSource.Eu;
		}
		return DownloadSource.Ru2;
	}

	public static bool ResetManualEu()
	{
		try
		{
			if (!File.Exists(ConfigFilePath))
			{
				return false;
			}
			if (!string.Equals(JsonSerializer.Deserialize<SourceFile>(File.ReadAllText(ConfigFilePath), Json)?.Source?.Trim(), "eu", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			File.Delete(ConfigFilePath);
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static string RuStorage()
	{
		return ParseRuStorage(Read()?.RuStorage);
	}

	public static string ParseRuStorage(string? s)
	{
		string text = s?.Trim().ToLowerInvariant();
		if (!(text == "fv"))
		{
			if (text == "rg")
			{
				return "rg";
			}
			return "auto";
		}
		return "fv";
	}

	public static void Save(DownloadSource source)
	{
		Write(ToStr(source), Read()?.RuStorage);
	}

	public static void SaveRuStorage(string ruStorage)
	{
		Write(Read()?.Source ?? ToStr(DownloadSource.Eu), ParseRuStorage(ruStorage));
	}

	private static void Write(string source, string? ruStorage)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(ConfigFilePath));
		SourceFile value = new SourceFile(source, DateTimeOffset.UtcNow.ToString("O"), ruStorage);
		string text = ConfigFilePath + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(value, Json));
		File.Move(text, ConfigFilePath, overwrite: true);
	}

	public static int LoadRuShareFv()
	{
		try
		{
			if (File.Exists(RuShareFilePath) && int.TryParse(File.ReadAllText(RuShareFilePath).Trim(), out var result))
			{
				return MirrorSelector.ClampRuShare(result);
			}
		}
		catch
		{
		}
		return 50;
	}

	public static void SaveRuShareFv(int fv)
	{
		try
		{
			string text = MirrorSelector.ClampRuShare(fv).ToString();
			if (!File.Exists(RuShareFilePath) || !(File.ReadAllText(RuShareFilePath).Trim() == text))
			{
				Directory.CreateDirectory(Path.GetDirectoryName(RuShareFilePath));
				string text2 = RuShareFilePath + ".tmp";
				File.WriteAllText(text2, text);
				File.Move(text2, RuShareFilePath, overwrite: true);
			}
		}
		catch
		{
		}
	}

	public static DownloadSource Parse(string? s)
	{
		string text = s?.Trim().ToLowerInvariant();
		if (text == "ru2" || text == "ru")
		{
			return DownloadSource.Ru2;
		}
		return DownloadSource.Eu;
	}

	public static string ToStr(DownloadSource s)
	{
		if (s == DownloadSource.Ru2)
		{
			return "ru2";
		}
		return "eu";
	}
}
