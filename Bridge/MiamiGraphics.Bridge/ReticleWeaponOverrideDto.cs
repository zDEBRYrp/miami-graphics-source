namespace MiamiGraphics.Bridge;

public sealed record ReticleWeaponOverrideDto(string Weapon, bool Dot, double DotSize, double Gap, double Length, double Thickness, double Tilt, bool Outline, double OutlineWidth, bool Ring = false, double RingRadius = 10.0, double RingThickness = 1.5, string? ColorMain = null, ReticleShapeDto? Shape = null);
