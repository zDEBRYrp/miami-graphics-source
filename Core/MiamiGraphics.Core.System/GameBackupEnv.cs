using System;
using System.IO;
using MiamiGraphics.Core.Update;

namespace MiamiGraphics.Core.System;

public sealed class GameBackupEnv
{
	public required string ThisVersion { get; set; }

	public Func<bool> OtherBranchInstalled { get; set; } = () => Directory.Exists(AppDataRoot.OtherBranchDataRoot);

	public Func<string?> BootOkVersion { get; set; } = () => BootTrial.ReadBootOk()?.Version;

	public Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

	public static GameBackupEnv Current(string version)
	{
		return new GameBackupEnv
		{
			ThisVersion = version
		};
	}
}
