using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Gunsmith;

public sealed class ShaderInfo
{
	[JsonPropertyName("index")]
	public int Index { get; set; }

	[JsonPropertyName("bucket")]
	public int Bucket { get; set; }

	[JsonPropertyName("diffuse")]
	public string Diffuse { get; set; }

	[JsonPropertyName("normal")]
	public string Normal { get; set; }

	[JsonPropertyName("spec")]
	public string Spec { get; set; }
}
