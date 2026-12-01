using System.Collections.Generic;

namespace MiamiGraphics.Core.System;

public sealed record GtaCopy(string Path, string Store, IReadOnlyList<string> Sources, string? Edition, string? ExeVersion, int? Build);
