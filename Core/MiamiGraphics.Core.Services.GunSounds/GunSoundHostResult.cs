using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record GunSoundHostResult(GunSoundHostState StateBefore, GunSoundHostState StateAfter, GunSoundHostBase? Base, string HostSha256, long HostSize, IReadOnlyList<string> Guns, string Method);
