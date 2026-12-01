using System;

namespace MiamiGraphics.Bridge;

public sealed record BigMapReviewDto(string Id, string MapId, string UserId, string Username, string Role, int Rating, string Body, DateTime CreatedAt, string? AvatarUrl = null);
