using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaAtmLook
{
	[JsonPropertyName("glow")]
	public Dictionary<string, int>? Glow { get; set; }

	[JsonPropertyName("body")]
	public Dictionary<string, string>? Body { get; set; }

	[JsonPropertyName("frame")]
	public Dictionary<string, string>? Frame { get; set; }

	[JsonExtensionData]
	public Dictionary<string, JsonElement>? Extra { get; set; }

	[JsonIgnore]
	public bool ChangesGlow => Glow?.Values.Any((int v) => v != 100) ?? false;
}
