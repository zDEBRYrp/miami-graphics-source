namespace MiamiGraphics.Core.Services.GunSounds;

public readonly record struct GunSoundLeaf(uint SoundHash, uint ContainerHash, string? Container, uint StreamId);
