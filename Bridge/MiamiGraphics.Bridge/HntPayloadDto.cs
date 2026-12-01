using System;
using System.Collections.Generic;
using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record HntPayloadDto(string? ReduxId, Guid? ReduxVersionId, string? ReduxName, string? ReduxAuthor, string? GunpackId, string? GunpackName, List<HntSelectedGunDto> SelectedGuns, JsonElement? Extras, HntComponentRefDto? Armor = null, HntComponentRefDto? Minimap = null, HntComponentRefDto? Reticle = null, HntComponentRefDto? Sounds = null, HntComponentRefDto? BigMap = null, int? Format = null, List<HntItemDto>? Items = null, List<HntSkippedDto>? NotShared = null);
