namespace MiamiGraphics.Shell.Admin;

public sealed class GunpackWhitelistEntry
{
	public string InternalName { get; set; } = string.Empty;

	public string DisplayName { get; set; } = string.Empty;

	public string Category { get; set; } = string.Empty;

	public string WeaponPrefix { get; set; } = string.Empty;

	public bool IsSmgOverride { get; set; }

	public int SortOrder { get; set; }

	public string? PreviewUrl { get; set; }
}
