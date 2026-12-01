using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ArmorLibraryItemDto(string Id, string Name, string Author, string Description, string GlbUrl, string ArmorRpfUrl, string InternalPath, long DownloadCount, int ViewerPriority, bool IsVerified, string Status, DateTime UploadedAt, List<string> SupportedServers, string? PreviewUrl = null, List<string>? PreviewVariants = null, bool HasMale = true, bool HasFemale = true);
