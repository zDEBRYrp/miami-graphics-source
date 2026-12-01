using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record VersionSpecDto(int Slot, string Label, string SourceUpdateRpfPath, string TempWorkDir, long SizeBytes, string TargetGtaVersion, Dictionary<string, ComponentInfoDto> Components, string SourceSha256);
