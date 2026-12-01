using System;

namespace MiamiGraphics.Shell.Bridge;

public sealed record StockJobDto(string Kind, string State, string? Phase, int Done, int Total, long BytesDone, long BytesTotal, string? File, string? Error, string? Detail, DateTime StartedAtUtc, object? Result);
