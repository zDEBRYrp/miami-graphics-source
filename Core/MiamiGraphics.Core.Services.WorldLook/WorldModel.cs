using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.WorldLook;

public sealed record WorldModel(string Kind, string Target, IReadOnlyList<WorldPart> Parts, IReadOnlyList<WorldSheetInfo> Sheets, string Stamp);
