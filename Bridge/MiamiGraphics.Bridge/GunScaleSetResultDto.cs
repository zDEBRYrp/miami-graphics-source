namespace MiamiGraphics.Bridge;

public sealed record GunScaleSetResultDto(bool Success, GunScaleStateDto State, bool Applied, string? ErrorMessage);
