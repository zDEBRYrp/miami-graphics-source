using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FxVerifyDto(bool Passed, IReadOnlyList<FxVerifyCheckDto> Checks);
