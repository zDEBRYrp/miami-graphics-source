namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxWeaponRow
{
	public string Id { get; set; } = "";

	public string Group { get; set; } = "other";

	public FxWeaponCurrent Current { get; set; } = new FxWeaponCurrent();

	public FxWeaponVanilla? Vanilla { get; set; }

	public bool Reachable { get; set; }

	public string? Reason { get; set; }

	public string Source { get; set; } = "";
}
