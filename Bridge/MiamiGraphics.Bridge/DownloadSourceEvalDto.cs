namespace MiamiGraphics.Bridge;

public sealed record DownloadSourceEvalDto(bool EuWorks, double? Mbps, bool ZapretConfigured, bool ZapretRestarted, string? Message);
