using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Formats;

public static class TextureCodec
{
	public static TexFormat FormatOf(uint code)
	{
		return code switch
		{
			827611204u => TexFormat.DXT1, 
			861165636u => TexFormat.DXT3, 
			894720068u => TexFormat.DXT5, 
			826889281u => TexFormat.ATI1, 
			843666497u => TexFormat.ATI2, 
			540492610u => TexFormat.BC7, 
			21u => TexFormat.A8R8G8B8, 
			22u => TexFormat.X8R8G8B8, 
			32u => TexFormat.A8B8G8R8, 
			28u => TexFormat.A8, 
			50u => TexFormat.L8, 
			_ => TexFormat.Unknown, 
		};
	}

	public static bool IsBlock(TexFormat f)
	{
		if ((uint)(f - 1) <= 5u)
		{
			return true;
		}
		return false;
	}

	public static int BlockBytes(TexFormat f)
	{
		if ((f != TexFormat.DXT1 && f != TexFormat.ATI1) || 1 == 0)
		{
			return 16;
		}
		return 8;
	}

	public static int PixelBytes(TexFormat f)
	{
		if ((uint)(f - 10) > 1u)
		{
			return 4;
		}
		return 1;
	}

	public static bool CanEncode(TexFormat f)
	{
		if ((uint)(f - 1) <= 2u || (uint)(f - 6) <= 5u)
		{
			return true;
		}
		return false;
	}

	public static bool CanDecode(TexFormat f)
	{
		return f != TexFormat.Unknown;
	}

	public static int LevelBytes(TexFormat f, int width, int height)
	{
		if (f == TexFormat.Unknown)
		{
			throw new NotSupportedException("Формат текстуры неизвестен.");
		}
		if (IsBlock(f))
		{
			return Math.Max(1, (width + 3) / 4) * Math.Max(1, (height + 3) / 4) * BlockBytes(f);
		}
		return width * height * PixelBytes(f);
	}

	public static LevelSpan[] Spans(TexFormat f, int width, int height, int levels)
	{
		LevelSpan[] array = new LevelSpan[levels];
		int num = 0;
		for (int i = 0; i < levels; i++)
		{
			int width2 = MipChain.MipSize(width, i);
			int height2 = MipChain.MipSize(height, i);
			int num2 = LevelBytes(f, width2, height2);
			array[i] = new LevelSpan(i, num, num2, width2, height2);
			num += num2;
		}
		return array;
	}

	public static byte[] Decode(TexFormat f, ReadOnlySpan<byte> data, int width, int height)
	{
		int num = LevelBytes(f, width, height);
		if (data.Length < num)
		{
			throw new ArgumentException($"{f} {width}×{height}: нужно {num} байт, пришло {data.Length}.");
		}
		switch (f)
		{
		case TexFormat.DXT1:
		case TexFormat.DXT3:
		case TexFormat.DXT5:
			return BlockCodec.Decode(f, data, width, height);
		case TexFormat.BC7:
			return Bc7Codec.Decode(data, width, height);
		case TexFormat.ATI1:
		case TexFormat.ATI2:
			return DecodeBc45(f, data, width, height);
		default:
		{
			byte[] array = new byte[width * height * 4];
			int num2 = width * height;
			for (int i = 0; i < num2; i++)
			{
				int num3 = i * 4;
				switch (f)
				{
				case TexFormat.A8:
				{
					int num4 = num3 + 1;
					byte b;
					array[num3 + 2] = (b = byte.MaxValue);
					array[num3] = (array[num4] = b);
					array[num3 + 3] = data[i];
					break;
				}
				case TexFormat.L8:
					array[num3] = (array[num3 + 1] = (array[num3 + 2] = data[i]));
					array[num3 + 3] = byte.MaxValue;
					break;
				case TexFormat.A8B8G8R8:
					array[num3] = data[num3];
					array[num3 + 1] = data[num3 + 1];
					array[num3 + 2] = data[num3 + 2];
					array[num3 + 3] = data[num3 + 3];
					break;
				default:
					array[num3] = data[num3 + 2];
					array[num3 + 1] = data[num3 + 1];
					array[num3 + 2] = data[num3];
					array[num3 + 3] = ((f == TexFormat.X8R8G8B8) ? byte.MaxValue : data[num3 + 3]);
					break;
				}
			}
			return array;
		}
		}
	}

