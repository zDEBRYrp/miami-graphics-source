namespace MiamiGraphics.Bridge;

public sealed record GunpackInstallConflictDto(string InternalName, string DisplayName, string? GunpackPreviewUrl, string? GunpackGlbUrl, string GunpackPackName, string? SelectedPreviewUrl, string? SelectedGlbUrl, string SelectedFromPackId, string SelectedFromPackName);
