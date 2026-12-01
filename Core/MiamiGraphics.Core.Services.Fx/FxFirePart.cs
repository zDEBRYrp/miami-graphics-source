using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxFirePart
{
	public SortedDictionary<string, FxFireLook> Targets { get; set; } = new SortedDictionary<string, FxFireLook>(StringComparer.Ordinal);
}