	public static byte[] Encode(TexFormat f, byte[] rgba, int width, int height)
	{
		switch (f)
		{
		case TexFormat.DXT1:
		case TexFormat.DXT3:
		case TexFormat.DXT5:
			return BlockCodec.Encode(f, rgba, width, height);
		case TexFormat.BC7:
			return Bc7Codec.Encode(rgba, width, height);
		case TexFormat.A8R8G8B8:
		case TexFormat.X8R8G8B8:
		case TexFormat.A8B8G8R8:
		{
			byte[] array2 = new byte[width * height * 4];
			for (int j = 0; j < array2.Length; j += 4)
			{
				bool flag = f != TexFormat.A8B8G8R8;
				array2[j] = (flag ? rgba[j + 2] : rgba[j]);
				array2[j + 1] = rgba[j + 1];
				array2[j + 2] = (flag ? rgba[j] : rgba[j + 2]);
				array2[j + 3] = ((f == TexFormat.X8R8G8B8) ? byte.MaxValue : rgba[j + 3]);
			}
			return array2;
		}
		case TexFormat.A8:
		{
			byte[] array3 = new byte[width * height];
			for (int k = 0; k < array3.Length; k++)
			{
				array3[k] = rgba[k * 4 + 3];
			}
			return array3;
		}
		case TexFormat.L8:
		{
			byte[] array = new byte[width * height];
			for (int i = 0; i < array.Length; i++)
			{
				double num = 0.299 * (double)(int)rgba[i * 4] + 0.587 * (double)(int)rgba[i * 4 + 1] + 0.114 * (double)(int)rgba[i * 4 + 2];
				array[i] = (byte)Math.Clamp((int)Math.Floor(num + 0.5), 0, 255);
			}
			return array;
		}
		default:
			throw new NotSupportedException($"Запись в формат {f} не поддерживается.");
		}
	}

