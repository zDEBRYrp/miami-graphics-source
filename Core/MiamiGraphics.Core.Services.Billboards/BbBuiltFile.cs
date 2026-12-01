namespace MiamiGraphics.Core.Services.Billboards;

public sealed record BbBuiltFile(string Name, byte[] Bytes, BillboardRoute Route, string? Dlc, string? ContainerRel, string? InnerPath);
