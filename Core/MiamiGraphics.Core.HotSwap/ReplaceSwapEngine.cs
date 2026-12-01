using System.IO;
using MiamiGraphics.Core.System.Disk;

namespace MiamiGraphics.Core.HotSwap;

internal sealed class ReplaceSwapEngine : ISwapEngine
{
	public bool HasImage(string gtaRoot, string rel)
	{
		return File.Exists(HotSwapPaths.ModdedPath(gtaRoot, rel));
	}

	public bool IsArmed(string gtaRoot, string rel)
	{
		return File.Exists(HotSwapPaths.CleanPath(gtaRoot, rel));
	}

	public bool CanArm(string gtaRoot, string rel)
	{
		if (File.Exists(HotSwapPaths.ModdedPath(gtaRoot, rel)))
		{
			return !File.Exists(HotSwapPaths.CleanPath(gtaRoot, rel));
		}
		return false;
	}

	public bool CanDisarm(string gtaRoot, string rel)
	{
		return File.Exists(HotSwapPaths.CleanPath(gtaRoot, rel));
	}

	public void ArmOne(string gtaRoot, string rel)
	{
		HotSwapFileOps.ReplaceWithRetry(HotSwapPaths.ModdedPath(gtaRoot, rel), HotSwapPaths.GamePath(gtaRoot, rel), HotSwapPaths.CleanPath(gtaRoot, rel));
	}

	public void DisarmOne(string gtaRoot, string rel)
	{
		HotSwapFileOps.ReplaceWithRetry(HotSwapPaths.CleanPath(gtaRoot, rel), HotSwapPaths.GamePath(gtaRoot, rel), HotSwapPaths.ModdedPath(gtaRoot, rel));
	}

	public void FreezeOne(string gtaRoot, string rel, string cleanSource)
	{
		string text = HotSwapPaths.GamePath(gtaRoot, rel);
		string text2 = HotSwapPaths.ModdedPath(gtaRoot, rel);
		Directory.CreateDirectory(Path.GetDirectoryName(text2));
		File.Move(text, text2);
		try
		{
			GovernedCopy.CopyFile(cleanSource, text, overwrite: false);
		}
		catch
		{
			File.Move(text2, text);
			throw;
		}
	}

	public void UnfreezeOne(string gtaRoot, string rel)
	{
		UnfreezePaths(HotSwapPaths.ModdedPath(gtaRoot, rel), HotSwapPaths.GamePath(gtaRoot, rel), HotSwapPaths.CleanPath(gtaRoot, rel));
	}

	internal static void UnfreezePaths(string modded, string game, string clean)
	{
		if (File.Exists(modded))
		{
			if (File.Exists(clean))
			{
				File.Delete(clean);
			}
			if (File.Exists(game))
			{
				HotSwapFileOps.ReplaceWithRetry(modded, game, clean);
			}
			else
			{
				HotSwapLog.Write("unfreeze", game + ": файла игры нет - моды встают на место без замены");
				HotSwapFileOps.MoveOverwriteWithRetry(modded, game);
			}
			HotSwapFileOps.DeleteQuiet(clean);
		}
	}

	public void RollbackFreezeOne(string gtaRoot, string rel)
	{
		string text = HotSwapPaths.GamePath(gtaRoot, rel);
		string text2 = HotSwapPaths.ModdedPath(gtaRoot, rel);
		if (File.Exists(text2))
		{
			if (File.Exists(text))
			{
				File.Delete(text);
			}
			File.Move(text2, text);
		}
	}

	public void SanitizeOne(string gtaRoot, string rel)
	{
	}

	public string Describe(string gtaRoot, string rel)
	{
		bool flag = File.Exists(HotSwapPaths.GamePath(gtaRoot, rel));
		bool flag2 = File.Exists(HotSwapPaths.ModdedPath(gtaRoot, rel));
		bool flag3 = File.Exists(HotSwapPaths.CleanPath(gtaRoot, rel));
		return $"rename-движок: файл игры {(flag ? "есть" : "НЕТ")}, modded-копия {(flag2 ? "есть" : "нет")}, clean-копия {(flag3 ? "есть (= моды в игре)" : "нет (= в игре чистый)")}";
	}
}
