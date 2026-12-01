namespace MiamiGraphics.Bridge;

public sealed record GunSoundVariantDto(string Id, string? WeaponKey, string Mode, string Name, string Source, string OwnerName, string WaveUrl, int DurationMs, int SampleRate, string CreatedAt, string? SourceLibraryId = null);
