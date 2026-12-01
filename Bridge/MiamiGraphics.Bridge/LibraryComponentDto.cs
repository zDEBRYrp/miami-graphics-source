using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record LibraryComponentDto(string Id, string Type, string Name, string Author, string Description, string R2Url, string Sha256, long SizeBytes, string SourceRpfVersion, string UploadedBy, DateTime UploadedAt, string PreviewUrl = "", List<string>? GalleryUrls = null, string PreviewVideoUrl = "", Dictionary<string, string>? PreviewVariants = null, List<LibraryVideoTimecodeDto>? VideoTimecodes = null);
