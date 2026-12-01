using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record DlcArmorInspectionResultDto(string DlcRpfPath, List<DlcArmorCandidateDto> Candidates, List<string> Warnings, string? ErrorMessage);
