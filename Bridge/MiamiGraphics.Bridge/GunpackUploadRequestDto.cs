namespace MiamiGraphics.Bridge;

public sealed record GunpackUploadRequestDto(string SourceDlcRpfPath, GunpackDto Metadata, bool UploadToR2);
