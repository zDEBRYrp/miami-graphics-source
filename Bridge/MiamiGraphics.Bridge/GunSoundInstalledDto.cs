using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunSoundInstalledDto(string? PackId, string? PackName, Dictionary<string, GunSoundSelectionEntryDto> Selection, string AppliedAt, List<string> Guns, List<string> Warnings);
