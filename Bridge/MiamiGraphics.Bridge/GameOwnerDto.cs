namespace MiamiGraphics.Bridge;

public sealed record GameOwnerDto(string MyBranch, string? OwnerBranch, string? OwnerVersion, string? OwnerAt, bool OtherInstalled, bool WriteBusy);
