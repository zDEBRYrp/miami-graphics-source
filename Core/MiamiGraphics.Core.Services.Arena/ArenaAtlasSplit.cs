using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaAtlasSplit
{
	[JsonPropertyName("scaleW")]
	public int ScaleW { get; set; } = 1;

	[JsonPropertyName("scaleH")]
	public int ScaleH { get; set; } = 1;

	[JsonPropertyName("keep")]
	public bool Keep { get; set; }

	[JsonPropertyName("cells")]
	public List<double[]> Cells { get; set; } = new List<double[]>();
}
