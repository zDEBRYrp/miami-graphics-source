using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record BillboardsReportDto(int Boards, int Sheets, int Files, int Glow, int Copies, List<string> Missing, List<string> Oversize, List<string> Skipped, List<string> Warnings);
