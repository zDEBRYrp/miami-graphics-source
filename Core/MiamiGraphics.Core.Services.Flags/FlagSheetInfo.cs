namespace MiamiGraphics.Core.Services.Flags;

public sealed record FlagSheetInfo(string Id, string Set, string Sheet, int Width, int Height, int Levels, byte[] Dxt);
