namespace MiamiGraphics.Bridge;

public sealed record FxWeaponInfoDto(string Id, string Group, FxWeaponCurrentDto Current, FxWeaponVanillaDto? Vanilla, bool Reachable, string? Reason, string Source);
