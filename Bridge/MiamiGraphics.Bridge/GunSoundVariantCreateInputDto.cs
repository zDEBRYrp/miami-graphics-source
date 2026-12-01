namespace MiamiGraphics.Bridge;

public sealed record GunSoundVariantCreateInputDto(string WeaponKey, string Mode, string Name, string Source, string? SourceLibraryId, string WavPath);
