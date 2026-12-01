using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed record ArmorLetterEdit(string Json, byte[] BasePng, byte[]? PaintGz, IReadOnlyDictionary<string, byte[]>? Images);
