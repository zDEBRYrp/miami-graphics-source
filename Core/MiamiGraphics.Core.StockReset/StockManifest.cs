using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.StockReset;

public sealed class StockManifest
{
	public const string Schema = "mg-stock-manifest/1";

	public const int DefaultHeadBytes = 1048576;

	public static readonly string[] Stores = new string[3] { "Steam", "Epic", "Rockstar" };

	public static readonly string[] Editions = new string[2] { "Legacy", "Enhanced" };

	private static readonly Regex Hex64 = new Regex("^[0-9a-f]{64}$", RegexOptions.Compiled);

	private static readonly Regex IdRe = new Regex("^[a-z0-9][a-z0-9._-]{0,80}$", RegexOptions.Compiled);

	internal static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = false,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	[JsonPropertyName("schema")]
	public string SchemaId { get; set; } = "mg-stock-manifest/1";

	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("edition")]
	public string Edition { get; set; } = "Legacy";

	[JsonPropertyName("store")]
	public string Store { get; set; } = "Rockstar";

	[JsonPropertyName("exe")]
	public string Exe { get; set; } = "GTA5.exe";

	[JsonPropertyName("exeVersion")]
	public string? ExeVersion { get; set; }

	[JsonPropertyName("generatedAt")]
	public string? GeneratedAt { get; set; }

	[JsonPropertyName("headBytes")]
	public int HeadBytes { get; set; } = 1048576;

	[JsonPropertyName("files")]
	public List<StockFile> Files { get; set; } = new List<StockFile>();

	[JsonPropertyName("nonStock")]
	public List<StockManifestRule>? NonStockRules { get; set; }

	[JsonPropertyName("ignore")]
	public List<string>? Ignore { get; set; }

	[JsonIgnore]
	public bool Partial { get; set; }

	[JsonIgnore]
	public IEnumerable<StockRule> NonStock => (NonStockRules ?? new List<StockManifestRule>()).Select((StockManifestRule r) => new StockRule(r.Pattern, string.IsNullOrWhiteSpace(r.Kind) ? "other" : r.Kind));

	public StockFile? ExeEntry => Files.FirstOrDefault((StockFile f) => string.Equals(f.Path, StockRules.Normalize(Exe), StringComparison.OrdinalIgnoreCase));

	public static StockManifest Validate(StockManifest? m)
	{
		if (m == null || m.SchemaId != "mg-stock-manifest/1")
		{
			throw new InvalidDataException("опись не того формата");
		}
		if (!IdRe.IsMatch(m.Id ?? ""))
		{
			throw new InvalidDataException("у описи нет имени");
		}
		if (!Enumerable.Contains(Editions, m.Edition))
		{
			throw new InvalidDataException("опись: неизвестное издание " + m.Edition);
		}
		if (!Enumerable.Contains(Stores, m.Store))
		{
			throw new InvalidDataException("опись: неизвестный магазин " + m.Store);
		}
		if (m.Files == null || m.Files.Count == 0)
		{
			throw new InvalidDataException("опись пуста");
		}
		if (m.HeadBytes <= 0 || m.HeadBytes > 67108864)
		{
			m.HeadBytes = 1048576;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (StockFile file in m.Files)
		{
			string text = SafeRelative(file.Path) ?? throw new InvalidDataException("опись: плохой путь " + file.Path);
			if (!hashSet.Add(text))
			{
				throw new InvalidDataException("опись: путь дважды - " + text);
			}
			if (file.Size < 0)
			{
				throw new InvalidDataException("опись: размер " + text);
			}
			if (file.Sha256 != null)
			{
				file.Sha256 = file.Sha256.ToLowerInvariant();
			}
			if (file.Head != null)
			{
				file.Head = file.Head.ToLowerInvariant();
			}
			if (file.Sha256 != null && !Hex64.IsMatch(file.Sha256))
			{
				throw new InvalidDataException("опись: sha256 " + text);
			}
			if (file.Head != null && !Hex64.IsMatch(file.Head))
			{
				throw new InvalidDataException("опись: head " + text);
			}
			file.Path = text;
		}
		if (!hashSet.Contains(StockRules.Normalize(m.Exe)))
		{
			throw new InvalidDataException("опись: нет исполняемого файла игры");
		}
		foreach (StockManifestRule item in m.NonStockRules ?? new List<StockManifestRule>())
		{
			StockRules.Compile(item.Pattern);
		}
		foreach (string item2 in m.Ignore ?? new List<string>())
		{
			StockRules.Compile(item2);
		}
		return m;
	}

	public static string? SafeRelative(string? value)
	{
		string text = StockRules.Normalize(value ?? "");
		if (text.Length == 0 || text.Length > 400)
		{
			return null;
		}
		string[] array = text.Split('/');
		foreach (string text2 in array)
		{
			if (text2.Length == 0 || text2 == "." || text2 == "..")
			{
				return null;
			}
			if (text2.EndsWith('.') || text2.EndsWith(' '))
			{
				return null;
			}
			if (text2.IndexOfAny(new char[7] { ':', '*', '?', '"', '<', '>', '|' }) >= 0)
			{
				return null;
			}
			if (text2.Any(char.IsControl))
			{
				return null;
			}
		}
		return text;
	}

	public static StockManifest Parse(byte[] raw)
	{
		return Validate(JsonSerializer.Deserialize<StockManifest>((raw.Length > 2 && raw[0] == 31 && raw[1] == 139) ? Gunzip(raw) : raw, Json));
	}

	internal static byte[] Gunzip(byte[] raw)
	{
		using GZipStream gZipStream = new GZipStream(new MemoryStream(raw), CompressionMode.Decompress);
		using MemoryStream memoryStream = new MemoryStream();
		gZipStream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}
}
