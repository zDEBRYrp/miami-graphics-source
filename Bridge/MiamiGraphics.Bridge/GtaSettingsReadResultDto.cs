using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GtaSettingsReadResultDto(GtaSettingsModelDto Model, bool ExistedOnDisk, string SourcePath, IReadOnlyDictionary<string, string>? Raw = null);
