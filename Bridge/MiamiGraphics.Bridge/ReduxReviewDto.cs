using System;

namespace MiamiGraphics.Bridge;

public sealed record ReduxReviewDto(string Id, string ReduxId, string UserId, string Username, string Role, int Rating, string Body, DateTime CreatedAt, string? AvatarUrl = null);
