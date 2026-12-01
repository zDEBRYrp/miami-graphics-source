namespace MiamiGraphics.Core.Services.GameFonts;

public sealed record GameFontBody(int Code, byte[] Data)
{
	public string Sha => GameFontLib.ShortSha(Data);
}
