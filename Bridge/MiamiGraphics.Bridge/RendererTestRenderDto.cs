namespace MiamiGraphics.Bridge;

public sealed record RendererTestRenderDto(bool Success, long ElapsedMs, long? OutputBytes, string? OutputPath, string? StdoutTail, string? StderrTail, string? ErrorMessage);
