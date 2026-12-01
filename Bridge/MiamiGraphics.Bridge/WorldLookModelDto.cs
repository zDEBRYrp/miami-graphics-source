using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record WorldLookModelDto(string Kind, string Target, IReadOnlyList<WorldLookPartDto> Parts, IReadOnlyList<WorldLookSheetDto> Sheets, string Stamp);
