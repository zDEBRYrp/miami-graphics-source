using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed record MinimapBarKitPart(string? Name, int Depth, SwfMatrix M, int[]? Cx, int Clip, bool Bg, IReadOnlyList<MinimapBarKitFrame> Frames, IReadOnlyList<int> Seq);
