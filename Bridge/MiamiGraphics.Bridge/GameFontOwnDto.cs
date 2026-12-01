using System;

namespace MiamiGraphics.Bridge;

public sealed record GameFontOwnDto(string Id, string Family, string File, int Glyphs, bool HasCyrillic, bool HasLatin, bool HasDigits, bool IsCff, long Size, DateTime AddedAt, bool Installed);
