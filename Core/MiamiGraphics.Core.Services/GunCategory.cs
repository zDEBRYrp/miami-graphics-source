using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public class GunCategory
{
	public string BaseName { get; set; } = "";

	public string WeaponPrefix { get; set; } = "";

	public string DisplayName { get; set; } = "";

	public List<string> Files { get; set; } = new List<string>();

	public string ZipFileName { get; set; } = "";

	public string? GltfZipFileName { get; set; }
}
