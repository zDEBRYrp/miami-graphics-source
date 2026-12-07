using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Shell.Services;

public static class ServerRegionStore
{
	private sealed record RegionFile([property: JsonPropertyName("region")] string Region, [property: JsonPropertyName("setAt")] string SetAt, [property: JsonPropertyName("auto")] bool? Auto = null);

	private const string FileName = "region.json";

	private const string SubDir = "config";

	private const string AppDir = "MiamiGraphics";

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	public static string ConfigFilePath { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config", "region.json");

	public static bool ZapretForUs { get; private set; }

	private static string RuOncePath => Path.Combine(Path.GetDirectoryName(ConfigFilePath), "region_ru_once.json");

	public static bool IsConfigured()
	{
		if (!File.Exists(ConfigFilePath))
		{
			return false;
		}
		try
		{
			RegionFile regionFile = JsonSerializer.Deserialize<RegionFile>(File.ReadAllText(ConfigFilePath), Json);
			return (object)regionFile != null && ParseRegion(regionFile.Region) != ServerRegion.NotSelected;
		}
		catch
		{
			return false;
		}
	}

	public static void SetZapretForUs(bool on)
	{
		ZapretForUs = on;
	}

	public static ServerRegion EffectiveRegion()
	{
		ServerRegion serverRegion = Load();
		if (!ZapretForUs || serverRegion == ServerRegion.Ru)
		{
			return serverRegion;
		}
		return ServerRegion.Eu;
	}

	public static ServerRegion Load()
	{
		try
		{
			if (!File.Exists(ConfigFilePath))
			{
				return ServerRegion.Eu;
			}
			ServerRegion serverRegion = ParseRegion(JsonSerializer.Deserialize<RegionFile>(File.ReadAllText(ConfigFilePath), Json)?.Region ?? "");
			return (serverRegion == ServerRegion.NotSelected) ? ServerRegion.Eu : serverRegion;
		}
		catch
		{
			return ServerRegion.Eu;
		}
	}

	public static bool IsAuto()
	{
		try
		{
			if (!File.Exists(ConfigFilePath))
			{
				return false;
			}
			return JsonSerializer.Deserialize<RegionFile>(File.ReadAllText(ConfigFilePath), Json)?.Auto.GetValueOrDefault() ?? false;
		}
		catch
		{
			return false;
		}
	}

	public static bool RuOnceDone()
	{
		return File.Exists(RuOncePath);
	}

	public static void MarkRuOnceDone(string note)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(RuOncePath));
		File.WriteAllText(RuOncePath, JsonSerializer.Serialize(new
		{
			doneAt = DateTimeOffset.UtcNow.ToString("O"),
			note = note
		}, Json));
	}

	public static void Save(ServerRegion region)
	{
		Write(region, auto: false);
	}

	public static void SaveAuto(ServerRegion region)
	{
		Write(region, auto: true);
	}

	private static void Write(ServerRegion region, bool auto)
	{
		if (region == ServerRegion.NotSelected)
		{
			throw new ArgumentException("Cannot persist NotSelected", "region");
		}
		Directory.CreateDirectory(Path.GetDirectoryName(ConfigFilePath));
		RegionFile value = new RegionFile(RegionToString(region), DateTimeOffset.UtcNow.ToString("O"), auto ? new bool?(true) : ((bool?)null));
		string text = ConfigFilePath + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(value, Json));
		File.Move(text, ConfigFilePath, overwrite: true);
	}

	private static ServerRegion ParseRegion(string s)
	{
		string text = s?.ToLowerInvariant();
		if (!(text == "eu"))
		{
			if (text == "ru")
			{
				return ServerRegion.Ru;
			}
			return ServerRegion.NotSelected;
		}
		return ServerRegion.Eu;
	}

	private static string RegionToString(ServerRegion r)
	{
		return r switch
		{
			ServerRegion.Eu => "eu", 
			ServerRegion.Ru => "ru", 
			_ => "", 
		};
	}
}
