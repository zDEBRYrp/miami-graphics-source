namespace MiamiGraphics.Bridge;

public sealed record RendererProbeDto(string RendererPath, bool BaseDirExists, bool NodeExeExists, bool RenderJsExists, bool NodeModulesExists, long NodeModulesSizeMb, string? NodeVersion, string? NodeError, bool IsUsable, string? Summary, string? ActionableHint, bool ChromiumInstalled = false);
