using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegMaterialJson
{
	[JsonPropertyName("role")]
	public string Role { get; set; } = "other";

	[JsonPropertyName("species")]
	public string? Species { get; set; }

	[JsonPropertyName("plant")]
	public string? Plant { get; set; }

	[JsonPropertyName("card")]
	public bool? Card { get; set; }

	[JsonPropertyName("salt")]
	public int? Salt { get; set; }

	[JsonPropertyName("w")]
	public int? W { get; set; }

	[JsonPropertyName("h")]
	public int? H { get; set; }

	[JsonPropertyName("ref")]
	public double? Ref { get; set; }

	[JsonPropertyName("grassRef")]
	public VegRefJson? GrassRef { get; set; }

	[JsonPropertyName("sandRef")]
	public VegRefJson? SandRef { get; set; }

	[JsonPropertyName("district")]
	public string? District { get; set; }

	[JsonPropertyName("centre")]
	public float[]? Centre { get; set; }

	[JsonPropertyName("file")]
	public string? File { get; set; }
}
