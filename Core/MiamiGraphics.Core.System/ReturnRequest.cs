using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.System;

public sealed class ReturnRequest
{
	public string Kind { get; set; } = "all";

	public string Label { get; set; } = "";

	public List<ReturnArea> Areas { get; set; } = new List<ReturnArea>();

	public HashSet<string> PreCopy { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public HashSet<string> MustKeep { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> Meta { get; set; } = new Dictionary<string, string>();

	public List<ReturnSummaryItem> Summary { get; set; } = new List<ReturnSummaryItem>();

	public List<string> SourceIds { get; set; } = new List<string>();

	public long MarginBytes { get; set; } = 268435456L;
}
