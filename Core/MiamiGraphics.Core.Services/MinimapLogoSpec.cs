using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed record MinimapLogoSpec(IReadOnlyList<(int Width, int Height, byte[] Rgba)> Frames, IReadOnlyList<double> DelaysSec, double? X, double? Y, double W, int AlphaPct = 100, double RotDeg = 0.0);
