using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxInstalledStatus
{
	public string DocHash { get; set; } = "";

	public string Doc { get; set; } = "";

	public long At { get; set; }

	public List<string> Parts { get; set; } = new List<string>();

	public string Status { get; set; } = "ok";

	public List<string> DriftParts { get; set; } = new List<string>();

	public int DriftWeapons { get; set; }

	public string? GameBuild { get; set; }
}
