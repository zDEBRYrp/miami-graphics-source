using System.Collections.Generic;

namespace MiamiGraphics.Core.PcDiag;

public sealed record DiagFinding(string Id, DiagSeverity Severity, DiagCategory Category, IReadOnlyDictionary<string, string> Data, int? GainMinPercent = null, int? GainMaxPercent = null, bool AutoFixable = false);
