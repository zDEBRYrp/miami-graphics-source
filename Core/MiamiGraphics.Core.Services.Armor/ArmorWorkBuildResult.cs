using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed record ArmorWorkBuildResult(string RpfPath, long Size, int Slots, int Letters, IReadOnlyList<string> Notes);
