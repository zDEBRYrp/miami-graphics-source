using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record BillboardsCatalogDto(string Version, List<BillboardSheetDto> Sheets, List<BillboardBoardDto> Boards, List<BillboardDistrictDto> Districts, int GlowCount);
