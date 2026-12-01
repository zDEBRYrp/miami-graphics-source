using System;

namespace MiamiGraphics.Bridge;

public sealed record FeaturedPickDto(int SlotIndex, string ReduxId, DateTime UpdatedAt, string Kind = "redux");
