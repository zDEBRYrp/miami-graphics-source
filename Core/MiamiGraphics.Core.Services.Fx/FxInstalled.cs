using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxInstalled
{
	public int V { get; set; } = 1;

	public string Doc { get; set; } = "";

	public string DocHash { get; set; } = "";

	public long At { get; set; }

	public string? GameBuild { get; set; }

	public List<string> Parts { get; set; } = new List<string>();

	public Dictionary<string, string> SlotOf { get; set; } = new Dictionary<string, string>();

	public string CoresSig { get; set; } = "";

	public Dictionary<string, FxFileRecord> Files { get; set; } = new Dictionary<string, FxFileRecord>(StringComparer.OrdinalIgnoreCase);

	public List<FxMetaJournalEntry> MetaJournal { get; set; } = new List<FxMetaJournalEntry>();

	public List<FxMuzzleJournalEntry> MuzzleJournal { get; set; } = new List<FxMuzzleJournalEntry>();

	public List<FxKillJournalEntry> KillJournal { get; set; } = new List<FxKillJournalEntry>();

	public List<FxVsJournalEntry> VsJournal { get; set; } = new List<FxVsJournalEntry>();

	public FxBloodRecord? Blood { get; set; }

	public string? Ammo { get; set; }

	public string? LampFx { get; set; }
}
