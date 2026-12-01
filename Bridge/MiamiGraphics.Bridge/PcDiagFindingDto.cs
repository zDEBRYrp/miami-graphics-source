using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record PcDiagFindingDto(string Id, string Severity, string Category, Dictionary<string, string> Data, int? GainMinPercent, int? GainMaxPercent, bool AutoFixable);
