namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record SoundVideoReference(string WeaponKey, string Mode, float[] Wave, int SampleRate, bool IsAuto, int FireRateMs);
