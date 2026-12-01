namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed record ReduxPatchFetch(bool Ok, string Source, string? ActualSha256, bool CachePurged);
