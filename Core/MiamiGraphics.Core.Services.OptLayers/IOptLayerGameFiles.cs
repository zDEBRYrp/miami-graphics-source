using System;
using System.Collections.Generic;
using System.Threading;

namespace MiamiGraphics.Core.Services.OptLayers;

public interface IOptLayerGameFiles
{
	byte[]? ReadUpdate(string path);

	byte[]? ReadBase(string archive, string path);

	IReadOnlyList<GameFileRef> Census(Func<string, bool> name, CancellationToken ct = default(CancellationToken));

	void ReadEach(IReadOnlyCollection<GameFileRef> refs, Action<GameFileRef, byte[]> onFile, CancellationToken ct = default(CancellationToken));
}
