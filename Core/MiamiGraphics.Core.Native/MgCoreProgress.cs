namespace MiamiGraphics.Core.Native;

public readonly record struct MgCoreProgress(ulong Job, string Phase, float Fraction, string Detail);
