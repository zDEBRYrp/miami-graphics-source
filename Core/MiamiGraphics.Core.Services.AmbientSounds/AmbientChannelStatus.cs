namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed record AmbientChannelStatus(string Id, int Level, string State, int Targets, int Own, int Reached);
