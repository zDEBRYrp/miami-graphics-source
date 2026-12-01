using System.Collections.Generic;

namespace MiamiGraphics.Core.Native;

public sealed record MgCoreError(string Code, int CodeNum, string Key, IReadOnlyDictionary<string, string> Params, string Message)
{
	public override string ToString()
	{
		return $"{Key} ({Code}/{CodeNum}): {Message}";
	}
}
