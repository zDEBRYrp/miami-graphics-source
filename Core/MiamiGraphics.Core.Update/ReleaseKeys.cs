using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Update;

public static class ReleaseKeys
{
	public const string ActiveKid = "mg-2026-11";

	public static readonly IReadOnlyDictionary<string, byte[]> Trusted = new Dictionary<string, byte[]>(StringComparer.Ordinal)
	{
		["mg-2026-11"] = Convert.FromBase64String("zEtnkdvfRehUGMH6T+xA0/q6p43ZZxMVMmOHcfo6zVc="),
		["mg-2026-11-reserve"] = Convert.FromBase64String("QvlhEzHtnN9GvzHkUs4I5L2NTKzCW7v+SYCeLOQC8Bo=")
	};

	public static readonly IReadOnlySet<string> Revoked = new HashSet<string>(StringComparer.Ordinal);
}
