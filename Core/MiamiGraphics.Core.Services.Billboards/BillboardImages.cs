using System;
using ImageMagick;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services.Billboards;

public static class BillboardImages
{
	public const int MaxSide = 2048;

	public static BbRgba Load(byte[] file)
	{
		ArgumentNullException.ThrowIfNull(file, "file");
		MagickFormat format = SniffFormat(file) ?? throw new MagickMissingDelegateErrorException(Loc.T("error.image.unsupportedPickAnother"));
		using MagickImage magickImage = new MagickImage(file, new MagickReadSettings
		{
			Format = format
		});
		magickImage.AutoOrient();
		if (magickImage.Width > 2048 || magickImage.Height > 2048)
		{
			magickImage.Resize(new MagickGeometry(2048u, 2048u)
			{
				IgnoreAspectRatio = false,
				Greater = true
			});
		}
		if (!magickImage.HasAlpha)
		{
			magickImage.Alpha(AlphaOption.Opaque);
		}
		int width = (int)magickImage.Width;
		int height = (int)magickImage.Height;
		using IPixelCollection<ushort> pixelCollection = magickImage.GetPixels();
		byte[] array = pixelCollection.ToByteArray(PixelMapping.RGBA) ?? throw new InvalidOperationException("картинка не разобралась в RGBA");
		if (array.Length != width * height * 4)
		{
			throw new InvalidOperationException($"картинка {width}×{height}: {array.Length} байт вместо {width * height * 4}");
		}
		return new BbRgba(array, width, height);
	}

	private static MagickFormat? SniffFormat(ReadOnlySpan<byte> b)
	{
		if (b.Length >= 8 && b[0] == 137 && b[1] == 80 && b[2] == 78 && b[3] == 71 && b[4] == 13 && b[5] == 10 && b[6] == 26 && b[7] == 10)
		{
			return MagickFormat.Png;
		}
		if (b.Length >= 3 && b[0] == byte.MaxValue && b[1] == 216 && b[2] == byte.MaxValue)
		{
			return MagickFormat.Jpeg;
		}
		if (b.Length >= 6 && b[0] == 71 && b[1] == 73 && b[2] == 70 && b[3] == 56 && (b[4] == 55 || b[4] == 57) && b[5] == 97)
		{
			return MagickFormat.Gif;
		}
		if (b.Length >= 12 && b[0] == 82 && b[1] == 73 && b[2] == 70 && b[3] == 70 && b[8] == 87 && b[9] == 69 && b[10] == 66 && b[11] == 80)
		{
			return MagickFormat.WebP;
		}
		if (b.Length >= 2 && b[0] == 66 && b[1] == 77)
		{
			return MagickFormat.Bmp;
		}
		return null;
	}
}
