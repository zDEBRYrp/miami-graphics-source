using System;
using System.Collections.Generic;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class SceneVegBlock
{
	public const int CurrentVersion = 2;

	public static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
	};

	[JsonPropertyName("version")]
	public int Version { get; set; } = 2;

	[JsonPropertyName("location")]
	public VegLocationJson Location { get; set; } = new VegLocationJson();

	[JsonPropertyName("cameras")]
	public List<VegCamera> Cameras { get; set; } = new List<VegCamera>();

	[JsonPropertyName("ground")]
	public VegGroundJson? Ground { get; set; }

	[JsonPropertyName("materials")]
	public SortedDictionary<string, VegMaterialJson> Materials { get; set; } = new SortedDictionary<string, VegMaterialJson>(StringComparer.Ordinal);

	[JsonPropertyName("palettes")]
	public SortedDictionary<string, VegPaletteJson> Palettes { get; set; } = new SortedDictionary<string, VegPaletteJson>(StringComparer.Ordinal);

	[JsonPropertyName("grass")]
	public VegGrassJson? Grass { get; set; }

	[JsonPropertyName("blades")]
	public SortedDictionary<string, VegBladeJson> Blades { get; set; } = new SortedDictionary<string, VegBladeJson>(StringComparer.Ordinal);

	[JsonPropertyName("flowers")]
	public SortedDictionary<string, VegFlowerJson> Flowers { get; set; } = new SortedDictionary<string, VegFlowerJson>(StringComparer.Ordinal);

	[JsonPropertyName("swaps")]
	public SortedDictionary<string, VegSwapJson> Swaps { get; set; } = new SortedDictionary<string, VegSwapJson>(StringComparer.Ordinal);

	[JsonPropertyName("albedo")]
	public double? Albedo { get; set; }

	[JsonPropertyName("greenColour")]
	public string? GreenColour { get; set; }

	[JsonPropertyName("missing")]
	public List<string> Missing { get; set; } = new List<string>();

	public JsonElement ToElement()
	{
		return JsonSerializer.SerializeToElement(this, JsonOptions);
	}

	public static SceneVegBlock? FromElement(JsonElement e)
	{
		return e.Deserialize<SceneVegBlock>(JsonOptions);
	}
}
