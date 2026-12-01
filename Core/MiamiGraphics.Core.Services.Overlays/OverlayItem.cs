using System;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Overlays;

public sealed class OverlayItem
{
	[JsonPropertyName("k")]
	public string Kind { get; set; } = "";

	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("g")]
	public string Gender { get; set; } = "";

	[JsonPropertyName("txd")]
	public string Txd { get; set; } = "";

	[JsonPropertyName("txt")]
	public string Txt { get; set; } = "";

	[JsonPropertyName("src")]
	public string Src { get; set; } = "";

	[JsonPropertyName("file")]
	public string File { get; set; } = "";

	[JsonPropertyName("name")]
	public string? Name { get; set; }

	[JsonPropertyName("coll")]
	public string? Coll { get; set; }

	[JsonPropertyName("zone")]
	public string? Zone { get; set; }

	[JsonPropertyName("uv")]
	public double[]? Uv { get; set; }

	[JsonPropertyName("sc")]
	public double[]? Sc { get; set; }

	[JsonPropertyName("rot")]
	public double? Rot { get; set; }

	[JsonIgnore]
	public string? R2Folder
	{
		get
		{
			if (!Src.StartsWith("r2:", StringComparison.Ordinal))
			{
				return null;
			}
			string src = Src;
			return src.Substring(3, src.Length - 3);
		}
	}
}
