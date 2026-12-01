using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Gunsmith;

public sealed class ReplaceResult
{
	[JsonPropertyName("ok")]
	public bool Ok { get; set; }

	[JsonPropertyName("error")]
	public string Error { get; set; }

	[JsonPropertyName("patched")]
	public List<string> Patched { get; set; } = new List<string>();

	[JsonPropertyName("width")]
	public int Width { get; set; }

	[JsonPropertyName("height")]
	public int Height { get; set; }
}
