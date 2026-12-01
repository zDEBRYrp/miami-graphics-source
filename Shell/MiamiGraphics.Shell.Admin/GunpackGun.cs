using System;
using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class GunpackGun
{
	public Guid Id { get; set; }

	public string GunpackId { get; set; } = string.Empty;

	public string BaseName { get; set; } = string.Empty;

	public string WeaponPrefix { get; set; } = string.Empty;

	public string Category { get; set; } = string.Empty;

	public string? DisplayName { get; set; }

	public string? GlbUrl { get; set; }

	public string? PreviewUrl { get; set; }

	public List<string> Files { get; set; } = new List<string>();

	public long SizeBytes { get; set; }

	public bool IsHidden { get; set; }

	public int SortOrder { get; set; }

	public DateTime CreatedAt { get; set; }
}
