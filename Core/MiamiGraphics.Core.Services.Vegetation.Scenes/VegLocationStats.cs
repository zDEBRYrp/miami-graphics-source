using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegLocationStats
{
	[JsonPropertyName("files")]
	public int Files { get; set; }

	[JsonPropertyName("bytes")]
	public long Bytes { get; set; }

	[JsonPropertyName("place")]
	public int Place { get; set; }

	[JsonPropertyName("horizon")]
	public int Horizon { get; set; }

	[JsonPropertyName("grassMaps")]
	public int GrassMaps { get; set; }

	[JsonPropertyName("batches")]
	public int Batches { get; set; }

	[JsonPropertyName("instances")]
	public long Instances { get; set; }

	[JsonPropertyName("trees")]
	public int Trees { get; set; }
}
