namespace MiamiGraphics.Bridge;

public sealed record TesterGateDto(bool Ok, string? Error, string? Label, string? Tag, string? Message = null);
