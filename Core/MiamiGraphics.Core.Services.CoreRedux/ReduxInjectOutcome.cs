namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed record ReduxInjectOutcome(bool Ok, string Path, string? Error, CoreReduxResult? Core, bool LegacyPrepared);
