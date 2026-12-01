using System.Collections.Generic;

namespace MiamiGraphics.Shell.Services;

public sealed record GpuAccelInfoDto(string Mode, bool SoftwareFallback, List<GpuAdapterDto> Adapters, bool Hybrid, string? DiscreteName, bool NeedsRestart, string? AppliedMode);
