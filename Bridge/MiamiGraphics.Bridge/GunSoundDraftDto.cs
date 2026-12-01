using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunSoundDraftDto(string Name, string Description, Dictionary<string, GunSoundSelectionEntryDto>? Selection, string? EditingPackId, string UpdatedAt);
