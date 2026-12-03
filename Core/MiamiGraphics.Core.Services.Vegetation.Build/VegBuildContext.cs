using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Services.Vegetation.Contract;
using MiamiGraphics.Core.Services.Vegetation.Data;
using MiamiGraphics.Core.Services.Vegetation.Formats;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed class VegBuildContext
{
	private readonly ConcurrentDictionary<string, byte[]?> _greenPayloads = new ConcurrentDictionary<string, byte[]>(StringComparer.Ordinal);

	private readonly ConcurrentDictionary<int, (byte[] Rgba, int W, int H)> _greenImages = new ConcurrentDictionary<int, (byte[], int, int)>();

	private static readonly Regex SheetSuffix = new Regex("(_slod\\d?|_lod\\d?|_l\\d)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public VegLooks Looks { get; }

	public VegetationInventory Inventory { get; }

	public GreenPack? Green { get; }

	public byte[] ModGreen { get; }

	public double Albedo { get; }

	public IReadOnlyDictionary<string, (int Image, bool Tint)> ModExact { get; }

	public IReadOnlyDictionary<string, (int Image, bool Tint)> ModBase { get; }

	public VegBuildContext(VegLooks looks, VegetationInventory inventory, GreenPack? green)
	{
		VegetationInventory inventory2 = inventory;
		base._002Ector();
		Looks = looks;
		Inventory = inventory2;
		Green = green;
		VegAlbedo albedo = inventory2.Albedo;
		ModGreen = new byte[3] { albedo.R, albedo.G, albedo.B };
		Albedo = GrassColour.ToYcc((double)(int)albedo.R / 255.0, (double)(int)albedo.G / 255.0, (double)(int)albedo.B / 255.0).Y;
		Dictionary<string, (int, bool)> dictionary = new Dictionary<string, (int, bool)>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, (int, bool)> dictionary2 = new Dictionary<string, (int, bool)>(StringComparer.OrdinalIgnoreCase);
		foreach (VegFile file in inventory2.Files)
		{
			foreach (VegGreenTexture item in file.Green)
			{
				if (item.Image >= 0 && item.Image < inventory2.Images.Count)
				{
					string text = item.Texture.ToLowerInvariant();
					Put(dictionary, text, item.Image, item.Tint);
					Put(dictionary2, DistantSheetBase(text), item.Image, item.Tint);
				}
				void Put(Dictionary<string, (int Image, bool Tint)> map, string key, int image, bool tint)
				{
					if (!map.TryGetValue(key, out (int, bool) value) || Area(image) > Area(value.Item1))
					{
						map[key] = (image, tint);
					}
					long Area(int id)
					{
						if (id < 0 || id >= inventory2.Images.Count)
						{
							return 0L;
						}
						return (long)inventory2.Images[id].Width * (long)inventory2.Images[id].Height;
					}
				}
			}
		}
		ModExact = dictionary;
		ModBase = dictionary2;
	}

	public static string DistantSheetBase(string name)
	{
		string text = name.ToLowerInvariant();
		if (text.StartsWith("nxg_", StringComparison.Ordinal))
		{
			string text2 = text;
			text = text2.Substring(4, text2.Length - 4);
		}
		return SheetSuffix.Replace(text, "");
	}

	internal (byte[] Rgba, int W, int H) GreenImage(int id)
	{
		return _greenImages.GetOrAdd(id, (int i) =>
		{
			GreenImage greenImage = (Green ?? throw new InvalidOperationException("Склад зелени не открыт.")).Image(i);
			return (Rgba: TextureCodec.Decode(greenImage.Format switch
			{
				"DXT1" => TexFormat.DXT1, 
				"DXT3" => TexFormat.DXT3, 
				"DXT5" => TexFormat.DXT5, 
				"BC7" => TexFormat.BC7, 
				_ => TexFormat.Unknown, 
			}, greenImage.Level(0), greenImage.Width, greenImage.Height), W: greenImage.Width, H: greenImage.Height);
		});
	}

	internal byte[]? GreenPayload(int image, TexRef target, string? colour)
	{
		string key = $"{image}|{target.Format}|{target.Width}x{target.Height}|{target.Levels}|{colour ?? ""}";
		return _greenPayloads.GetOrAdd(key, (string _) =>
		{
			if (!TextureCodec.CanEncode(target.Format))
			{
				return (byte[]?)null;
			}
			var (array, w, h) = GreenImage(image);
			if (colour != null)
			{
				array = GrassColour.RecolourGrass(array, colour);
			}
			byte[] array2 = TextureCodec.FromImage(TexRef.Create(target.Name, target.Format, target.Width, target.Height, target.Levels), array, w, h);
			return (array2.Length != target.Bytes) ? null : array2;
		});
	}
}
