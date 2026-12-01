using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaSignPart
{
	[JsonPropertyName("arch")]
	public string Arch { get; set; } = "";

	[JsonPropertyName("mesh")]
	public int Mesh { get; set; }

	[JsonPropertyName("geo")]
	public string Geo { get; set; } = "";
}
