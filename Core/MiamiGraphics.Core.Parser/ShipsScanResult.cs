using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Parser;

public sealed class ShipsScanResult
{
	[JsonPropertyName("ships")]
	public ReduxShipsInfo Ships { get; set; } = new ReduxShipsInfo();

	[JsonPropertyName("archives")]
	public List<ShipsArchive> Archives { get; set; } = new List<ShipsArchive>();

	[JsonPropertyName("dead")]
	public List<string> Dead { get; set; } = new List<string>();

	[JsonPropertyName("suspicious")]
	public List<string> Suspicious { get; set; } = new List<string>();

	[JsonPropertyName("errors")]
	public List<string> Errors { get; set; } = new List<string>();
}
