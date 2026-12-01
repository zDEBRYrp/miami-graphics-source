using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunSoundStatusDto(bool GtaFound, string? GameBuild, bool SupportedBuild, string HostState, bool RockstarModeOn, GunSoundInstalledDto? Installed, bool InstalledButOverwritten = false, List<string>? HostGuns = null, string? InstallMode = null, bool SfxIntact = false);
