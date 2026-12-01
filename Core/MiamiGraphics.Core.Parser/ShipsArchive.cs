using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Parser;

public sealed class ShipsArchive
{
	[JsonPropertyName("path")]
	public string Path { get; set; } = "";

	[JsonPropertyName("source")]
	public string Source { get; set; } = "";

	[JsonPropertyName("size")]
	public long Size { get; set; }

	[JsonPropertyName("entries")]
	public int Entries { get; set; }

	[JsonPropertyName("loaded")]
	public bool Loaded { get; set; }

	[JsonPropertyName("how")]
	public string How { get; set; } = "";

	[JsonPropertyName("our")]
	public bool Our { get; set; }

	[JsonPropertyName("readable")]
	public bool Readable { get; set; } = true;

	[JsonPropertyName("partial")]
	public bool Partial { get; set; }

	[JsonPropertyName("kinds")]
	public List<string> Kinds { get; set; } = new List<string>();

	[JsonPropertyName("hits")]
	public Dictionary<string, string> Hits { get; set; } = new Dictionary<string, string>();

	[JsonPropertyName("models")]
	public int Models { get; set; }

	[JsonPropertyName("stubs")]
	public int Stubs { get; set; }

	[JsonPropertyName("ymaps")]
	public int Ymaps { get; set; }

	[JsonPropertyName("ytyps")]
	public int Ytyps { get; set; }

	[JsonPropertyName("ytds")]
	public int Ytds { get; set; }

	[JsonPropertyName("minimap_ydd")]
	public int MinimapYdd { get; set; }

	[JsonPropertyName("weapon_files")]
	public int WeaponFiles { get; set; }

	[JsonPropertyName("sample")]
	public List<string> Sample { get; set; } = new List<string>();

	[JsonPropertyName("names")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<string>? Names { get; set; }
}
