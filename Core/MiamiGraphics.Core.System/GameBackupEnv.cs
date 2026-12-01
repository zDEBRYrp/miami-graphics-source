using System;
using System.IO;
using MiamiGraphics.Core.Update;

namespace MiamiGraphics.Core.System;

public sealed class GameBackupEnv
{
	public required string ThisVersion { get; init; }

	public Func<bool> OtherBranchInstalled { get; init; } = () => Directory.Exists(AppDataRoot.OtherBranchDataRoot);

	public Func<string?> BootOkVersion { get; init; } = () => BootTrial.ReadBootOk()?.Version;

	public Func<DateTime> UtcNow { get; init; } = () => DateTime.UtcNow;

	public static GameBackupEnv Current(string version)
	{
		return new GameBackupEnv
		{
			ThisVersion = version
		};
	}
}
