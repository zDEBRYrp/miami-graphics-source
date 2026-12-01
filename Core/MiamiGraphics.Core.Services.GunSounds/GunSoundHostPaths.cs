using System;
using System.IO;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundHostPaths
{
	public const string BackupFileName = "patch2023_02_dlc.rpf";

	public string HostPath { get; }

	public string BackupPath { get; }

	public GunSoundHostPaths(string hostPath, string backupPath)
	{
		if (string.IsNullOrWhiteSpace(hostPath))
		{
			throw new ArgumentException("Не задан путь хоста", "hostPath");
		}
		if (string.IsNullOrWhiteSpace(backupPath))
		{
			throw new ArgumentException("Не задан путь копии", "backupPath");
		}
		HostPath = Path.GetFullPath(hostPath);
		BackupPath = Path.GetFullPath(backupPath);
	}

	public static GunSoundHostPaths ForGame(string gtaRoot, GunSoundTargets? targets = null)
	{
		if (targets == null)
		{
			targets = GunSoundTargets.Load();
		}
		return new GunSoundHostPaths(Path.Combine(gtaRoot, targets.Host.Rel.Replace('/', Path.DirectorySeparatorChar)), DefaultBackupPath());
	}

	public static string DefaultBackupPath()
	{
		return Path.Combine(AppDataRoot.BackupDir("gunsounds"), "patch2023_02_dlc.rpf");
	}
}
