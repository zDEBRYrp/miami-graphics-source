using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.StockReset;

public sealed class StockScanReport
{
	public string GameRoot { get; init; } = "";

	public string Mode { get; init; } = "quick";

	public DateTime ScannedAtUtc { get; init; }

	public string ManifestStatus { get; init; } = "missing";

	public string? ManifestId { get; init; }

	public string? ManifestSource { get; init; }

	public string? ManifestError { get; init; }

	public bool Trusted { get; init; }

	public string Edition { get; init; } = "Legacy";

	public string Store { get; init; } = "Rockstar";

	public string? ExeVersion { get; init; }

	public string? ExeSha256 { get; init; }

	public StockScanTotals Totals { get; init; } = new StockScanTotals(0, 0, 0, 0, 0, 0, 0, 0L, 0, 0, 0, 0);

	public List<StockModified> Modified { get; init; } = new List<StockModified>();

	public List<StockMissing> Missing { get; init; } = new List<StockMissing>();

	public List<StockExtra> Extras { get; init; } = new List<StockExtra>();

	[JsonIgnore]
	public List<StockExtra> AllExtras { get; init; } = new List<StockExtra>();

	[JsonIgnore]
	public List<StockModified> AllModified { get; init; } = new List<StockModified>();
}
