using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GtaSettingsAnalysisDto(int GainPercent, string CpuBias, IReadOnlyList<GtaSettingContributionDto> Contributions);
