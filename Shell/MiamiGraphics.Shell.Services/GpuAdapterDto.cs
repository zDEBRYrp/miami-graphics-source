namespace MiamiGraphics.Shell.Services;

public sealed record GpuAdapterDto(string Name, string Vendor, long DedicatedMb, bool Integrated);
