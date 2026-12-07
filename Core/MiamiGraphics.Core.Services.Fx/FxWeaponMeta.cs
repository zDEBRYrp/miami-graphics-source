namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxWeaponMeta
{
	public string Id { get; set; } = "";

	public string Group { get; set; } = "other";

	public FxTracerValue Value { get; set; } = new FxTracerValue(null, null, null);

	public string Path { get; set; } = "";

	public string Source { get; set; } = "";

	public bool Reachable { get; set; }

	public string? Reason { get; set; }

	public int? BulletsInBatch { get; set; }
}
