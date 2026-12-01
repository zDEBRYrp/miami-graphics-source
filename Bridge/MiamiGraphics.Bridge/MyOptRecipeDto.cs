using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record MyOptRecipeDto(string Id, string Name, MyOptBaseDto? Base, List<string> Items, int TexLevel, long Size = 0L, DateTime? UpdatedAt = null);
