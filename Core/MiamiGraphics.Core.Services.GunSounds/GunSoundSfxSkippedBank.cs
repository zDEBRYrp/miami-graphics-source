using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record GunSoundSfxSkippedBank(string Container, string Archive, string Inner, IReadOnlyList<uint> Waves);
