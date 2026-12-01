using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.System;

public sealed class ReturnRequest
{
	public string Kind { get; init; } = "all";

	public string Label { get; init; } = "";

	public List<ReturnArea> Areas { get; init; } = new List<ReturnArea>();

	public HashSet<string> PreCopy { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public HashSet<string> MustKeep { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> Meta { get; init; } = new Dictionary<string, string>();

	public List<ReturnSummaryItem> Summary { get; init; } = new List<ReturnSummaryItem>();

	public List<string> SourceIds { get; init; } = new List<string>();

	public long MarginBytes { get; init; } = 268435456L;
}
