namespace MiamiGraphics.Core.System;

public sealed record GameBackupCheck(GameBackupRefusal Refusal, string? Detail, long NeedBytes, long FreeBytes, string? FileSystem)
{
	public bool Ok => Refusal == GameBackupRefusal.None;
}
