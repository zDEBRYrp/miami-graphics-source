using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public static class MinimapTextureCheck
{
	public readonly record struct Result(int Embedded, int External)
	{
		public bool HasOwnArt => Embedded > 0;
	}

	private static readonly HashSet<int> EmbeddedBitmapTags = new HashSet<int> { 6, 20, 21, 35, 36, 90 };

	private static readonly HashSet<int> ExternalImageTags = new HashSet<int> { 1001, 1009 };

	public static Result Inspect(byte[] gfx)
	{
		if (gfx == null || gfx.Length < 16)
		{
			return default;
		}
		if (gfx[0] != 71 || gfx[1] != 70 || gfx[2] != 88)
		{
			return default;
		}
		int num = 0;
		int num2 = 0;
		try
		{
			ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(gfx, 8, gfx.Length - 8);
			int num3 = (5 + (readOnlySpan[0] >> 3) * 4 + 7) / 8 + 4;
			while (num3 + 2 <= readOnlySpan.Length)
			{
				int num4 = readOnlySpan[num3] | (readOnlySpan[num3 + 1] << 8);
				num3 += 2;
				int num5 = num4 >> 6;
				int num6 = num4 & 0x3F;
				if (num6 == 63)
				{
					if (num3 + 4 > readOnlySpan.Length)
					{
						break;
					}
					num6 = readOnlySpan[num3] | (readOnlySpan[num3 + 1] << 8) | (readOnlySpan[num3 + 2] << 16) | (readOnlySpan[num3 + 3] << 24);
					num3 += 4;
				}
				if (num6 >= 0 && num3 + num6 <= readOnlySpan.Length)
				{
					if (EmbeddedBitmapTags.Contains(num5))
					{
						num++;
					}
					else if (ExternalImageTags.Contains(num5))
					{
						num2++;
					}
					num3 += num6;
					if (num5 == 0)
					{
						break;
					}
					continue;
				}
				break;
			}
		}
		catch
		{
			return default;
		}
		return new Result(num, num2);
	}

	public static string Describe(byte[] gfx)
	{
		Result result = Inspect(gfx);
		if (result.HasOwnArt)
		{
			return $"своих растров: {result.Embedded}, внешних ссылок: {result.External}";
		}
		return $"своей графики нет (только стоковые элементы), внешних ссылок: {result.External}";
	}
}
