namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxKillJournalEntry
{
	public string File { get; set; } = "";

	public string Name { get; set; } = "";

	public int Index { get; set; }

	public string Before { get; set; } = "";

	public string Wrote { get; set; } = "";
}
