using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Flags;

public sealed class FlagPatchReport
{
	public List<(string File, string Sheet, long Offset, int Length)> Ranges { get; } = new List<(string, string, long, int)>();

	public List<string> Notes { get; } = new List<string>();
}
