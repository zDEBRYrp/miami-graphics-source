namespace MiamiGraphics.Bridge;

public sealed record ComponentInfoDto(bool IsFound, string SourceRpf, string[] InternalPaths, string[] Flags, string? GlbUrl = null);
