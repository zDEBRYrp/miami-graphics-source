namespace MiamiGraphics.Bridge;

public sealed record GunSoundGunDto(string WeaponKey, string DisplayName, string Category, string? PreviewUrl, int SortOrder, bool IsAuto, int FireRateMs, bool HasSuppressor, bool Supported, string? UnsupportedReason);
