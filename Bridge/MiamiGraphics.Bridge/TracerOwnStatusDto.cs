namespace MiamiGraphics.Bridge;

public sealed record TracerOwnStatusDto(bool Found, string Mode, string? Wanted, bool Ours, bool CanClose, string[] Cores, bool Checked = true);
