namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundHostTarget
{
	public const string StartupGroupName = "GROUP_STARTUP";

	public const string DefaultStartupChangeSet = "CCS_PATCH2023_02_MGSND_STARTUP";

	public string Rel { get; set; } = "update/x64/dlcpacks/patch2023_02/dlc.rpf";

	public long VanillaSize { get; set; }

	public string VanillaSha256 { get; set; } = "";

	public string Device { get; set; } = "dlc_patch2023_02";

	public string ChangeSet { get; set; } = "CCS_PATCH2023_02_NG_STREAMING";

	public string StartupChangeSet { get; set; } = "CCS_PATCH2023_02_MGSND_STARTUP";

	public string StartupGroup { get; set; } = "GROUP_STARTUP";

	public int? SetupOrder { get; set; }
}
