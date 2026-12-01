using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class VariantGun
{
	public string? Glb { get; set; }

	public string? Webp { get; set; }

	public string? DisplayName { get; set; }

	public string? Category { get; set; }

	public string? WeaponPrefix { get; set; }

	public List<string>? Files { get; set; }

	public long? SizeBytes { get; set; }

	public int? SortOrder { get; set; }
}
