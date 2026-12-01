using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record SoundTimecodeSuggestResultDto(List<SoundTimecodeSuggestionDto> Items, int References, double DurationSec);
