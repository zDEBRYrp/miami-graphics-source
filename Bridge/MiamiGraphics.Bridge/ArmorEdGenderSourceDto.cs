using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ArmorEdGenderSourceDto(string GlbUrl, IReadOnlyList<ArmorEdLetterDto> Letters);
