using System.IO;
using ImageMagick;

namespace MiamiGraphics.Core.Services;

public static class GifShrink
{
	private const int MaxFrames = 120;

	private static readonly uint[] Sides = new uint[5] { 256u, 200u, 160u, 128u, 96u };

	public static byte[]? Shrink(byte[] gif, int maxBytes)
	{
		try
		{
			using MagickImageCollection magickImageCollection = new MagickImageCollection(gif);
			if (magickImageCollection.Count <= 1)
			{
				return null;
			}
			magickImageCollection.Coalesce();
			while (magickImageCollection.Count > 120)
			{
				magickImageCollection.RemoveAt(magickImageCollection.Count - 1);
			}
			uint[] sides = Sides;
			foreach (uint num in sides)
			{
				using MagickImageCollection magickImageCollection2 = new MagickImageCollection();
				foreach (IMagickImage<ushort> item in magickImageCollection)
				{
					MagickImage magickImage = (MagickImage)item.Clone();
					if (magickImage.Width > num || magickImage.Height > num)
					{
						magickImage.Resize(new MagickGeometry(num, num));
					}
					magickImage.GifDisposeMethod = GifDisposeMethod.Background;
					magickImageCollection2.Add(magickImage);
				}
				magickImageCollection2.OptimizeTransparency();
				using MemoryStream memoryStream = new MemoryStream();
				magickImageCollection2.Write(memoryStream, MagickFormat.Gif);
				if (memoryStream.Length <= maxBytes)
				{
					return memoryStream.ToArray();
				}
			}
			return null;
		}
		catch
		{
			return null;
		}
	}
}
