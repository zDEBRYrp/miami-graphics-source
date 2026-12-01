using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunSoundPackSaveInputDto(string? Id, string Name, string Description, Dictionary<string, GunSoundSelectionEntryDto>? Selection);
