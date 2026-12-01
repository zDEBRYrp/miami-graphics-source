namespace MiamiGraphics.Bridge;

public sealed record ReticleSpecDto(bool Dot, double DotSize, double Gap, double Length, double Thickness, double Tilt, bool Outline, double OutlineWidth, int Opacity, int Scale, string ColorMain, string ColorAds, bool Permanent, double HipfireSeconds, string Code, bool Ring = false, double RingRadius = 10.0, double RingThickness = 1.5, ReticleWeaponOverrideDto[]? WeaponOverrides = null, string? ReloadLook = null, ReticleAnimDto? Anim = null, ReticleReloadDto? Reload = null, ReticleShapeDto? Shape = null, bool HitMarkerOff = false);
