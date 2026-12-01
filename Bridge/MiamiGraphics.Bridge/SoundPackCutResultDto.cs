using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record SoundPackCutResultDto(int Cut, int Skipped, int Silent, List<string> Weapons, List<string> Warnings);
