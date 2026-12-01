using System;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed class BbRgba
{
	public byte[] Data { get; }

	public int Width { get; }

	public int Height { get; }

	public BbRgba(byte[] data, int width, int height)
	{
		ArgumentNullException.ThrowIfNull(data, "data");
		if (width <= 0 || height <= 0)
		{
			throw new ArgumentOutOfRangeException("width", "Размер картинки должен быть больше нуля");
		}
		if (data.Length < (long)width * (long)height * 4)
		{
			throw new ArgumentException("Буфер меньше width × height × 4", "data");
		}
		Data = data;
		Width = width;
		Height = height;
	}
}
