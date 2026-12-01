using System.Collections.Generic;

namespace MiamiGraphics.Core.Injector;

public sealed record DeclarationCheck(bool Ok, IReadOnlyList<string> Declared, IReadOnlyList<string> Missing, string Error);
