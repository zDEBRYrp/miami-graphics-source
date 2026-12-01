using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaTexEdit
{
	[JsonPropertyName("mode")]
	public string Mode { get; set; } = "";

	[JsonPropertyName("color")]
	public string? Color { get; set; }

	[JsonPropertyName("image")]
	public string? Image { get; set; }

	[JsonPropertyName("fit")]
	public string? Fit { get; set; }

	[JsonPropertyName("aspect")]
	public double? Aspect { get; set; }

	[JsonPropertyName("rect")]
	public double[]? Rect { get; set; }

	[JsonPropertyName("pad")]
	public double[]? Pad { get; set; }

	[JsonPropertyName("rects")]
	public double[][]? Rects { get; set; }

	[JsonPropertyName("orient")]
	public ArenaOrient? Orient { get; set; }

	[JsonPropertyName("cols")]
	public int Cols { get; set; }

	[JsonPropertyName("rows")]
	public int Rows { get; set; }

	[JsonPropertyName("frames")]
	public int Frames { get; set; }

	[JsonPropertyName("fps")]
	public double Fps { get; set; }

	[JsonPropertyName("frame")]
	public ArenaFrameStrip? Frame { get; set; }

	[JsonPropertyName("clear")]
	public bool? Clear { get; set; }

	[JsonPropertyName("clean")]
	public bool? Clean { get; set; }

	[JsonPropertyName("opaque")]
	public bool? Opaque { get; set; }

	[JsonPropertyName("tile")]
	public int? Tile { get; set; }

	[JsonPropertyName("over")]
	public bool? Over { get; set; }

	[JsonPropertyName("scale")]
	public double? Scale { get; set; }

	[JsonExtensionData]
	public Dictionary<string, JsonElement>? Extra { get; set; }
}
