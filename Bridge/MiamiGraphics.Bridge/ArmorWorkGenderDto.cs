using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ArmorWorkGenderDto(string GlbUrl, string EditUrl, IReadOnlyList<ArmorWorkLetterDto> Letters, string Mode, int One, IReadOnlyList<ArmorWorkCharmDto>? Charms = null);
