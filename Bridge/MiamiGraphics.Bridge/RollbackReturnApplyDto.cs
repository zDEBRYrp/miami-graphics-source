using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record RollbackReturnApplyDto(bool Ok, bool NeedConfirm, bool GameUpdated, IReadOnlyList<string> Conflicts, string? Message);
