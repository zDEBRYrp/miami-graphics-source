using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ArmorCommunityItemDto(string Id, string Name, string Author, IReadOnlyList<string> Genders, string CoverUrl, int Installs, string CreatedAt);
