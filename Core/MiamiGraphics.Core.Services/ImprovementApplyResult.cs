using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class ImprovementApplyResult
{
	public bool Success { get; set; }

	public string Message { get; set; } = "";

	public List<string> Notes { get; set; } = new List<string>();
}
