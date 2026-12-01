using System;

namespace MiamiGraphics.Bridge;

public sealed record CustomRoadsWorkDto(string Id, string Name, string LookJson, string? Thumb, DateTime CreatedAt, DateTime UpdatedAt, string? Code);
