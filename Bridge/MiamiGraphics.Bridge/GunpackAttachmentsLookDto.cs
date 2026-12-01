using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunpackAttachmentsLookDto(string Look, IReadOnlyList<string> Visible, IReadOnlyList<string> Invisible, string Source);
