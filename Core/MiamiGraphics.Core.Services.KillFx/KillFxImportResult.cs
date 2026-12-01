namespace MiamiGraphics.Core.Services.KillFx;

public sealed class KillFxImportResult
{
	public KillFxLines? Fx { get; set; }

	public int? DurationMs { get; set; }

	public string? Source { get; set; }

	public int Dropped { get; set; }

	public string? DurationSkipped { get; set; }

	public bool EmptyFlash { get; set; }

	public string? Error { get; set; }
}
