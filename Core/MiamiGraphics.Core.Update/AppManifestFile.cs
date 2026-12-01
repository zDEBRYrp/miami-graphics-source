using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Update;

public sealed class AppManifestFile
{
	[JsonPropertyName("path")]
	public string Path { get; set; } = "";

	[JsonPropertyName("sha256")]
	public string Sha256 { get; set; } = "";

	[JsonPropertyName("size")]
	public long Size { get; set; }
}
