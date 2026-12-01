using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed class AmbientReplaceState
{
	public int V { get; set; } = 1;

	public Dictionary<string, AmbientReplaceEntry> Waves { get; set; } = new Dictionary<string, AmbientReplaceEntry>(StringComparer.OrdinalIgnoreCase);

	public List<string> Silence { get; set; } = new List<string>();

	public Dictionary<string, AmbientBankRecord> Banks { get; set; } = new Dictionary<string, AmbientBankRecord>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, AmbientPendingBank> Pending { get; set; } = new Dictionary<string, AmbientPendingBank>(StringComparer.OrdinalIgnoreCase);

	public List<string> Retry { get; set; } = new List<string>();
}
