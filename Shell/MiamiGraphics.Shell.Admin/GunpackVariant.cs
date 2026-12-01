using System;
using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class GunpackVariant
{
	public Guid Id { get; set; }

	public string GunpackId { get; set; } = string.Empty;

	public string Name { get; set; } = "Default";

	public string WeaponsRpfUrl { get; set; } = string.Empty;

	public long WeaponsRpfSize { get; set; }

	public string WeaponsRpfSha256 { get; set; } = string.Empty;

	public string? PackZipUrl { get; set; }

	public long? PackZipSize { get; set; }

	public string? PackZipSha256 { get; set; }

	public string? ManifestUrl { get; set; }

	public string? CoverUrl { get; set; }

	public string? CoverUrlOriginal { get; set; }

	public bool IsDefault { get; set; }

	public int SortOrder { get; set; }

	public DateTime CreatedAt { get; set; }

	public DateTime UpdatedAt { get; set; }

	public Dictionary<string, VariantGun>? GunPreviews { get; set; }
}
