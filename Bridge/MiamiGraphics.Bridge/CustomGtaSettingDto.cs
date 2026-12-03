namespace MiamiGraphics.Bridge;

public sealed record CustomGtaSettingDto(string Id, string Name, string CreatedAt, string UpdatedAt, GtaSettingsModelDto Model, bool ScreenChosen = false);
