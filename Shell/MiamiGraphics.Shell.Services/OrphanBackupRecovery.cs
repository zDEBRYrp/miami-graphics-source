using System;
using System.IO;
using System.Linq;
using MiamiGraphics.Core.Services.GunSounds;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Shell.Services;

public static class OrphanBackupRecovery
{
	private static readonly string[] ObsoleteRollbackCopies = new string[7] { "*.prestage", "*.swap_rollback", "*.layout_rollback", "*.tweaks_rollback", "*.gfx_rollback", "*.restore_rollback", "*.awc_rollback" };

	public static void Run()
	{
		try
		{
			string text = new HardwareLocator().FindGtaPath();
			if (string.IsNullOrWhiteSpace(text) || !Directory.Exists(text))
			{
				return;
			}
			string[] source = new string[7]
			{
				Path.Combine(text, "update"),
				Path.Combine(text, "update", "x64", "dlcpacks", "miami_weapon", "dlc.rpf"),
				Path.Combine(text, "update", "x64", "dlcpacks"),
				Path.Combine(text, "x64", "audio", "sfx"),
				Path.Combine(text, "mods", "update"),
				Path.Combine(text, "mods", "update", "x64", "dlcpacks"),
				Path.Combine(text, "mods", "x64", "audio", "sfx")
			};
			int num = 0;
			int num2 = 0;
			foreach (string item in source.Where(Directory.Exists))
			{
				try
				{
					foreach (string item2 in Directory.EnumerateFiles(item, "*.bak", SearchOption.TopDirectoryOnly))
					{
						string text2 = item2.Substring(0, item2.Length - 4);
						try
						{
							if (!File.Exists(text2))
							{
								File.Move(item2, text2);
								num++;
							}
							else
							{
								File.Delete(item2);
								num2++;
							}
						}
						catch (Exception)
						{
						}
					}
					foreach (string item3 in Directory.EnumerateFiles(item, "*.hnt_temp", SearchOption.TopDirectoryOnly))
					{
						try
						{
							File.Delete(item3);
							num2++;
						}
						catch (Exception)
						{
						}
					}
				}
				catch (Exception)
				{
				}
			}
			foreach (var (path, searchOption) in new (string, SearchOption)[5]
			{
				(Path.Combine(text, "update"), SearchOption.TopDirectoryOnly),
				(Path.Combine(text, "mods", "update"), SearchOption.TopDirectoryOnly),
				(Path.Combine(text, "update", "x64", "dlcpacks"), SearchOption.AllDirectories),
				(Path.Combine(text, "mods", "update", "x64", "dlcpacks"), SearchOption.AllDirectories),
				(Path.Combine(text, "x64", "audio", "sfx"), SearchOption.TopDirectoryOnly)
			}.Where(((string, SearchOption) d) => Directory.Exists(d.Item1)))
			{
				try
				{
					foreach (string item4 in Directory.EnumerateFiles(path, "*.undo", searchOption))
					{
						if (!item4.EndsWith(".undo", StringComparison.OrdinalIgnoreCase))
						{
							continue;
						}
						string text3 = item4;
						int length = ".undo".Length;
						string text4 = text3.Substring(0, text3.Length - length);
						try
						{
							ArchiveFixOrphans.Kill(text4);
							if (RpfUndoLog.RecoverPending(text4))
							{
								num++;
								SessionLog.Warn("orphan-bak", Path.GetFileName(text4) + " возвращён по журналу отката после прерванной записи");
							}
						}
						catch (Exception ex4)
						{
							SessionLog.Warn("orphan-bak", "журнал отката " + item4 + " не применён: " + ex4.Message);
						}
					}
				}
				catch (Exception)
				{
				}
			}
			try
			{
				if (GunSoundHostService.RecoverInterruptedSwap(text, (string s) =>
				{
				}))
				{
					num++;
					SessionLog.Warn("orphan-bak", "patch2023_02/dlc.rpf возвращён из .mgold после прерванной подмены");
				}
			}
			catch (Exception)
			{
			}
			foreach (string item5 in new string[2]
			{
				Path.Combine(text, "update"),
				Path.Combine(text, "mods", "update")
			}.Where(Directory.Exists))
			{
				try
				{
					string[] obsoleteRollbackCopies = ObsoleteRollbackCopies;
					foreach (string searchPattern in obsoleteRollbackCopies)
					{
						foreach (string item6 in Directory.EnumerateFiles(item5, searchPattern, SearchOption.TopDirectoryOnly))
						{
							try
							{
								File.Delete(item6);
								num2++;
								SessionLog.Info("orphan-bak", "убрана старая точка восстановления " + Path.GetFileName(item6));
							}
							catch (Exception)
							{
							}
						}
					}
					string path2 = Path.Combine(item5, "x64", "dlcpacks");
					if (!Directory.Exists(path2))
					{
						continue;
					}
					foreach (string item7 in Directory.EnumerateFiles(path2, "*.awc_rollback", SearchOption.AllDirectories))
					{
						try
						{
							File.Delete(item7);
							num2++;
						}
						catch (Exception)
						{
						}
					}
				}
				catch (Exception)
				{
				}
			}
			if (num <= 0)
			{
				_ = 0;
			}
		}
		catch (Exception)
		{
		}
	}
}
