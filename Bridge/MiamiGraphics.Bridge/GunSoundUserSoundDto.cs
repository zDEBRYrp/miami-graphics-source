namespace MiamiGraphics.Bridge;

public sealed record GunSoundUserSoundDto(string Id, string WeaponKey, string Mode, string Name, int DurationMs, int SampleRate, string CreatedAt, string? UploadedVariantId = null);
