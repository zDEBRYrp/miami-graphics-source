using System;

namespace MiamiGraphics.Bridge;

public sealed record HntCodeDto(string Code, HntPayloadDto Payload, string CreatedBy, DateTime CreatedAt, DateTime LastDownloadedAt, int DownloadsCount);
