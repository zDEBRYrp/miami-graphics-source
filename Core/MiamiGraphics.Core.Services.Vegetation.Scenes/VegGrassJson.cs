using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegGrassJson
{
	[JsonPropertyName("file")]
	public string File { get; set; } = "grass/batches.bin";

	[JsonPropertyName("batches")]
	public List<VegGrassBatchJson> Batches { get; set; } = new List<VegGrassBatchJson>();
}
