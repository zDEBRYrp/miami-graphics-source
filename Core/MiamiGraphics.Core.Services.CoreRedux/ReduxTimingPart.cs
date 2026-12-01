namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed record ReduxTimingPart(string Key, long Ms, string Via, bool Ok);
