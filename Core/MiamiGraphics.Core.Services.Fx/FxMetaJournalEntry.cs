namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxMetaJournalEntry
{
	public string Weapon { get; set; } = "";

	public string Path { get; set; } = "";

	public FxTracerValue Before { get; set; } = new FxTracerValue(null, null, null);

	public FxTracerValue Wrote { get; set; } = new FxTracerValue(null, null, null);
}