	private static byte[] DecodeBc45(TexFormat f, ReadOnlySpan<byte> data, int width, int height)
	{
		int num = Math.Max(1, (width + 3) / 4);
		int num2 = Math.Max(1, (height + 3) / 4);
		int num3 = BlockBytes(f);
		byte[] array = new byte[width * height * 4];
		Span<byte> v = stackalloc byte[8];
		Span<byte> v2 = stackalloc byte[8];
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				int num4 = (i * num + j) * num3;
				Bc4Palette(data[num4], data[num4 + 1], v);
				ulong num5 = 0uL;
				ulong num6 = 0uL;
				for (int k = 0; k < 6; k++)
				{
					num5 |= (ulong)data[num4 + 2 + k] << k * 8;
				}
				if (f == TexFormat.ATI2)
				{
					Bc4Palette(data[num4 + 8], data[num4 + 9], v2);
					for (int l = 0; l < 6; l++)
					{
						num6 |= (ulong)data[num4 + 10 + l] << l * 8;
					}
				}
				for (int m = 0; m < 16; m++)
				{
					int num7 = j * 4 + (m & 3);
					int num8 = i * 4 + (m >> 2);
					if (num7 < width && num8 < height)
					{
						int num9 = (num8 * width + num7) * 4;
						byte b = v[(int)((num5 >> m * 3) & 7)];
						if (f == TexFormat.ATI1)
						{
							array[num9] = (array[num9 + 1] = (array[num9 + 2] = b));
						}
						else
						{
							byte b2 = v2[(int)((num6 >> m * 3) & 7)];
							double num10 = (double)(int)b / 127.5 - 1.0;
							double num11 = (double)(int)b2 / 127.5 - 1.0;
							array[num9] = b;
							array[num9 + 1] = b2;
							array[num9 + 2] = (byte)Math.Clamp((int)Math.Floor((Math.Sqrt(Math.Max(0.0, 1.0 - num10 * num10 - num11 * num11)) + 1.0) * 127.5 + 0.5), 0, 255);
						}
						array[num9 + 3] = byte.MaxValue;
					}
				}
			}
		}
		return array;
	}

	private static void Bc4Palette(int e0, int e1, Span<byte> v)
	{
		v[0] = (byte)e0;
		v[1] = (byte)e1;
		if (e0 > e1)
		{
			for (int i = 1; i < 7; i++)
			{
				v[i + 1] = (byte)Math.Floor((double)((7 - i) * e0 + i * e1) / 7.0 + 0.5);
			}
			return;
		}
		for (int j = 1; j < 5; j++)
		{
			v[j + 1] = (byte)Math.Floor((double)((5 - j) * e0 + j * e1) / 5.0 + 0.5);
		}
		v[6] = 0;
		v[7] = byte.MaxValue;
	}

	public static byte[]? RecolourInPlace(TexRef t, ReadOnlySpan<byte> payload, Func<int, byte[], int, int, byte[]?> transform)
	{
		if (payload.Length != t.Bytes)
		{
			throw new ArgumentException($"{t.Name}: payload {payload.Length} байт вместо {t.Bytes}.");
		}
		if (!CanEncode(t.Format))
		{
			throw new NotSupportedException($"{t.Name}: запись в формат {t.Format} не поддерживается.");
		}
		byte[] array = payload.ToArray();
		int num = Math.Min(array.Length, t.Writable);
		bool flag = false;
		foreach (LevelSpan span in t.Spans)
		{
			if (span.Offset + span.Bytes > num)
			{
				break;
			}
			byte[] arg = Decode(t.Format, array.AsSpan(span.Offset, span.Bytes), span.Width, span.Height);
			byte[] array2 = transform(span.Level, arg, span.Width, span.Height);
			if (array2 != null)
			{
				if (array2.Length != span.Width * span.Height * 4)
				{
					throw new ArgumentException($"{t.Name}: уровень {span.Level} вернул {array2.Length} байт RGBA вместо {span.Width * span.Height * 4}.");
				}
				byte[] array3 = Encode(t.Format, array2, span.Width, span.Height);
				if (array3.Length != span.Bytes)
				{
					throw new InvalidOperationException($"{t.Name}: уровень закодирован в {array3.Length} байт вместо {span.Bytes}.");
				}
				Buffer.BlockCopy(array3, 0, array, span.Offset, span.Bytes);
				flag = true;
			}
		}
		if (!flag)
		{
			return null;
		}
		return array;
	}

	public static byte[] FromImage(TexRef target, byte[] rgba0, int w0, int h0, byte[]? original = null)
	{
		if (!CanEncode(target.Format))
		{
			throw new NotSupportedException($"{target.Name}: запись в формат {target.Format} не поддерживается.");
		}
		if (rgba0.Length < w0 * h0 * 4)
		{
			throw new ArgumentException("RGBA короче картинки.", "rgba0");
		}
		List<MipLevel> list = MipChain.Build(MipChain.Resize(rgba0, w0, h0, target.Width, target.Height), target.Width, target.Height, target.Levels);
		byte[] array = new byte[target.Bytes];
		for (int i = 0; i < list.Count; i++)
		{
			LevelSpan levelSpan = target.Spans[i];
			byte[] array2 = Encode(target.Format, list[i].Rgba, list[i].Width, list[i].Height);
			if (array2.Length != levelSpan.Bytes)
			{
				throw new InvalidOperationException($"{target.Name}: уровень {i} закодирован в {array2.Length} байт вместо {levelSpan.Bytes}.");
			}
			Buffer.BlockCopy(array2, 0, array, levelSpan.Offset, levelSpan.Bytes);
		}
		if (target.Writable < target.Bytes)
		{
			if (original == null)
			{
				original = target.Owner?.PayloadCopy(target) ?? throw new InvalidOperationException(target.Name + ": хвост mip общий с соседней текстурой, а оригинала нет.");
			}
			int num = 0;
			foreach (LevelSpan span in target.Spans)
			{
				if (num + span.Bytes > target.Writable)
				{
					break;
				}
				num += span.Bytes;
			}
			Buffer.BlockCopy(original, num, array, num, target.Bytes - num);
		}
		return array;
	}

	public static byte[]? ShiftBlockEndpoints(TexRef t, ReadOnlySpan<byte> payload, BlockEndpointShift shift)
	{
		TexFormat format = t.Format;
		if ((uint)(format - 1) > 2u)
		{
			throw new NotSupportedException($"{t.Name}: сдвиг опорных только у DXT1/3/5, а тут {t.Format}.");
		}
		if (payload.Length != t.Bytes)
		{
			throw new ArgumentException($"{t.Name}: payload {payload.Length} байт вместо {t.Bytes}.");
		}
		byte[] array = payload.ToArray();
		int num = Math.Min(array.Length, t.Writable);
		int num2 = BlockBytes(t.Format);
		int num3 = ((t.Format != TexFormat.DXT1) ? 8 : 0);
		bool flag = false;
		for (int i = 0; i < t.Spans.Count; i++)
		{
			LevelSpan levelSpan = t.Spans[i];
			if (levelSpan.Offset + levelSpan.Bytes > num)
			{
				break;
			}
			int num4 = Math.Max(1, (levelSpan.Width + 3) / 4);
			int num5 = Math.Max(1, (levelSpan.Height + 3) / 4);
			for (int j = 0; j < num5; j++)
			{
				for (int k = 0; k < num4; k++)
				{
					int num6 = levelSpan.Offset + (j * num4 + k) * num2 + num3;
					if (!shift(new BlockSite(i, k, j, levelSpan.Width, levelSpan.Height), array.AsSpan(num6, 8), out var c, out var c2))
					{
						continue;
					}
					int num7 = array[num6] | (array[num6 + 1] << 8);
					int num8 = array[num6 + 2] | (array[num6 + 3] << 8);
					int num9 = c;
					int num10 = c2;
					uint num11 = (uint)(array[num6 + 4] | (array[num6 + 5] << 8) | (array[num6 + 6] << 16) | (array[num6 + 7] << 24));
					uint num12 = num11;
					if (t.Format == TexFormat.DXT1)
					{
						if (num7 > num8)
						{
							if (num9 == num10 && num9 < 65535)
							{
								num9++;
							}
							else if (num9 == num10)
							{
								num10--;
							}
							if (num9 < num10)
							{
								int num13 = num10;
								num10 = num9;
								num9 = num13;
								num11 ^= 0x55555555;
							}
						}
						else if (num9 > num10)
						{
							int num14 = num10;
							num10 = num9;
							num9 = num14;
							uint num15 = 0u;
							for (int l = 0; l < 16; l++)
							{
								uint num16 = (num11 >> l * 2) & 3;
								num15 |= ((num16 < 2) ? (num16 ^ 1) : num16) << l * 2;
							}
							num11 = num15;
						}
					}
					if (num9 != num7 || num10 != num8 || num11 != num12)
					{
						array[num6] = (byte)num9;
						array[num6 + 1] = (byte)(num9 >> 8);
						array[num6 + 2] = (byte)num10;
						array[num6 + 3] = (byte)(num10 >> 8);
						array[num6 + 4] = (byte)num11;
						array[num6 + 5] = (byte)(num11 >> 8);
						array[num6 + 6] = (byte)(num11 >> 16);
						array[num6 + 7] = (byte)(num11 >> 24);
						flag = true;
					}
				}
			}
		}
		if (!flag)
		{
			return null;
		}
		return array;
	}
}
