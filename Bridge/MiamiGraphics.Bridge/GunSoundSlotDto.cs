using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunSoundSlotDto(string Id, string Container, string Kind, string Part, List<string> Waves, List<string> Weapons, bool Others);
