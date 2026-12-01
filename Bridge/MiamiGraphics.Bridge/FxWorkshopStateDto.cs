using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FxWorkshopStateDto(bool GtaFound, string Edition, string? GameBuild, bool GameRunning, bool Lab, int Quality, IReadOnlyList<FxCoreInfoDto> Cores, FxInstalledDto? Installed, FxForeignDto Foreign, string? LegacyStudio, FxKillStateDto Kill, FxReduxRefDto? Redux, FxFlagsDto Flags);
