using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record DlcArmorCandidateDto(string YddInternalPath, string YddName, string? DrawableInternalName, string? ParseError, List<DlcArmorSamplerExpectationDto> SamplerExpectations, List<DlcArmorYtdDto> CandidateYtds, List<string> MissingExpectedDiffuses, bool HasNameMismatch, DlcArmorRenameSuggestionDto? SuggestedRename, string? PreviewGlbUrl);
