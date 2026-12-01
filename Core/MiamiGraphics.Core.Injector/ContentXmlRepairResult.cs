using System.Collections.Generic;

namespace MiamiGraphics.Core.Injector;

public sealed record ContentXmlRepairResult(bool Changed, IReadOnlyList<string> Removed, IReadOnlyList<string> Left, string Error);
