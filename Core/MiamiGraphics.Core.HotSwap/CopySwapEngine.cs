using System.IO;

namespace MiamiGraphics.Core.HotSwap;

internal sealed class CopySwapEngine : ISwapEngine
{
	private enum Slot
	{
		Missing,
		Armed,
		Clean,
		Unknown
	}

	private static Slot Probe(string gtaRoot, string rel)
	{
		string text = HotSwapPaths.GamePath(gtaRoot, rel);
		if (!File.Exists(text))
		{
			return Slot.Missing;
		}
		if (HotSwapFileOps.StampEq(text, HotSwapPaths.ModdedPath(gtaRoot, rel)))
		{
			return Slot.Armed;
		}
		if (HotSwapFileOps.StampEq(text, HotSwapPaths.CleanPath(gtaRoot, rel)))
		{
			return Slot.Clean;
		}
		return Slot.Unknown;
	}

	public bool HasImage(string gtaRoot, string rel)
	{
		return File.Exists(HotSwapPaths.ModdedPath(gtaRoot, rel));
	}

	public bool IsArmed(string gtaRoot, string rel)
	{
		return Probe(gtaRoot, rel) == Slot.Armed;
	}

	public bool CanArm(string gtaRoot, string rel)
	{
		if (File.Exists(HotSwapPaths.ModdedPath(gtaRoot, rel)))
		{
			return Probe(gtaRoot, rel) != Slot.Armed;
		}
		return false;
	}

	public bool CanDisarm(string gtaRoot, string rel)
	{
		if (File.Exists(HotSwapPaths.CleanPath(gtaRoot, rel)))
		{
			return Probe(gtaRoot, rel) == Slot.Armed;
		}
		return false;
	}

	public void ArmOne(string gtaRoot, string rel)
	{
		string text = HotSwapPaths.GamePath(gtaRoot, rel);
		string text2 = HotSwapPaths.ModdedPath(gtaRoot, rel);
		string text3 = HotSwapPaths.CleanPath(gtaRoot, rel);
		if (File.Exists(text2) && Probe(gtaRoot, rel) != Slot.Armed)
		{
			if (!File.Exists(text3) && File.Exists(text))
			{
				HotSwapFileOps.CopyThroughTemp(text, text3);
			}
			HotSwapFileOps.CopyThroughTemp(text2, text);
		}
	}

	public void DisarmOne(string gtaRoot, string rel)
	{
		string text = HotSwapPaths.CleanPath(gtaRoot, rel);
		if (File.Exists(text) && Probe(gtaRoot, rel) != Slot.Clean)
		{
			HotSwapFileOps.CopyThroughTemp(text, HotSwapPaths.GamePath(gtaRoot, rel));
		}
	}

	public void FreezeOne(string gtaRoot, string rel, string cleanSource)
	{
		string text = HotSwapPaths.GamePath(gtaRoot, rel);
		HotSwapFileOps.CopyThroughTemp(text, HotSwapPaths.ModdedPath(gtaRoot, rel), 12, governed: true);
		HotSwapFileOps.CopyThroughTemp(cleanSource, HotSwapPaths.CleanPath(gtaRoot, rel), 12, governed: true);
		HotSwapFileOps.CopyThroughTemp(cleanSource, text, 12, governed: true);
	}

	public void UnfreezeOne(string gtaRoot, string rel)
	{
		ModsBackAndDropImage(gtaRoot, rel, governed: true);
	}

	public void RollbackFreezeOne(string gtaRoot, string rel)
	{
		ModsBackAndDropImage(gtaRoot, rel, governed: false);
	}

	private static void ModsBackAndDropImage(string gtaRoot, string rel, bool governed)
	{
		string dest = HotSwapPaths.GamePath(gtaRoot, rel);
		string text = HotSwapPaths.ModdedPath(gtaRoot, rel);
		string path = HotSwapPaths.CleanPath(gtaRoot, rel);
		if (File.Exists(text))
		{
			if (Probe(gtaRoot, rel) != Slot.Armed)
			{
				HotSwapFileOps.CopyThroughTemp(text, dest, 12, governed);
			}
			HotSwapFileOps.DeleteQuiet(text);
			HotSwapFileOps.DeleteQuiet(path);
			DropTemps(gtaRoot, rel);
		}
	}

	public void SanitizeOne(string gtaRoot, string rel)
	{
		DropTemps(gtaRoot, rel);
	}

	public string Describe(string gtaRoot, string rel)
	{
		bool flag = File.Exists(HotSwapPaths.ModdedPath(gtaRoot, rel));
		bool flag2 = File.Exists(HotSwapPaths.CleanPath(gtaRoot, rel));
		string value = Probe(gtaRoot, rel) switch
		{
			Slot.Missing => "Missing (файла игры нет)", 
			Slot.Armed => "Armed (в игре моды)", 
			Slot.Clean => "Clean (в игре чистый)", 
			_ => "Unknown (файл игры не совпал ни с одной копией - похоже, игру обновил RGL)", 
		};
		return $"copy-движок: Probe={value}, modded-копия {(flag ? "есть" : "нет")}, clean-копия {(flag2 ? "есть" : "нет")}";
	}

	private static void DropTemps(string gtaRoot, string rel)
	{
		HotSwapFileOps.SanitizeTemp(HotSwapPaths.GamePath(gtaRoot, rel));
		HotSwapFileOps.SanitizeTemp(HotSwapPaths.ModdedPath(gtaRoot, rel));
		HotSwapFileOps.SanitizeTemp(HotSwapPaths.CleanPath(gtaRoot, rel));
	}
}
