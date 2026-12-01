using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.WorldLook;

public sealed record WorldSheetInfo(string Name, int Width, int Height, int Levels, string Format, bool Editable, byte[] Png, IReadOnlyList<string> Files);
