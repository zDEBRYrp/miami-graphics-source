using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Sky;

public sealed class SkyEditorFileState
{
	[JsonPropertyName("beforeSha")]
	public string? BeforeSha { get; set; }

	[JsonPropertyName("beforeFile")]
	public string? BeforeFile { get; set; }

	[JsonPropertyName("writtenSha")]
	public string WrittenSha { get; set; } = "";
}
