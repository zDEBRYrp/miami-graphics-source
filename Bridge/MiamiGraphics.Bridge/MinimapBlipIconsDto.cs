using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record MinimapBlipIconsDto(int Schema = 1, bool HideAll = false, List<BlipIconEditDto>? Items = null);
