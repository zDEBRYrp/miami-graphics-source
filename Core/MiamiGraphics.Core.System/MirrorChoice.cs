using System;

namespace MiamiGraphics.Core.System;

public sealed record MirrorChoice(string Name, Uri BaseUri, double? SpeedMbPerSecond, bool PoorInternetLikely);
