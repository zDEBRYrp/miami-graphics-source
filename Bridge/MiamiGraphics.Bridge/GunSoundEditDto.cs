namespace MiamiGraphics.Bridge;

public sealed record GunSoundEditDto(double VolumeDb = 0.0, double PitchSt = 0.0, double LowDb = 0.0, double MidDb = 0.0, double HighDb = 0.0, double LowCutHz = 0.0, double HighCutHz = 0.0, double Punch = 0.0, double Drive = 0.0, double TrimStartMs = 0.0, double TrimEndMs = 0.0, double FadeInMs = 0.0, double FadeOutMs = 0.0, double Comp = 0.0, double Room = 0.0, double RoomSize = 0.0);
