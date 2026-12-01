using System;

namespace MiamiGraphics.Bridge;

public sealed record MinimapSettingDto(bool Enabled, string HpColor, string ArmorColor, string AspectRatio, string Position, string? PngOverlayPath, string? ImportedFromReduxId, Guid? DonorVersionId = null, string? LibraryItemId = null, int[]? RangeRingsMeters = null, MinimapTweaksDto? Tweaks = null, bool StockGta = false);
