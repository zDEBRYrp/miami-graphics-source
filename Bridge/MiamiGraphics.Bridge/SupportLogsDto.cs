namespace MiamiGraphics.Bridge;

public sealed record SupportLogsDto(string Code, string Url, int Files, long Bytes, int RequestedFiles = 0, long RequestedBytes = 0L, bool RequestedFailed = false);
