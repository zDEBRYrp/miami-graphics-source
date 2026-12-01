using System;

namespace MiamiGraphics.Shell.Repositories;

public sealed record GunSoundGunRecord(string WeaponKey, string DisplayName, string Category, string? PreviewUrl, int SortOrder, bool Enabled, DateTime UpdatedAt);
