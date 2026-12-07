using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class TracerMixDonor
{
	public string Key { get; set; } = "";

	public string DonorRoot { get; set; } = "";

	public HashSet<string> Effects { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
}
