using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services.Billboards;
using MiamiGraphics.Core.Services.CoreRedux;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class PauseMapZoomService
{
	public readonly record struct Level(double Scale, double TilesX, double TilesY);

	public const string StockArchive = "common.rpf";

	public const string StockEntry = "data/ui/mapzoomdata.meta";

	public const double Min = 1.0;

	public const double Max = 18.0;

	public static readonly double[] VanillaScales = new double[5] { 2.73, 2.8, 8.0, 24.0, 82.0 };

	public const int EntryLevel = 2;

	private const int StateLevels = 5;

	private static readonly Regex ItemRx = new Regex("<Item\\b[^>]*>[\\s\\S]*?</Item>", RegexOptions.Compiled);

	private static readonly Regex ScaleRx = new Regex("(<fZoomScale\\b[^>]*\\bvalue\\s*=\\s*\")([^\"]*)(\")", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex TilesXRx = new Regex("(<vTiles\\b[^>]*\\bx\\s*=\\s*\")([^\"]*)(\")", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex TilesYRx = new Regex("(<vTiles\\b[^>]*\\by\\s*=\\s*\")([^\"]*)(\")", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public const double AtlasTile = 4500.0;

	public const double AtlasOriginX = -4140.0;

	public const double AtlasOriginY = 8400.0;

	public const int AtlasCols = 2;

	public const int AtlasRows = 3;

	private static readonly string[] GenericRpfPaths = new string[3] { "x64/data/cdimages/scaleform_generic.rpf", "x64/patch/data/cdimages/scaleform_generic.rpf", "data/cdimages/scaleform_generic.rpf" };

	private const string PreviewVersion = "pausemap-preview/v2";

	private static readonly Regex PreviewTileName = new Regex("^minimap_(sea_)?[0-9]_[0-9]\\.ytd$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static double Normalize(double distance)
	{
		if (!double.IsFinite(distance))
		{
			return 1.0;
		}
		return Math.Round(Math.Clamp(distance, 1.0, 18.0) * 10.0) / 10.0;
	}

	public static double EntryScale(double distance, double stockEntry)
	{
		return Round3(stockEntry / Normalize(distance));
	}

	public static Level[] Compute(Level[] baseLevels, double distance, double stockEntry)
	{
		double num = Normalize(distance);
		if (num <= 1.0)
		{
			return baseLevels.ToArray();
		}
		double num2 = EntryScale(num, stockEntry);
		double num3 = Round3(Math.Min(baseLevels[0].Scale, num2 / 1.1));
		double num4 = Round3(Math.Clamp(Math.Min(baseLevels[1].Scale, num2 / 1.05), num3, num2));
		double num5 = num2;
		double num6 = Round3(Math.Max(num2, Math.Min(baseLevels[3].Scale, Math.Sqrt(num2 * baseLevels[4].Scale))));
		double[] scales = new double[5]
		{
			num3,
			num4,
			num5,
			num6,
			baseLevels[4].Scale
		};
		Level[] array = new Level[5];
		int i;
		for (i = 0; i < 5; i++)
		{
			if (Math.Abs(scales[i] - baseLevels[i].Scale) < 1E-06)
			{
				array[i] = baseLevels[i];
				continue;
			}
			Level level = (from x in baseLevels
				where x.Scale <= scales[i] * 1.0001
				orderby x.Scale descending
				select x).FirstOrDefault();
			if (level.Scale <= 0.0)
			{
				level = baseLevels.OrderBy((Level x) => x.Scale).First();
			}
			array[i] = new Level(scales[i], level.TilesX, level.TilesY);
		}
		return array;
	}

	private static double Round3(double v)
	{
		return Math.Round(v * 1000.0) / 1000.0;
	}

	private static double? Num(Regex rx, string block)
	{
		Match match = rx.Match(block);
		if (!match.Success || !double.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || !double.IsFinite(result))
		{
			return null;
		}
		return result;
	}

	public static Level[]? ReadLevels(byte[]? meta)
	{
		if (meta == null)
		{
			return null;
		}
		MatchCollection matchCollection = ItemRx.Matches(Decode(meta, out var _));
		if (matchCollection.Count < 5)
		{
			return null;
		}
		Level[] array = new Level[5];
		int num = 0;
		while (num < 5)
		{
			string value = matchCollection[num].Value;
			double? num2 = Num(ScaleRx, value);
			if (num2.HasValue)
			{
				double valueOrDefault = num2.GetValueOrDefault();
				if (valueOrDefault > 0.0)
				{
					array[num] = new Level(valueOrDefault, Num(TilesXRx, value).GetValueOrDefault(), Num(TilesYRx, value).GetValueOrDefault());
					num++;
					continue;
				}
			}
			return null;
		}
		return array;
	}

	public static bool ReadVector(byte[]? meta)
	{
		Level[] array = ReadLevels(meta);
		if (array != null)
		{
			return array[0].TilesX > 0.0;
		}
		return false;
	}

	public static byte[]? ApplyDistance(byte[] baseBytes, double distance, double stockEntry)
	{
		Level[] array = ReadLevels(baseBytes);
		if (array == null)
		{
			return null;
		}
		MinimapPartsCore.Call call = null;
		if (array[2].Scale == stockEntry)
		{
			call = MinimapPartsCore.Run("pause_zoom", MinimapPartsCore.Input.Meta, baseBytes, new Dictionary<string, object> { ["distance"] = distance });
			if (call.Done)
			{
				return call.Bytes;
			}
		}
		byte[] array2 = Apply(baseBytes, Compute(array, distance, stockEntry));
		call?.Finish(array2);
		return array2;
	}

	public static byte[]? Apply(byte[] meta, Level[] levels)
	{
		Level[] cur = ReadLevels(meta);
		if (cur == null)
		{
			return null;
		}
		string text = Decode(meta, out var bom);
		int index = 0;
		string text2 = ItemRx.Replace(text, (Match m) =>
		{
			int num = index++;
			if (num >= 5 || num >= levels.Length || cur[num] == levels[num])
			{
				return m.Value;
			}
			Level v = levels[num];
			string input = ScaleRx.Replace(m.Value, (Match g) => g.Groups[1].Value + Number(v.Scale) + g.Groups[3].Value, 1);
			input = TilesXRx.Replace(input, (Match g) => g.Groups[1].Value + Number(v.TilesX) + g.Groups[3].Value, 1);
			return TilesYRx.Replace(input, (Match g) => g.Groups[1].Value + Number(v.TilesY) + g.Groups[3].Value, 1);
		});
		if (text2 == text)
		{
			return meta;
		}
		byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text2);
		if (!bom)
		{
			return bytes;
		}
		return new byte[3] { 239, 187, 191 }.Concat(bytes).ToArray();
	}

	private static string Number(double v)
	{
		if (v != Math.Floor(v))
		{
			return v.ToString("0.###", CultureInfo.InvariantCulture);
		}
		return v.ToString("0.0", CultureInfo.InvariantCulture);
	}

	private static string Decode(byte[] meta, out bool bom)
	{
		bom = meta.Length >= 3 && meta[0] == 239 && meta[1] == 187 && meta[2] == 191;
		return Encoding.UTF8.GetString(meta, bom ? 3 : 0, meta.Length - (bom ? 3 : 0));
	}

	public static byte[]? ReadUpdateMeta(string updateRpf)
	{
		if (!File.Exists(updateRpf))
		{
			return null;
		}
		return ReadPlain(updateRpf, "update.rpf", "common/data/ui/mapzoomdata.meta");
	}

	public static byte[]? ReadStockMeta(string gtaRoot)
	{
		string text = Path.Combine(gtaRoot, "common.rpf");
		if (!File.Exists(text))
		{
			return null;
		}
		return ReadPlain(text, "common.rpf", "data/ui/mapzoomdata.meta");
	}

	public static string Sha(byte[] bytes)
	{
		return Convert.ToHexString(SHA256.HashData(bytes));
	}

	public static (byte[] Png, string Source, string Key)? BuildPreview(string gtaRoot, int tileSide = 512)
	{
		(Dictionary<string, byte[]>, string, string)? tuple = ReadPreviewTiles(gtaRoot);
		if (!tuple.HasValue)
		{
			return null;
		}
		byte[] array = new byte[tileSide * 2 * tileSide * 3 * 4];
		int num = tileSide * 2 * 4;
		byte[] array2 = new byte[tileSide * tileSide * 4];
		for (int i = 0; i < 3; i++)
		{
			for (int j = 0; j < 2; j++)
			{
				Array.Clear(array2);
				bool flag = false;
				string[] array3 = new string[2]
				{
					$"minimap_{i}_{j}",
					$"minimap_sea_{i}_{j}"
				};
				foreach (string text in array3)
				{
					if (tuple.Value.Item1.TryGetValue(text + ".ytd", out var value))
					{
						byte[] array4 = DecodeTile(value, text, tileSide);
						if (array4 != null)
						{
							Over(array2, array4);
							flag = true;
						}
					}
				}
				if (flag)
				{
					for (int l = 0; l < tileSide; l++)
					{
						Buffer.BlockCopy(array2, l * tileSide * 4, array, (i * tileSide + l) * num + j * tileSide * 4, tileSide * 4);
					}
				}
			}
		}
		if (!HasVisiblePixels(array))
		{
			return null;
		}
		for (int m = 0; m < array.Length; m += 4)
		{
			ref byte reference = ref array[m];
			ref byte reference2 = ref array[m + 2];
			byte b = array[m + 2];
			byte b2 = array[m];
			reference = b;
			reference2 = b2;
		}
		return (TextureCodec.BgraToPng(array, tileSide * 2, tileSide * 3), tuple.Value.Item2, tuple.Value.Item3);
	}

	internal static void Over(byte[] dst, byte[] src)
	{
		for (int i = 0; i < dst.Length; i += 4)
		{
			int num = src[i + 3];
			switch (num)
			{
			case 255:
				Buffer.BlockCopy(src, i, dst, i, 4);
				continue;
			case 0:
				continue;
			}
			int num2 = dst[i + 3];
			int num3 = num * 255 + num2 * (255 - num);
			if (num3 != 0)
			{
				for (int j = 0; j < 3; j++)
				{
					dst[i + j] = (byte)((src[i + j] * num * 255 + dst[i + j] * num2 * (255 - num) + num3 / 2) / num3);
				}
				dst[i + 3] = (byte)((num3 + 127) / 255);
			}
		}
	}

	internal static bool HasVisiblePixels(byte[] rgba)
	{
		for (int i = 3; i < rgba.Length; i += 4)
		{
			if (rgba[i] != 0)
			{
				return true;
			}
		}
		return false;
	}

	public static string? PreviewKey(string gtaRoot)
	{
		return ReadPreviewTiles(gtaRoot)?.Key;
	}

	private static (Dictionary<string, byte[]> Files, string Source, string Key)? ReadPreviewTiles(string gtaRoot)
	{
		Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		string item = "vanilla";
		string rpfPath = Path.Combine(gtaRoot, "update", "update.rpf");
		string[] array = new string[2]
		{
			Path.Combine(gtaRoot, "x64b.rpf"),
			Path.Combine(gtaRoot, "x64a.rpf")
		};
		foreach (string obj in array)
		{
			ReadSeaTiles(obj, Path.GetFileName(obj), files);
		}
		int count = files.Count;
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		ReadSeaTiles(rpfPath, "update.rpf", dictionary);
		foreach (var (key, value) in dictionary)
		{
			files[key] = value;
		}
		if (files.Count == 0)
		{
			return null;
		}
		if (dictionary.Count > 0 && count > 0 && dictionary.Any((KeyValuePair<string, byte[]> kv) => !SameBytes(kv.Value, files.GetValueOrDefault(kv.Key))))
		{
			item = "map";
		}
		using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		incrementalHash.AppendData(Encoding.UTF8.GetBytes("pausemap-preview/v2"));
		foreach (string item2 in files.Keys.OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
		{
			incrementalHash.AppendData(Encoding.UTF8.GetBytes(item2));
			incrementalHash.AppendData(SHA256.HashData(files[item2]));
		}
		return (files, item, Convert.ToHexString(incrementalHash.GetHashAndReset()).Substring(0, 16).ToLowerInvariant());
	}

	private static bool SameBytes(byte[] a, byte[]? b)
	{
		if (b != null)
		{
			return a.AsSpan().SequenceEqual(b);
		}
		return false;
	}

	private static void ReadSeaTiles(string rpfPath, string name, Dictionary<string, byte[]> into)
	{
		if (!File.Exists(rpfPath))
		{
			return;
		}
		try
		{
			using FileStream stream = new FileStream(rpfPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, name, leaveOpen: true);
			string[] genericRpfPaths = GenericRpfPaths;
			foreach (string path in genericRpfPaths)
			{
				if (!(FindFile(rageArchiveWrapper.Root, path) is IArchiveBinaryFile archiveBinaryFile))
				{
					continue;
				}
				using Stream stream2 = archiveBinaryFile.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Open(stream2, archiveBinaryFile.Name, leaveOpen: true);
				IArchiveFile[] files = rageArchiveWrapper2.Root.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					if (!PreviewTileName.IsMatch(archiveFile.Name))
					{
						continue;
					}
					try
					{
						byte[] array = BillboardArchiveNav.Export(archiveFile);
						if (array != null)
						{
							into[archiveFile.Name] = array;
						}
					}
					catch
					{
					}
				}
			}
		}
		catch (Exception)
		{
		}
	}

	private static byte[]? DecodeTile(byte[] ytd, string texName, int side)
	{
		try
		{
			ResourceEditor resourceEditor = ResourceEditor.Open(ytd, texName + ".ytd");
			ResTexture resTexture = resourceEditor.Find(texName) ?? resourceEditor.Textures.FirstOrDefault((ResTexture x) => x.Format != ResTexFormat.Other);
			if (resTexture == null || resTexture.Format == ResTexFormat.Other)
			{
				return null;
			}
			int num;
			for (num = 0; num + 1 < resTexture.Levels && Math.Max(1, resTexture.Width >> num + 1) >= side && Math.Max(1, resTexture.Height >> num + 1) >= side; num++)
			{
			}
			(byte[] Rgba, int Width, int Height) tuple = resourceEditor.DecodeLevel(resTexture, num);
			byte[] item = tuple.Rgba;
			int item2 = tuple.Width;
			int item3 = tuple.Height;
			byte[] array = new byte[side * side * 4];
			for (int num2 = 0; num2 < side; num2++)
			{
				int num3 = Math.Min(item3 - 1, num2 * item3 / side);
				for (int num4 = 0; num4 < side; num4++)
				{
					int num5 = Math.Min(item2 - 1, num4 * item2 / side);
					Buffer.BlockCopy(item, (num3 * item2 + num5) * 4, array, (num2 * side + num4) * 4, 4);
				}
			}
			return array;
		}
		catch
		{
			return null;
		}
	}

	private static byte[]? ReadPlain(string rpfPath, string name, string internalPath)
	{
		try
		{
			using FileStream stream = new FileStream(rpfPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, name, leaveOpen: true);
			IArchiveFile archiveFile = FindFile(rageArchiveWrapper.Root, internalPath);
			return (archiveFile == null) ? null : ContentXmlAnalyzer.GetRealFileBytes(archiveFile);
		}
		catch
		{
			return null;
		}
	}

	private static IArchiveFile? FindFile(IArchiveDirectory root, string path)
	{
		string[] parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		return archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
	}
}
