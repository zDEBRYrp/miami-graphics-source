using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ReduxItemDto(string Id, string Name, string Author, string AuthorLink, string Description, string VideoUrl, string PreviewUrl, List<string> GalleryUrls, R2UrlsDto? R2Urls, long PatchSizeBytes, string PatchSha256, string TargetGtaVersion, List<string> SupportedServers, bool IsVerified, Dictionary<string, ComponentInfoDto> Components, DateTime UploadedAt, string UploadedBy, string Status, int ViewerPriority = 0, long DownloadCount = 0L, bool TagNew = false, bool TagBest = false, bool ArmorStandaloneInstallHidden = false, Dictionary<string, string>? ComponentScreenshots = null, Dictionary<string, List<string>>? ComponentGallery = null, Dictionary<string, Dictionary<string, string>>? ComponentVariants = null, List<string>? CoverRisk = null);
