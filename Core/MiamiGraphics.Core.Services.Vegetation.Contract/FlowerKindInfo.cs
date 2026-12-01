using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public sealed record FlowerKindInfo(string Id, string Model, string Texture, string Dictionary, string Colour, IReadOnlyList<float> Scale, IReadOnlyList<byte> Tint, uint Hash);
