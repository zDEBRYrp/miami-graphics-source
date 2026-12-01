using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.StockReset;

public sealed class QuarantineLedger
{
	public const string Schema = "mg-stock-quarantine/1";

	[JsonPropertyName("schema")]
	public string SchemaId { get; set; } = "mg-stock-quarantine/1";

	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("gameRoot")]
	public string GameRoot { get; set; } = "";

	[JsonPropertyName("createdAt")]
	public DateTime CreatedAtUtc { get; set; }

	[JsonPropertyName("items")]
	public List<QuarantineItem> Items { get; set; } = new List<QuarantineItem>();
}
