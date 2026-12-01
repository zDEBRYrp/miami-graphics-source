namespace MiamiGraphics.Bridge;

public sealed record DlcArmorImportResultDto(bool Success, string? ArmorId, string? ArmorRpfUrl, string? GlbUrl, string? ErrorMessage);
