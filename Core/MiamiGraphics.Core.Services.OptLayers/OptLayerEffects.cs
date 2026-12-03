using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Armor;

namespace MiamiGraphics.Core.Services.OptLayers;

public static class OptLayerEffects
{
	public static readonly Regex ScriptedPtfx = Rx("^(scr|cut|des)_[a-z0-9_]+\\.ypt$");

	public static readonly Regex DecalTexture = Rx("^(fxdecal_(bullet_|bul_|concrete_impact|glass|blood_|splatter_mist)|pool_(porous_)?solid)");

	public static readonly IReadOnlySet<string> DrugModifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"Drunk", "drug_flying_base", "drug_flying_01", "drug_flying_02", "DRUG_gas_huffin", "Drug_deadman", "Drug_deadman_blend", "DRUG_2_drive", "drug_drive_blend01", "drug_drive_blend02",
		"drug_wobbly"
	};

	public static readonly IReadOnlySet<string> DamageModifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "damage", "hitped", "dying", "pulse" };

	private static Regex Rx(string p)
	{
		return new Regex(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
	}

	public static (byte[]? Bytes, int Rules, int Culled) CullScripted(byte[] ypt, string workDir)
	{
		try
		{
			byte[] item = PtfxEffectCuller.CullAll(ypt, workDir, out var rules, out var patched, out var _);
			return (patched == 0) ? (Bytes: null, Rules: rules, Culled: 0) : (Bytes: item, Rules: rules, Culled: patched);
		}
		catch
		{
			return (Bytes: null, Rules: 0, Culled: 0);
		}
	}

	public static OptLayerTextPatches.Result BlankDecals(byte[] live)
	{
		List<Texture> list;
		try
		{
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(live);
			list = ytdFile.TextureDict?.Textures?.data_items?.Where((Texture t) => t != null).ToList() ?? new List<Texture>();
		}
		catch
		{
			throw new OptLayerException(OptLayerError.Unreadable, "fxdecal.ytd");
		}
		if (list.Count == 0)
		{
			throw new OptLayerException(OptLayerError.Unreadable, "fxdecal.ytd");
		}
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		List<Texture> list2 = new List<Texture>(list.Count);
		foreach (Texture item in list)
		{
			if (string.IsNullOrEmpty(item.Name) || !DecalTexture.IsMatch(item.Name))
			{
				num2++;
				list2.Add(item);
			}
			else if (IsBlank(item))
			{
				num3++;
				list2.Add(item);
			}
			else
			{
				list2.Add(Blank(item));
				num++;
			}
		}
		if (num + num3 == 0)
		{
			throw new OptLayerException(OptLayerError.NothingMatched, "fxdecal.ytd");
		}
		if (num == 0)
		{
			return new OptLayerTextPatches.Result(live, num3, num2);
		}
		return new OptLayerTextPatches.Result(PedTextureEncoder.BuildYtd(list2), num, num2);
	}

	internal static bool IsNormal(string name)
	{
		return name.EndsWith("_n", StringComparison.OrdinalIgnoreCase);
	}

	internal static byte[] BlankBlock(bool normal)
	{
		byte[] array = new byte[16];
		if (!normal)
		{
			return array;
		}
		byte b;
		array[1] = (b = 128);
		array[0] = b;
		BitConverter.GetBytes((ushort)33823).CopyTo(array, 8);
		BitConverter.GetBytes((ushort)33823).CopyTo(array, 10);
		return array;
	}

	private static bool IsBlank(Texture t)
	{
		if (t.Width == 4 && t.Height == 4 && t.Levels == 1 && t.Format == TextureFormat.D3DFMT_DXT5)
		{
			byte[] array = t.Data?.FullData;
			if (array != null && array.Length == 16)
			{
				return Enumerable.SequenceEqual(array, BlankBlock(IsNormal(t.Name)));
			}
		}
		return false;
	}

	private static Texture Blank(Texture t)
	{
		return new Texture
		{
			Name = t.Name,
			NameHash = ((t.NameHash != 0) ? t.NameHash : JenkHash.GenHash(t.Name.ToLowerInvariant())),
			Width = 4,
			Height = 4,
			Depth = 1,
			Levels = 1,
			Format = TextureFormat.D3DFMT_DXT5,
			Stride = 4,
			Data = new TextureData
			{
				FullData = BlankBlock(IsNormal(t.Name))
			},
			VFT = t.VFT,
			Unknown_4h = t.Unknown_4h,
			Unknown_30h = t.Unknown_30h,
			Unknown_32h = t.Unknown_32h,
			UsageData = t.UsageData,
			ExtraFlags = t.ExtraFlags
		};
	}

	public static OptLayerTextPatches.Result EmptyModifiers(byte[] live, IReadOnlySet<string> names, string what)
	{
		byte[]? bytes = OtherTweaksRules.EmptyNamedMods(live, names, out var found, out var emptied) ?? throw new OptLayerException(OptLayerError.Unreadable, what);
		if (found == 0)
		{
			throw new OptLayerException(OptLayerError.NothingMatched, what);
		}
		return new OptLayerTextPatches.Result(bytes, emptied, found - emptied);
	}
}
