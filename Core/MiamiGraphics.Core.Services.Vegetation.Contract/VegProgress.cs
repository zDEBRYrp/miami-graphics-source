namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public sealed record VegProgress(string Op, string Phase, int Done, int Total, string? File = null);
