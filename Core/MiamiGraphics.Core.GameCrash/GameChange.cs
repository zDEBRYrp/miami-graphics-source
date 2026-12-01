using System;

namespace MiamiGraphics.Core.GameCrash;

public sealed record GameChange(DateTime AtUtc, string Kind, string Area, string Name, string Command, bool Removal);
