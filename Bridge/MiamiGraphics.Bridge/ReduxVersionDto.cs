using System;
using System.Collections.Generic;
using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record ReduxVersionDto(Guid Id, string ReduxId, int Slot, string Label, string? PatchUrl, long PatchSizeBytes, string? PatchSha256, string? TargetGtaVersion, Dictionary<string, ComponentInfoDto> Components, Dictionary<string, string> ComponentUrls, string? ManifestUrl, string? ComponentMapUrl, string? ContentInfoUrl, DateTime CreatedAt, DateTime UpdatedAt, string? SourceSha256 = null, JsonElement? Ships = null, JsonElement? CoverRisk = null);
