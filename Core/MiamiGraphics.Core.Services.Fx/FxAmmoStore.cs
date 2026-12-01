using System.IO;
using System.Text;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxAmmoStore
{
	internal static string? DirOverride;

	private static string PathOf => Path.Combine(DirOverride ?? FxState.Root, "ammo.json");

	public static FxAmmoPart? Read()
	{
		try
		{
			return File.Exists(PathOf) ? FxAmmoPart.Parse(File.ReadAllText(PathOf)) : null;
		}
		catch
		{
			return null;
		}
	}

	public static void Write(FxAmmoPart? part)
	{
		string pathOf = PathOf;
		if (part == null)
		{
			try
			{
				if (File.Exists(pathOf))
				{
					File.Delete(pathOf);
				}
				return;
			}
			catch
			{
				return;
			}
		}
		Directory.CreateDirectory(Path.GetDirectoryName(pathOf));
		File.WriteAllText(pathOf + ".tmp", part.Json(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		File.Move(pathOf + ".tmp", pathOf, overwrite: true);
	}
}
