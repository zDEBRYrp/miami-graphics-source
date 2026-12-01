using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunSoundLayerDto(string Id, string Part, double Share, int Variations, int Channels, int DurationMs, int PathPitchCents, bool Main, List<string> Weapons);
