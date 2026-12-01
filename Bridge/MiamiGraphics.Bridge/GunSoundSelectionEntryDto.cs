namespace MiamiGraphics.Bridge;

public sealed record GunSoundSelectionEntryDto(GunSoundRefDto? Normal, GunSoundRefDto? Suppressed, string? Tail = null, GunSoundEditDto? NormalEdit = null, GunSoundEditDto? SuppressedEdit = null, GunSoundMixDto? NormalMix = null, GunSoundMixDto? SuppressedMix = null, GunSoundSuppressorDto? SuppressedAuto = null);
