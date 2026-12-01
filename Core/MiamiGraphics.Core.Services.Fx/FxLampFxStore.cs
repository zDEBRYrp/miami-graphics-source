using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxLampFxStore
{
	internal static string? DirOverride;

	private static string Root => DirOverride ?? FxState.Root;

	private static string PathOf => Path.Combine(Root, "lamp_fx.json");

	private static string ImageDir => Path.Combine(Root, "lamp_fx");

	public static FxLampFxPart? Read()
	{
		try
		{
			FxLampFxPart fxLampFxPart = (File.Exists(PathOf) ? FxLampFxPart.Parse(File.ReadAllText(PathOf)) : null);
			return (fxLampFxPart != null && fxLampFxPart.Image != null && ImageBytes(fxLampFxPart) == null) ? null : fxLampFxPart;
		}
		catch
		{
			return null;
		}
	}

	public static void Write(FxLampFxPart? part)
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
		Directory.CreateDirectory(Root);
		File.WriteAllText(pathOf + ".tmp", part.Json(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		File.Move(pathOf + ".tmp", pathOf, overwrite: true);
	}

	public static string PutImage(byte[] png)
	{
		string text = Convert.ToHexString(SHA256.HashData(png)).ToLowerInvariant();
		Directory.CreateDirectory(ImageDir);
		string path = Path.Combine(ImageDir, text + ".png");
		if (!File.Exists(path))
		{
			File.WriteAllBytes(path, png);
		}
		return text;
	}

	public static byte[]? ImageBytes(FxLampFxPart part)
	{
		if (part.Image == null)
		{
			return null;
		}
		string path = Path.Combine(ImageDir, part.Image + ".png");
		if (!File.Exists(path))
		{
			return null;
		}
		return File.ReadAllBytes(path);
	}
}
