using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record LegitReportDto(string Verdict, string VerdictTitle, string VerdictText, List<string> VerdictReasons, string Source, DateTime CheckedAt, int DangerCount, int WarningCount, int ChangedCount, int AddedCount, int DeletedCount, List<LegitFileFindingDto> Findings, List<string> Unverified, int CheckedCount = 0);
