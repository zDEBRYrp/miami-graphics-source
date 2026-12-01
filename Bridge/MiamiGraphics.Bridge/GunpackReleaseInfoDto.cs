using System;

namespace MiamiGraphics.Bridge;

public sealed record GunpackReleaseInfoDto(string GunpackId, DateTime? ReleaseAt, DateTime ServerNowUtc, long SecondsLeft, bool Locked);
