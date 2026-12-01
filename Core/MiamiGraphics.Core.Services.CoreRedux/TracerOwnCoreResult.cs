using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class TracerOwnCoreResult
{
	public bool Applied { get; init; }

	public string? Reason { get; init; }

	public string? Detail { get; init; }

	public int Written { get; init; }

	public List<string> Skipped { get; init; } = new List<string>();

	public TracerOwnService.State? State { get; init; }

	public long Ms { get; init; }

	public long PrepareMs { get; init; }

	public long CoreMs { get; init; }

	public long VerifyMs { get; init; }

	public bool UndoFailed { get; init; }
}
