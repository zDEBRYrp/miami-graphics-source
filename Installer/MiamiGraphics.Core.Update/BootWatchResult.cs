using System;

namespace MiamiGraphics.Core.Update;

public sealed record BootWatchResult(BootVerdict Verdict, string Reason, TimeSpan Elapsed);
