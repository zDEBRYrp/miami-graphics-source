using System.IO;
using ImageMagick;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxLampFxImage
{
	public const int Side = 128;

	public const int Mips = 6;

	public const int MaxBytes = 16777216;

	public static byte[] Dds(byte[] picture)
	{
		if (picture == null || picture.Length == 0 || picture.Length > 16777216)
		{
			throw new FxException("lampFxImage");
		}
		MagickImage magickImage;
		try
		{
			magickImage = new MagickImage(picture);
		}
		catch
		{
			throw new FxException("lampFxImage");
		}
		byte[] array2;
		using (magickImage)
		{
			magickImage.Resize(new MagickGeometry(124u, 124u));
			int width = (int)magickImage.Width;
			int height = (int)magickImage.Height;
			byte[] array = FxKillSignStore.Rgba8(magickImage);
			array2 = new byte[65536];
			int num = (128 - width) / 2;
			int num2 = (128 - height) / 2;
			for (int i = 0; i < height; i++)
			{
				for (int j = 0; j < width; j++)
				{
					int num3 = (i * width + j) * 4;
					int num4 = ((num2 + i) * 128 + num + j) * 4;
					array2[num4] = array[num3 + 2];
					array2[num4 + 1] = array[num3 + 1];
					array2[num4 + 2] = array[num3];
					array2[num4 + 3] = array[num3 + 3];
				}
			}
		}
		using MemoryStream memoryStream = new MemoryStream();
		int num5 = 128;
		for (int k = 0; k < 6; k++)
		{
			memoryStream.Write(BcBlockEncoder.Encode(array2, num5, num5, bc3: true));
			if (k == 5)
			{
				break;
			}
			array2 = Half(array2, num5);
			num5 /= 2;
		}
		return DdsFile.Wrap(BcFormat.Bc3, 128, 128, 6, memoryStream.ToArray());
	}

	private static byte[] Half(byte[] src, int w)
	{
		int num = w / 2;
		byte[] array = new byte[num * num * 4];
		for (int i = 0; i < num; i++)
		{
			for (int j = 0; j < num; j++)
			{
				for (int k = 0; k < 4; k++)
				{
					int num2 = src[(2 * i * w + 2 * j) * 4 + k] + src[(2 * i * w + 2 * j + 1) * 4 + k] + src[((2 * i + 1) * w + 2 * j) * 4 + k] + src[((2 * i + 1) * w + 2 * j + 1) * 4 + k];
					array[(i * num + j) * 4 + k] = (byte)((num2 + 2) / 4);
				}
			}
		}
		return array;
	}
}
