namespace MiamiGraphics.Bridge;

public sealed record GunSoundGunUpsertDto(string WeaponKey, string DisplayName, string Category, string? PreviewUrl, int SortOrder, bool Enabled);
