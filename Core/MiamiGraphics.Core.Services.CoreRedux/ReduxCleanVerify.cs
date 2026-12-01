namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed record ReduxCleanVerify(bool Ok, string? Key = null, string? What = null);
