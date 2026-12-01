using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed record AmbientChannelPlan(string Id, IReadOnlyList<uint> Targets, int Own, int Reached);
