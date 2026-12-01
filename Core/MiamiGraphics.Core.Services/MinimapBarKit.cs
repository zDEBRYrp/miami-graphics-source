using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed record MinimapBarKit(string Id, SwfMatrix GroupSmall, SwfMatrix? GroupBig, SwfMatrix? BgSmall, SwfMatrix? BgBig, IReadOnlyList<MinimapBarKitPart> Parts, IReadOnlyDictionary<string, double>? Lum = null);
