namespace MiamiGraphics.Core.System;

public sealed record GameBackupMoveResult(bool Success, bool Active, GameBackupCheck? Check, int Items, string? Error);
