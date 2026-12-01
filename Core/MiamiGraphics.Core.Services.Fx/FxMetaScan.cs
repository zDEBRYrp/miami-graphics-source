using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxMetaScan
{
	public Dictionary<string, FxMetaFile> Files { get; } = new Dictionary<string, FxMetaFile>(StringComparer.OrdinalIgnoreCase);

	public SortedDictionary<string, FxWeaponMeta> Weapons { get; } = new SortedDictionary<string, FxWeaponMeta>(StringComparer.Ordinal);
}
