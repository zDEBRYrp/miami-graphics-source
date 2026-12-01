using System;

namespace MiamiGraphics.Bridge;

public sealed record UserBuildReviewDto(string Id, string UserBuildId, string UserId, string Username, string Role, int Rating, string Body, DateTime CreatedAt, string? AvatarUrl = null);
