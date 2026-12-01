using System;

namespace MiamiGraphics.Bridge;

public sealed record UserProfileDto(string Id, string Username, string? Email, string Role, string? AvatarUrl, DateTime CreatedAt);
