using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public sealed record FlowerChoice(string Kind, uint Hash, IReadOnlyList<float> Scale, IReadOnlyList<byte> Tint);
