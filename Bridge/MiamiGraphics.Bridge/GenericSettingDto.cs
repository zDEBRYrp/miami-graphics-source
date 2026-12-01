using System;

namespace MiamiGraphics.Bridge;

public sealed record GenericSettingDto(string Kind, string? LibraryItemId, string? DonorReduxId, Guid? DonorVersionId = null, string? ArmorLibraryId = null, string? CustomSpecJson = null, string[]? Parts = null);
