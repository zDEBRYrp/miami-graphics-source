using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed record MinimapBlipIcons(int Schema = 1, bool HideAll = false, List<BlipIconEdit>? Items = null);
