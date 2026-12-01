using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record DlcArmorYtdDto(string InternalPath, string FileName, List<string> InnerTextureNames, string? ParseError);
