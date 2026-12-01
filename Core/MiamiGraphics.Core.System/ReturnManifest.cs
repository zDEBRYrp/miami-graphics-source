using System.Collections.Generic;

namespace MiamiGraphics.Core.System;

public sealed class ReturnManifest
{
	public int V { get; set; } = 1;

	public string Id { get; set; } = "";

	public string Kind { get; set; } = "";

	public string Label { get; set; } = "";

	public string State { get; set; } = "pending";

	public long CreatedAt { get; set; }

	public long? CommittedAt { get; set; }

	public Dictionary<string, string> Meta { get; set; } = new Dictionary<string, string>();

	public List<ReturnSummaryItem> Summary { get; set; } = new List<ReturnSummaryItem>();

	public List<string> SourceIds { get; set; } = new List<string>();

	public List<ReturnAreaInfo> Areas { get; set; } = new List<ReturnAreaInfo>();

	public List<ReturnEntry> Entries { get; set; } = new List<ReturnEntry>();

	public List<ReturnEntry> Added { get; set; } = new List<ReturnEntry>();

	public List<ReturnMissed> Missed { get; set; } = new List<ReturnMissed>();

	public long Bytes { get; set; }

	public List<string> Notes { get; set; } = new List<string>();
}
