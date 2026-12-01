using System;
using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class SelectedGun
{
	public string GunpackId { get; set; } = string.Empty;

	public string GunpackName { get; set; } = string.Empty;

	public string GunId { get; set; } = string.Empty;

	public string InternalName { get; set; } = string.Empty;

	public string DisplayName { get; set; } = string.Empty;

	public string BaseName { get; set; } = string.Empty;

	public string WeaponPrefix { get; set; } = string.Empty;

	public List<string> Files { get; set; } = new List<string>();

	public string PackZipUrl { get; set; } = string.Empty;

	public string PackZipSha256 { get; set; } = string.Empty;

	public DateTime SelectedAt { get; set; }

	public string? ExtractedFromActivePackId { get; set; }
}
