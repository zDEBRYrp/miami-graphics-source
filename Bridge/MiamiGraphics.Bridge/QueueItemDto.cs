using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record QueueItemDto(string TempId, ReduxItemDto Metadata, string SourceUpdateRpfPath, string TempWorkDir, bool UploadToR2, string Status, int? Percent, string? CurrentPhase, string? ErrorMessage, DateTime AddedAt, List<VersionSpecDto>? Versions = null, string? AppendToReduxId = null, List<SkyStageEntryDto>? Sky = null, PreviewStageDto? Minimap = null, PreviewStageDto? Crosshair = null, List<PacksStageEntryDto>? Tracers = null, List<PacksStageEntryDto>? Blood = null, List<PacksStageEntryDto>? Mapping = null);
