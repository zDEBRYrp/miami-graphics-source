namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record GunSoundCheckIssue(string Wave, string Severity, string Code, string Message, bool CanFix);
