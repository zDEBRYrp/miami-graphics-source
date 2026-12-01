using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Dlc;

public sealed record Rpf7WriteResult(long Length, int Entries, IReadOnlyDictionary<string, string> Sha256);
