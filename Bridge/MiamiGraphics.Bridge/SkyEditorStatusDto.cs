namespace MiamiGraphics.Bridge;

public sealed record SkyEditorStatusDto(bool GtaFound, string SettingsJson, string State, string? AppliedAt, bool Objects, string? Error = null);
