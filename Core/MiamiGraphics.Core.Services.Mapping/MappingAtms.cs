using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Arena;
using MiamiGraphics.Core.Services.Flags;
using SharpDX;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingAtms
{
	public const string LocId = "atms";

	public static readonly IReadOnlyDictionary<string, string> Models = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["prop_atm_01"] = "prop_atm_01.yft",
		["prop_atm_02"] = "prop_atm_02.ydr",
		["prop_atm_03"] = "prop_atm_03.ydr",
		["prop_fleeca_atm"] = "prop_fleeca_atm.ydr"
	};

	public const int GlowMin = 0;

	public const int GlowMax = 300;

	private static readonly uint EmissiveHash = JenkHash.GenHash("emissivemultiplier");

	public static int ApplyGlow(ArenaBase b, ArenaRecipe recipe, string outDir, List<string> files, List<string> warnings)
	{
		Dictionary<string, int> dictionary = recipe.Atm?.Glow;
		if (dictionary == null || dictionary.Count <= 0)
		{
			return 0;
		}
		int num = 0;
		foreach (var (text2, num3) in dictionary.OrderBy((KeyValuePair<string, int> kv) => kv.Key, StringComparer.OrdinalIgnoreCase))
		{
			if (num3 == 100)
			{
				continue;
			}
			if (!Models.TryGetValue(text2, out string value))
			{
				warnings.Add("atm: " + text2 + " не банкомат - свечение пропущено");
				continue;
			}
			string path = Path.Combine(outDir, value);
			byte[] array = (File.Exists(path) ? File.ReadAllBytes(path) : b.Read(value));
			if (array == null)
			{
				warnings.Add("atm: " + value + " нет в основе - свечение пропущено");
				continue;
			}
			try
			{
				byte[] bytes = PatchEmissive(value, array, (double)Math.Clamp(num3, 0, 300) / 100.0, out var patched);
				if (patched == 0)
				{
					warnings.Add("atm: у " + value + " нет светящихся шейдеров");
					continue;
				}
				File.WriteAllBytes(path, bytes);
				if (!files.Contains(value, StringComparer.OrdinalIgnoreCase))
				{
					files.Add(value);
				}
				num += patched;
			}
			catch (Exception ex)
			{
				warnings.Add($"atm: {value} - свечение не легло ({ex.Message})");
			}
		}
		return num;
	}

	public static byte[] PatchEmissive(string fileName, byte[] rsc7, double factor, out int patched)
	{
		patched = 0;
		FlagSheetPatcher.Unpacked unpacked = FlagSheetPatcher.Unpack(rsc7);
		List<(int, float)> list = EmissiveSlots(fileName, unpacked.Data, unpacked.Entry);
		if (list.Count == 0)
		{
			return rsc7;
		}
		byte[] array = (byte[])unpacked.Data.Clone();
		foreach (var item3 in list)
		{
			int item = item3.Item1;
			float value = (float)((double)item3.Item2 * factor);
			BitConverter.TryWriteBytes(array.AsSpan(item, 4), value);
			patched++;
		}
		byte[] array2 = ResourceBuilder.Compress(array);
		byte[] array3 = new byte[16 + array2.Length];
		Buffer.BlockCopy(unpacked.Header, 0, array3, 0, 16);
		Buffer.BlockCopy(array2, 0, array3, 16, array2.Length);
		FlagSheetPatcher.Unpacked unpacked2 = FlagSheetPatcher.Unpack(array3);
		if (unpacked2.Data.Length != unpacked.Data.Length)
		{
			throw new InvalidDataException($"{fileName}: после записи {unpacked2.Data.Length} байт вместо {unpacked.Data.Length}");
		}
		HashSet<int> starts = list.Select(((int Offset, float X) s) => s.Offset).ToHashSet();
		for (int num = 0; num < unpacked.Data.Length; num++)
		{
			if (unpacked.Data[num] != unpacked2.Data[num] && Floor4(num, starts) < 0)
			{
				throw new InvalidDataException($"{fileName}: отличие вне множителя свечения по смещению {num}");
			}
		}
		List<(int, float)> source = EmissiveSlots(fileName, unpacked2.Data, unpacked2.Entry);
		foreach (var item4 in list)
		{
			int off = item4.Item1;
			float item2 = item4.Item2;
			(int, float) tuple = source.FirstOrDefault(((int Offset, float X) s) => s.Offset == off);
			if (tuple.Item1 != off || Math.Abs(tuple.Item2 - (float)((double)item2 * factor)) > 0.0001f)
			{
				throw new InvalidDataException($"{fileName}: множитель по смещению {off} после записи не читается");
			}
		}
		return array3;
	}

	private static int Floor4(int i, HashSet<int> starts)
	{
		for (int j = 0; j < 4; j++)
		{
			if (starts.Contains(i - j))
			{
				return i - j;
			}
		}
		return -1;
	}

	internal static List<(int Offset, float X)> EmissiveSlots(string fileName, byte[] data, RpfResourceFileEntry entry)
	{
		entry.Name = Path.GetFileName(fileName);
		List<ShaderGroup> list = new List<ShaderGroup>();
		string text = Path.GetExtension(fileName).ToLowerInvariant();
		if (text == ".ydr")
		{
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load((byte[])data.Clone(), entry);
			ShaderGroup shaderGroup = ydrFile.Drawable?.ShaderGroup;
			if (shaderGroup != null)
			{
				list.Add(shaderGroup);
			}
		}
		else
		{
			if (!(text == ".yft"))
			{
				throw new InvalidDataException(fileName + ": не ydr и не yft");
			}
			YftFile yftFile = new YftFile();
			yftFile.Load((byte[])data.Clone(), entry);
			ShaderGroup shaderGroup2 = yftFile.Fragment?.Drawable?.ShaderGroup;
			if (shaderGroup2 != null)
			{
				list.Add(shaderGroup2);
			}
			FragDrawable[] array = yftFile.Fragment?.DrawableArray?.data_items ?? Array.Empty<FragDrawable>();
			for (int i = 0; i < array.Length; i++)
			{
				ShaderGroup shaderGroup3 = array[i]?.ShaderGroup;
				if (shaderGroup3 != null)
				{
					list.Add(shaderGroup3);
				}
			}
		}
		List<(int, float)> list2 = new List<(int, float)>();
		HashSet<long> hashSet = new HashSet<long>();
		foreach (ShaderFX item in list.SelectMany((ShaderGroup g) => g.Shaders?.data_items ?? Array.Empty<ShaderFX>()))
		{
			ShaderParametersBlock shaderParametersBlock = item?.ParametersList;
			ShaderParameter[] array2 = shaderParametersBlock?.Parameters;
			if (array2 == null)
			{
				continue;
			}
			MetaName[] hashes = shaderParametersBlock.Hashes;
			if (hashes == null)
			{
				continue;
			}
			for (int num = 0; num < array2.Length && num < hashes.Length; num++)
			{
				ShaderParameter shaderParameter = array2[num];
				if (shaderParameter != null && hashes[num] == (MetaName)EmissiveHash && shaderParameter.DataType == 1 && shaderParameter.Data is Vector4 vector)
				{
					long num2 = FlagSheetPatcher.DataOffset(shaderParameter.DataPointer, entry.SystemSize);
					if (num2 >= 0 && num2 + 16 <= data.Length && hashSet.Add(num2) && BitConverter.SingleToInt32Bits(vector.X) == BitConverter.ToInt32(data, (int)num2))
					{
						list2.Add(((int)num2, vector.X));
					}
				}
			}
		}
		return list2;
	}
}
