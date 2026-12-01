namespace MiamiGraphics.Core.System;

public sealed class ReturnEntry
{
	public string Area { get; set; } = "";

	public string Rel { get; set; } = "";

	public ReturnFp? Pre { get; set; }

	public ReturnFp? Post { get; set; }

	public string? Stash { get; set; }
}
