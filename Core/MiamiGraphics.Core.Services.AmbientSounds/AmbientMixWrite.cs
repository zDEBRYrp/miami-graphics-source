namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed record AmbientMixWrite(byte[]? Bytes, AmbientMixState State, int Changed);
