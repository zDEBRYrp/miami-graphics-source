using System.Collections.Generic;
using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record ClimbsStateDto(bool GtaFound, IReadOnlyList<ClimbSetDto> Sets, bool Applied, bool Last, JsonElement? Installed, bool ZalazyEnabled, string ZalazyServer, string? Error = null);
