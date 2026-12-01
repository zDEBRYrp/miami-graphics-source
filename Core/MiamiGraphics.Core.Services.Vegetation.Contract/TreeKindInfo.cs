using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public sealed record TreeKindInfo(string Id, string Species, IReadOnlyList<string> Models, IReadOnlyList<uint> Hashes);
