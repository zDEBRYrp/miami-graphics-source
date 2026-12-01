namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed record TailInPlaceResult<T>(T? Value, bool Done, string? Reason, int Ops, long Ms);
