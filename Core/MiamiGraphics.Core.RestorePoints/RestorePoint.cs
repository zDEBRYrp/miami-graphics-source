using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.RestorePoints;

public sealed class RestorePoint
{
	public const string Schema = "mg-restore-point/1";

	[JsonPropertyName("schema")]
	public string SchemaId { get; set; } = "mg-restore-point/1";

	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("createdAt")]
	public DateTime CreatedAtUtc { get; set; }

	[JsonPropertyName("reason")]
	public string Reason { get; set; } = "manual";

	[JsonPropertyName("label")]
	public string? Label { get; set; }

	[JsonPropertyName("gameRoot")]
	public string GameRoot { get; set; } = "";

	[JsonPropertyName("pinned")]
	public bool Pinned { get; set; }

	[JsonPropertyName("files")]
	public List<RestorePointFile> Files { get; set; } = new List<RestorePointFile>();
}
