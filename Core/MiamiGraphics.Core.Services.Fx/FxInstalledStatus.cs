using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxInstalledStatus
{
	public string DocHash { get; init; } = "";

	public string Doc { get; init; } = "";

	public long At { get; init; }

	public List<string> Parts { get; init; } = new List<string>();

	public string Status { get; init; } = "ok";

	public List<string> DriftParts { get; init; } = new List<string>();

	public int DriftWeapons { get; init; }

	public string? GameBuild { get; init; }
}
