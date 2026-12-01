namespace MiamiGraphics.Bridge;

public sealed record GtaAdvancedSettingsDto(int Tessellation, int AnisotropicFiltering, int Ssao, int ShadowSoftShadows, double ShadowSplitZStart, double ShadowSplitZEnd, bool UltraShadows, bool ShadowParticles, bool ShadowLongShadows, bool ReflectionMipBlur, int DxVersion, bool Dof, bool HdStreaming, double MotionBlur, bool FogVolumes);
