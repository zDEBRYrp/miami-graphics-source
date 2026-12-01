using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FxForeignDto(int OtherSlots, IReadOnlyList<string> OtherGuns, bool OldStudio, bool NoTracer, string? DonorTracers, string? DonorBlood, bool SmokeCut, int Orphans);
