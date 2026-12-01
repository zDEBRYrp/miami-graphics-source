using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaObjectEdit
{
	[JsonPropertyName("arch")]
	public string Arch { get; set; } = "";

	[JsonPropertyName("name")]
	public string Name { get; set; } = "";

	[JsonPropertyName("keys")]
	public List<string> Keys { get; set; } = new List<string>();

	[JsonPropertyName("parts")]
	public Dictionary<string, ArenaPartEdit> Parts { get; set; } = new Dictionary<string, ArenaPartEdit>();
}
