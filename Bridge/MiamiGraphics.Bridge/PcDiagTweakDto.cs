using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record PcDiagTweakDto(string Id, string Grade, bool RequiresRestart, bool InAllSafe, string State, Dictionary<string, string> Data);
