using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ScheduleStateDto(bool On, string? WorkJson, bool OwnSheet, IReadOnlyList<SchedulePresetDto> Presets, float DefaultScale, float BoardWidth, string? Error = null);
