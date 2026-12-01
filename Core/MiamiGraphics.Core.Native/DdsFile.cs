using System;
using System.Buffers.Binary;

namespace MiamiGraphics.Core.Native;

public static class DdsFile
{
	private const uint Magic = 542327876u;

	private const uint Caps = 1u;

	private const uint Height = 2u;

	private const uint Width = 4u;

	private const uint PixelFormat = 4096u;

	private const uint MipCount = 131072u;

	private const uint LinearSize = 524288u;

	private const uint FourCcFlag = 4u;

	private const uint CapsTexture = 4096u;

	private const uint CapsComplex = 8u;

	private const uint CapsMipmap = 4194304u;

	private const uint DxgiBc7Unorm = 98u;

	private const uint Texture2D = 3u;

	private static uint FourCc(BcFormat f)
	{
		return f switch
		{
			BcFormat.Bc1 => 827611204u, 
			BcFormat.Bc2 => 861165636u, 
			BcFormat.Bc3 => 894720068u, 
			BcFormat.Bc4 => 826889281u, 
			BcFormat.Bc5 => 843666497u, 
			BcFormat.Bc7 => 808540228u, 
			_ => throw new ArgumentOutOfRangeException("f"), 
		};
	}

	public static int BlockBytes(BcFormat f)
	{
		if ((f != BcFormat.Bc1 && f != BcFormat.Bc4) || 1 == 0)
		{
			return 16;
		}
		return 8;
	}

	public static int LevelBytes(BcFormat f, int w, int h)
	{
		return Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * BlockBytes(f);
	}

	public static byte[] Wrap(BcFormat format, int width, int height, int mips, ReadOnlySpan<byte> chain)
	{
		bool flag = format == BcFormat.Bc7;
		int num = 128 + (flag ? 20 : 0);
		byte[] dds = new byte[num + chain.Length];
		W(0, 542327876u);
		W(4, 124u);
		W(8, (uint)(0x81007 | ((mips > 1) ? 131072 : 0)));
		W(12, (uint)height);
		W(16, (uint)width);
		W(20, (uint)LevelBytes(format, width, height));
		W(28, (uint)mips);
		W(76, 32u);
		W(80, 4u);
		W(84, FourCc(format));
		W(108, (uint)(0x1000 | ((mips > 1) ? 4194312 : 0)));
		if (flag)
		{
			W(128, 98u);
			W(132, 3u);
			W(140, 1u);
		}
		chain.CopyTo(dds.AsSpan(num));
		return dds;
		void W(int at, uint v)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(at, 4), v);
		}
	}

	public static byte[]? TryEncode(ReadOnlySpan<byte> bgra, int width, int height, BcFormat format, int mips, BcQuality quality = BcQuality.Normal, MipFilter filter = MipFilter.Box, float alphaRef = 0.5f)
	{
		byte[] array = MgNative.TryEncode(bgra, width, height, format, mips, quality, filter, alphaRef);
		if (array != null)
		{
			return Wrap(format, width, height, mips, array);
		}
		return null;
	}
}
