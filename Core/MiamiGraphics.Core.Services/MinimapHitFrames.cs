using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed record MinimapHitFrames(IReadOnlyList<(int Width, int Height, byte[] Rgba)> Frames, IReadOnlyList<double> DelaysSec);
