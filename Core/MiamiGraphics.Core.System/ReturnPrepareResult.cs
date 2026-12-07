namespace MiamiGraphics.Core.System;

public sealed class ReturnPrepareResult
{
	public bool Ok { get; set; }

	public string? Reason { get; set; }

	public string? Detail { get; set; }

	public long NeedBytes { get; set; }

	public long FreeBytes { get; set; }

	public string? Drive { get; set; }

	public string? Id { get; set; }
}
