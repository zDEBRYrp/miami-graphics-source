using System.Collections.Generic;
using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record ClimbsApplyRequest(Dictionary<string, ClimbSlotLookDto> Slots, bool FixOverlaps, int LodDistance, List<int>? HiddenPlaces, JsonElement? Design, string? InstallServer);
