namespace MiamiGraphics.Bridge;

public sealed record GunpackWhitelistEntryDto(string InternalName, string DisplayName, string Category, string WeaponPrefix, bool IsSmgOverride, int SortOrder, string? PreviewUrl = null);
