using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunpackAttachmentsCatalogDto(Dictionary<string, string> Packs, Dictionary<string, string> UserPacks);
