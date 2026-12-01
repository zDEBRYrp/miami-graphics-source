using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FxPlanDto(bool Ok, string? Error, bool Nothing, IReadOnlyList<string> Blocked, IReadOnlyList<FxPlanGunDto> Guns, IReadOnlyList<string> Restored, IReadOnlyList<string> Kept, IReadOnlyList<FxPlanFileDto> Files, FxPlanKillDto? Kill, FxPlanBloodDto? Blood, FxPlanHitsDto? Hits, IReadOnlyList<FxPlanWarningDto> Warnings, string DocHash, FxPlanKillSignDto? KillSign = null, FxPlanFireDto? Fire = null, FxPlanMuzzleDto? Muzzle = null);
