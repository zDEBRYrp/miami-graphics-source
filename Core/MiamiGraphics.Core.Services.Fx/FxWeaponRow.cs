namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxWeaponRow
{
	public string Id { get; init; } = "";

	public string Group { get; init; } = "other";

	public FxWeaponCurrent Current { get; init; } = new FxWeaponCurrent();

	public FxWeaponVanilla? Vanilla { get; init; }

	public bool Reachable { get; init; }

	public string? Reason { get; init; }

	public string Source { get; init; } = "";
}
