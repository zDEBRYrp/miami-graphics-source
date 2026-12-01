using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record UserGunpackDto(string Id, string OwnerId, string OwnerName, string Name, long DownloadCount, DateTime CreatedAt, List<CustomGunDto> Guns);
