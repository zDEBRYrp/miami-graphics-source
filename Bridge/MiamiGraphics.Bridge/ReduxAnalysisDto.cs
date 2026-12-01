using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ReduxAnalysisDto(string ResolvedUpdateRpfPath, long SizeBytes, string TargetGtaVersion, Dictionary<string, ComponentInfoDto> Components, string TempWorkDir, string SourceSha256 = "", VectorMapDto? VectorMap = null, List<string>? ReduxSounds = null);
