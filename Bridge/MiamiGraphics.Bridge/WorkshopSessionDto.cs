using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record WorkshopSessionDto(string DraftId, string? CustomGunId, string DisplayName, string BaseName, string WeaponPrefix, string Category, string? GlbUrl, List<WorkshopTextureDto> Textures);
