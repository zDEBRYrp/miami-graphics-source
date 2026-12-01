namespace MiamiGraphics.Bridge;

public sealed record GunSoundMixLayerDto(GunSoundRefDto? Ref = null, string Role = "extra", double GainDb = 0.0, double DelayMs = 0.0, double PitchSt = 0.0, double LowCutHz = 0.0, double HighCutHz = 0.0, double LengthMs = 0.0, bool Mute = false, bool Solo = false);
