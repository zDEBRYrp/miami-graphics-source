using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record MapCreatorSessionDto(bool Ok, string? Error, string? PreviewUrl, List<MapCreatorColourDto> Palette, bool BaseHasLabels, bool BaseHasZones, bool LabelsAdded, bool ZonesAdded, bool OverlayDonorAvailable, List<string> Warnings, bool LabelsRemoved = false, bool ZonesRemoved = false, bool Fort = false, MapCreatorLayersDto? Layers = null, string? LandRgba = null);
