namespace MiamiGraphics.Bridge;

public sealed record MapCreatorPhotoDto(string ImageBase64, float CenterX, float CenterY, float Width, float RotationDeg, bool AboveLabels, int Order = 0, float? Z = null);
