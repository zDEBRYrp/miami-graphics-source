using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record RollbackReturnInfoDto(string Id, string Kind, string Label, string State, long CreatedAt, long? CommittedAt, long Bytes, IReadOnlyList<RollbackReturnItemDto> Items, IReadOnlyList<string> SourceIds, int MissedCount, IReadOnlyList<string> Missed, bool GameUpdated, IReadOnlyList<string> Conflicts);
