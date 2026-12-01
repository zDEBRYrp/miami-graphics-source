using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record LegitFileFindingDto(string Path, string Change, string Severity, string CategoryLabel, string Note, bool FormatOnly, long Size, List<LegitFieldDiffDto> FieldDiffs);
