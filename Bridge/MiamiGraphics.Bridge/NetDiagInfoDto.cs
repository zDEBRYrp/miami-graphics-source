using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record NetDiagInfoDto(string AdapterName, string AdapterDescription, string Kind, long LinkMbps, string LocalIp, string Gateway, List<string> Dns, bool Dhcp, int? WifiSignalPct, string? WifiRadio, string? WifiBand, string? WifiChannel);
