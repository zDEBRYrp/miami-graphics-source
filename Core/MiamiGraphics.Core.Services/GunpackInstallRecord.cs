using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public class GunpackInstallRecord
{
	public string Id { get; set; } = Guid.NewGuid().ToString("N").Substring(0, 8);

	public string Name { get; set; } = "";

	public DateTime InstalledAt { get; set; }

	public GunpackMode Mode { get; set; }

	public string GunpackDir { get; set; } = "";

	public List<string> SelectedBaseNames { get; set; } = new List<string>();
}
