using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.RestorePoints;

public sealed class RestorePointFile
{
	[JsonPropertyName("path")]
	public string Path { get; set; } = "";

	[JsonPropertyName("size")]
	public long Size { get; set; }

	[JsonPropertyName("sha256")]
	public string Sha256 { get; set; } = "";

	[JsonPropertyName("mtime")]
	public DateTime MtimeUtc { get; set; }

	[JsonPropertyName("chunks")]
	public List<RestorePointChunk> Chunks { get; set; } = new List<RestorePointChunk>();
}
