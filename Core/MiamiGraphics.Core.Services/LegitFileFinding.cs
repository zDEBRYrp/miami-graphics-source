using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class LegitFileFinding
{
	public string Path { get; set; } = "";

	public string Change { get; set; } = "changed";

	public LegitSeverity Severity { get; set; }

	public string CategoryLabel { get; set; } = "";

	public string Note { get; set; } = "";

	public bool FormatOnly { get; set; }

	public long Size { get; set; }

	public bool WeaponRelated { get; set; }

	public bool WorldRelated { get; set; }

	public List<LegitFieldDiff> FieldDiffs { get; set; } = new List<LegitFieldDiff>();
}
