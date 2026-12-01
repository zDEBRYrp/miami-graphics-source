using System.Collections.Generic;

namespace MiamiGraphics.Core.PcDiag;

public sealed record NetAdapterInfo(string Name, string Description, string Kind, long LinkMbps, string LocalIp, string Gateway, IReadOnlyList<string> Dns, bool Dhcp, int? WifiSignalPct, string? WifiRadio, string? WifiBand, string? WifiChannel);
