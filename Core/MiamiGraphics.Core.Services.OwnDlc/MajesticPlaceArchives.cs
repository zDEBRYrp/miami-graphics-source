namespace MiamiGraphics.Core.Services.OwnDlc;

public sealed record MajesticPlaceArchives(string Id, string Folder, string File, string TxdFile, OwnDlcPart? Main, OwnDlcPart? Txds)
{
	public long Bytes => (Main?.Length ?? 0) + (Txds?.Length ?? 0);
}
