using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class TracerMixDonor
{
	public string Key { get; init; } = "";

	public string DonorRoot { get; init; } = "";

	public HashSet<string> Effects { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
}
