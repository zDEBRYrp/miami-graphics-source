using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public class InstalledModsJournal
{
	public List<InstalledModRecord> ActiveMods { get; set; } = new List<InstalledModRecord>();

	public List<InstalledModRecord> InactiveHistory { get; set; } = new List<InstalledModRecord>();

	public DateTime? LastRebuiltAt { get; set; }

	public long LastUpdateRpfSize { get; set; }

	public string? CleanUpdateRpfPath { get; set; }

	public GunpackInstallRecord? ActiveGunpack { get; set; }

	public List<GunpackInstallRecord> GunpackHistory { get; set; } = new List<GunpackInstallRecord>();

	public HntgraphCustomization Hntgraph { get; set; } = new HntgraphCustomization();
}
