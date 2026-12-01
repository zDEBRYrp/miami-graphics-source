using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed record RigidAddResult(int Bone, CharmTextureMode Mode, string? TextureName, IReadOnlyList<RigidLodResult> Lods);
