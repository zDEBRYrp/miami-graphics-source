using System;

namespace MiamiGraphics.Bridge;

public sealed record TracerSettingDto(string SourceKind, string? ModelFolderName, string? DonorReduxId, int R, int G, int B, Guid? DonorVersionId = null, bool TakeDonorBlood = false, bool UseCleanEffects = false, bool OverrideColor = false, bool ShowOwnTracers = false, string? FxCode = null);
