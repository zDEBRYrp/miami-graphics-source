using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record GunSoundPickShared(string Weapon, string Mode, List<string> With);
