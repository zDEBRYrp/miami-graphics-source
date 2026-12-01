namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxWeaponMeta
{
	public string Id { get; init; } = "";

	public string Group { get; init; } = "other";

	public FxTracerValue Value { get; set; } = new FxTracerValue(null, null, null);

	public string Path { get; init; } = "";

	public string Source { get; init; } = "";

	public bool Reachable { get; set; }

	public string? Reason { get; set; }

	public int? BulletsInBatch { get; init; }
}
