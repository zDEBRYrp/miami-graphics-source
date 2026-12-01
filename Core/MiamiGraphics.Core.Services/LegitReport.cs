using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class LegitReport
{
	public LegitVerdictKind Verdict { get; set; }

	public string VerdictTitle { get; set; } = "";

	public string VerdictText { get; set; } = "";

	public List<string> VerdictReasons { get; set; } = new List<string>();

	public string Source { get; set; } = "";

	public DateTime CheckedAt { get; set; } = DateTime.UtcNow;

	public int DangerCount { get; set; }

	public int WarningCount { get; set; }

	public int ChangedCount { get; set; }

	public int AddedCount { get; set; }

	public int DeletedCount { get; set; }

	public List<LegitFileFinding> Findings { get; set; } = new List<LegitFileFinding>();

	public List<string> Unverified { get; set; } = new List<string>();

	public int CheckedCount { get; set; }
}
