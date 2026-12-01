namespace MiamiGraphics.Core.PcDiag;

public sealed record NetworkInfo(bool HasWiredActive, bool HasWirelessActive, bool HasVpnActive, string ActiveAdapterName, string VpnAdapterName);
