using System;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.Billboards;

namespace MiamiGraphics.Core.Services;

public static class WorldMarkService
{
	public sealed record StepResult(byte[] Bytes, byte[] Base, string? OrigSha, string? OursSha, string How);

	public const string YtdName = "commonmenu.ytd";

	public const string YtdPath = "x64/textures/script_txds.rpf/commonmenu.ytd";

	public const string Texture = "mp_alerttriangle";

	public static byte[] Patch(byte[] ytd, byte[] rgba, int w, int h)
	{
		ResourceEditor resourceEditor = ResourceEditor.Open(ytd, "commonmenu.ytd");
		ResTexture resTexture = resourceEditor.Find("mp_alerttriangle") ?? throw new InvalidOperationException(Loc.T("error.worldMark.noTexture", ("tex", "mp_alerttriangle")));
		if (BlockCodec.BlockBytes(resTexture.Format) == 0 || resTexture.LevelOffsets.Length == 0)
		{
			throw new InvalidOperationException(Loc.T("error.worldMark.format", ("format", resTexture.Format)));
		}
		byte[] array = resourceEditor.ReadPayload(resTexture);
		byte[] array2 = Fit(rgba, w, h, resTexture.Width, resTexture.Height);
		int num = resTexture.Width;
		int num2 = resTexture.Height;
		for (int i = 0; i < resTexture.Levels; i++)
		{
			byte[] array3 = BlockCodec.Encode(resTexture.Format, array2, num, num2);
			if (array3.Length != resTexture.LevelBytes[i])
			{
				break;
			}
			Buffer.BlockCopy(array3, 0, array, resTexture.LevelOffsets[i], array3.Length);
			if (num <= 1 && num2 <= 1)
			{
				break;
			}
			(byte[], int, int) tuple = Half(array2, num, num2);
			array2 = tuple.Item1;
			num = tuple.Item2;
			num2 = tuple.Item3;
		}
		resourceEditor.PatchTexture(resTexture, array);
		return resourceEditor.Finish();
	}

	public static (byte[] Rgba, int W, int H)? Read(byte[] ytd)
	{
		try
		{
			ResourceEditor resourceEditor = ResourceEditor.Open(ytd, "commonmenu.ytd");
			ResTexture resTexture = resourceEditor.Find("mp_alerttriangle");
			if (resTexture == null || resTexture.Format == ResTexFormat.Other)
			{
				return null;
			}
			var (item, item2, item3) = resourceEditor.DecodeLevel(resTexture, 0);
			return (item, item2, item3);
		}
		catch
		{
			return null;
		}
	}

	public static StepResult Step(byte[] live, string? prevOrigSha, string? prevOursSha, Func<string, byte[]?> loadOrig, (byte[] Rgba, int W, int H)? icon)
	{
		byte[] array = live;
		string text = "основа - живой файл";
		if (prevOrigSha != null && prevOursSha != null && MinimapMarkersToolService.Sha(live) == prevOursSha)
		{
			byte[] array2 = loadOrig(prevOrigSha);
			if (array2 != null)
			{
				array = array2;
				text = "наш файл - основа как была";
			}
		}
		if (icon.HasValue)
		{
			(byte[], int, int) valueOrDefault = icon.GetValueOrDefault();
			byte[] array3 = Patch(array, valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3);
			return new StepResult(array3, array, MinimapMarkersToolService.Sha(array), MinimapMarkersToolService.Sha(array3), text + "; значок вписан");
		}
		return new StepResult(array, array, null, null, text + "; снято");
	}

	internal static byte[] Fit(byte[] src, int sw, int sh, int W, int H)
	{
		byte[] array = new byte[W * H * 4];
		double num = Math.Min((double)W / (double)sw, (double)H / (double)sh);
		int num2 = Math.Max(1, (int)Math.Round((double)sw * num));
		int num3 = Math.Max(1, (int)Math.Round((double)sh * num));
		int num4 = (W - num2) / 2;
		int num5 = (H - num3) / 2;
		for (int i = 0; i < num3; i++)
		{
			for (int j = 0; j < num2; j++)
			{
				int num6 = (int)Math.Floor((double)j / num);
				int val = Math.Max(num6 + 1, (int)Math.Floor((double)(j + 1) / num));
				int num7 = (int)Math.Floor((double)i / num);
				int val2 = Math.Max(num7 + 1, (int)Math.Floor((double)(i + 1) / num));
				double num8 = 0.0;
				double num9 = 0.0;
				double num10 = 0.0;
				double num11 = 0.0;
				int num12 = 0;
				for (int k = num7; k < Math.Min(val2, sh); k++)
				{
					for (int l = num6; l < Math.Min(val, sw); l++)
					{
						int num13 = (k * sw + l) * 4;
						double num14 = (double)(int)src[num13 + 3] / 255.0;
						num8 += (double)(int)src[num13] * num14;
						num9 += (double)(int)src[num13 + 1] * num14;
						num10 += (double)(int)src[num13 + 2] * num14;
						num11 += num14;
						num12++;
					}
				}
				if (num12 != 0)
				{
					int num15 = ((num5 + i) * W + num4 + j) * 4;
					if (num11 > 0.0)
					{
						array[num15] = (byte)Math.Round(num8 / num11);
						array[num15 + 1] = (byte)Math.Round(num9 / num11);
						array[num15 + 2] = (byte)Math.Round(num10 / num11);
					}
					array[num15 + 3] = (byte)Math.Round(num11 / (double)num12 * 255.0);
				}
			}
		}
		return array;
	}

	private static (byte[], int, int) Half(byte[] s, int w, int h)
	{
		int num = Math.Max(1, w / 2);
		int num2 = Math.Max(1, h / 2);
		byte[] array = new byte[num * num2 * 4];
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				double num3 = 0.0;
				double num4 = 0.0;
				double num5 = 0.0;
				double num6 = 0.0;
				int num7 = 0;
				for (int k = 0; k < 4; k++)
				{
					int num8 = Math.Min(w - 1, j * 2 + (k & 1));
					int num9 = (Math.Min(h - 1, i * 2 + (k >> 1)) * w + num8) * 4;
					double num10 = (double)(int)s[num9 + 3] / 255.0;
					num3 += (double)(int)s[num9] * num10;
					num4 += (double)(int)s[num9 + 1] * num10;
					num5 += (double)(int)s[num9 + 2] * num10;
					num6 += num10;
					num7++;
				}
				int num11 = (i * num + j) * 4;
				if (num6 > 0.0)
				{
					array[num11] = (byte)Math.Round(num3 / num6);
					array[num11 + 1] = (byte)Math.Round(num4 / num6);
					array[num11 + 2] = (byte)Math.Round(num5 / num6);
				}
				array[num11 + 3] = (byte)Math.Round(num6 / (double)num7 * 255.0);
			}
		}
		return (array, num, num2);
	}
}
