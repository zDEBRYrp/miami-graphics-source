using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record CustomRoadsInventoryDto(string Base, int Dicts, int Sheets, long Bytes, IReadOnlyList<CustomRoadsPartCountDto> Parts, int Failed, long NeedBytes, long FreeBytes, IReadOnlyList<CustomRoadsGroupCountDto>? Groups = null);
