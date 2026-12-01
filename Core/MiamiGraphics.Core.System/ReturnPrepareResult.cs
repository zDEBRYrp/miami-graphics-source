namespace MiamiGraphics.Core.System;

public sealed class ReturnPrepareResult
{
	public bool Ok { get; init; }

	public string? Reason { get; init; }

	public string? Detail { get; init; }

	public long NeedBytes { get; init; }

	public long FreeBytes { get; init; }

	public string? Drive { get; init; }

	public string? Id { get; init; }
}
