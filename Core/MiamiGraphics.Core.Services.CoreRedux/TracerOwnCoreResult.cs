using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class TracerOwnCoreResult
{
	public bool Applied { get; set; }

	public string? Reason { get; set; }

	public string? Detail { get; set; }

	public int Written { get; set; }

	public List<string> Skipped { get; set; } = new List<string>();

	public TracerOwnService.State? State { get; set; }

	public long Ms { get; set; }

	public long PrepareMs { get; set; }

	public long CoreMs { get; set; }

	public long VerifyMs { get; set; }

	public bool UndoFailed { get; set; }
}
