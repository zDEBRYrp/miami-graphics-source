using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record CustomRoadsPreviewDto(string Base, IReadOnlyList<CustomRoadsSheetDto> Sheets);
