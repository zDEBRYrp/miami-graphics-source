using System;

namespace MiamiGraphics.Bridge;

public sealed record CustomizationDraftDto(string ReduxId, GenericSettingDto Bloodfx, GenericSettingDto Crosshair, GenericSettingDto Timecycle, GenericSettingDto Armor, GenericSettingDto Arena, MinimapSettingDto Minimap, TracerSettingDto Tracers, Guid? BaseVersionId = null, bool ZalazyEnabled = false, string ZalazyServer = "gta5rp", bool SmokeEnabled = false, bool NoTracerEnabled = false, string NoTracerCategories = "", bool NoTracerKeepSnipers = false, string TracerStudio = "", bool FastJoinEnabled = false, bool GreenZoneEnabled = false, bool NoBackpackEnabled = false, bool BigMapEnabled = false, string? BigMapId = null, string? BigMapName = null, bool FastJoinUserInstalled = false, bool CarLogosEnabled = false, bool ProstrelEnabled = false, bool MiamiOptEnabled = false, bool MiamiOptTexEnabled = false, bool MclEnabled = false, string? MclVariant = null, bool GpsRoutesEnabled = false, bool? MclAnalog = null, bool MclHatemodsOff = false, GenericSettingDto? KillFx = null, string? TimecycleEditJson = null, string? VisualSettingsEditJson = null, bool ReduxOptOff = false, string? ReduxOptDonorId = null, Guid? ReduxOptDonorVersionId = null, string? ReduxOptDonorName = null, bool CaptZonesEnabled = false, string? CaptZonesVariant = null, string[]? OtherTweaks = null, bool? ZapretkiEnabled = null, string? ZapretkiServer = null, string? CaptZonesLook = null, string? ProstrelLook = null)
{
    public MinimapSettingDto Minimap { get; set; } = Minimap;
    public bool ReduxOptOff { get; set; } = ReduxOptOff;
}
