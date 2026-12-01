namespace MiamiGraphics.Core.PcDiag;

public sealed record ServiceStateInfo(string Name, bool Exists, bool Running, string StartMode);
