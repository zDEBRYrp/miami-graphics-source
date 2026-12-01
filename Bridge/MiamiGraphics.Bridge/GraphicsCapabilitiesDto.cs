namespace MiamiGraphics.Bridge;

public sealed record GraphicsCapabilitiesDto(string Vendor, string GpuName, string RtxGen, string DriverVersionRaw, double NvidiaDriverVersion, bool HagsEnabled, bool SmoothMotionSupported, string SmoothMotionMinDriver, string Dlss5Tier, double Dlss5MinDriver, bool Dlss5DriverOk, bool MajesticInstalled, bool ModSupportEnabled);
