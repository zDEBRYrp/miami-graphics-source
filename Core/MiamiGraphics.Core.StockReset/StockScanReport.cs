using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.StockReset;

public sealed class StockScanReport
{
	public string GameRoot { get; set; } = "";

	public string Mode { get; set; } = "quick";

	public DateTime ScannedAtUtc { get; set; }

	public string ManifestStatus { get; set; } = "missing";

	public string? ManifestId { get; set; }

	public string? ManifestSource { get; set; }

	public string? ManifestError { get; set; }

	public bool Trusted { get; set; }

	public string Edition { get; set; } = "Legacy";

	public string Store { get; set; } = "Rockstar";

	public string? ExeVersion { get; set; }

	public string? ExeSha256 { get; set; }

	public StockScanTotals Totals { get; set; } = new StockScanTotals(0, 0, 0, 0, 0, 0, 0, 0L, 0, 0, 0, 0);

	public List<StockModified> Modified { get; set; } = new List<StockModified>();

	public List<StockMissing> Missing { get; set; } = new List<StockMissing>();

	public List<StockExtra> Extras { get; set; } = new List<StockExtra>();

	[JsonIgnore]
	public List<StockExtra> AllExtras { get; set; } = new List<StockExtra>();

	[JsonIgnore]
	public List<StockModified> AllModified { get; set; } = new List<StockModified>();
}
