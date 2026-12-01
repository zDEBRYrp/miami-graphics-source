using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record CarLogosStatusDto(bool Installed, bool ForeignPresent, IReadOnlyList<string> ForeignHits);
