using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GtaCopyDto(string Path, string Store, List<string> Sources, string? Edition, string? ExeVersion, int? Build, bool Selected);
