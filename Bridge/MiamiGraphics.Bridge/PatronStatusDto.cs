namespace MiamiGraphics.Bridge;

public sealed record PatronStatusDto(bool Ok, bool Registered, bool Requested, string? Status);
