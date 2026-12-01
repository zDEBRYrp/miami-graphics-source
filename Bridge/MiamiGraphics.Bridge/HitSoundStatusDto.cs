using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record HitSoundStatusDto(bool Available, string? Error, List<HitSoundPartDto> Parts, bool Installed, bool Intact, string? Design, DateTime? InstalledAt);
