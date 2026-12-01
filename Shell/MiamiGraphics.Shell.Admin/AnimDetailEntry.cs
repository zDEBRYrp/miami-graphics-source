using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed record AnimDetailEntry(string InternalName, string DisplayName, string PackId, List<AnimLooseDesc> Loose, string? UpdateDlcName, string? UpdateRelPath, string? UpdateBytesFile);
