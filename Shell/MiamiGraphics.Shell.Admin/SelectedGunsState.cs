using System;
using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class SelectedGunsState
{
	public int SchemaVersion { get; set; } = 1;

	public List<SelectedGun> Guns { get; set; } = new List<SelectedGun>();

	public DateTime? LastBuiltAt { get; set; }

	public long LastBuiltSize { get; set; }

	public string? LastBuiltSha256 { get; set; }

	public string? LastInjectedSha256 { get; set; }

	public string? VanillaSlotsPackId { get; set; }

	public List<string> VanillaSlotInternalNames { get; set; } = new List<string>();
}
