using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed record AmbientChannel(string Id, string Group, IReadOnlyList<uint> Categories);
