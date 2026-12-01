using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record DlcArmorImportRequestDto(string DlcRpfPath, string YddInternalPath, string Name, string? Author, bool ApplyAutoFix, string? RenameYtdFileName, string? RenameOldTextureName, string? RenameNewTextureName, IReadOnlyList<DlcArmorExtraSourceDto>? ExtraSources = null);
