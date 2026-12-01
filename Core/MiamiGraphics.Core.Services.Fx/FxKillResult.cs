using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxKillResult
{
	public Dictionary<string, string> Texts { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public List<FxKillJournalEntry> Journal { get; } = new List<FxKillJournalEntry>();

	public int Copies { get; set; }

	public bool Removed { get; set; }

	public List<string> Notes { get; } = new List<string>();
}
