using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundInstallStatus
{
	public bool GtaFound { get; set; }

	public string? GameBuild { get; set; }

	public bool SupportedBuild { get; set; }

	public GunSoundHostState HostState { get; set; }

	public string HostStateName => HostState.ToString().ToLowerInvariant();

	public GunSoundInstalledState? Installed { get; set; }

	public bool InstalledButOverwritten
	{
		get
		{
			if (Installed != null)
			{
				return HostState != GunSoundHostState.Ours;
			}
			return false;
		}
	}

	public List<string> HostGuns { get; set; } = new List<string>();
}
