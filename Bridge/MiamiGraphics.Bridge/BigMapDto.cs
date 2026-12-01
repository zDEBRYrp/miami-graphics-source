using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record BigMapDto(string Id, string Name, string Author, string AuthorLink, string Description, string PreviewUrl, List<string> GalleryUrls, string VideoUrl, List<string> SupportedServers, long SizeBytes, string PackFormat, long DownloadCount, bool IsVerified, DateTime? UploadedAt = null);
