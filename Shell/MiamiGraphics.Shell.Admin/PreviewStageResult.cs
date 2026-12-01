using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class PreviewStageResult
{
	public string? Main { get; set; }

	public Dictionary<string, string>? Variants { get; set; }

	public string? Skipped { get; set; }

	public string? Error { get; set; }

	public List<string>? Notes { get; set; }
}
