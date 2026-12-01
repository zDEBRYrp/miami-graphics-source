using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.Vegetation.Data;

public sealed class VegetationInventory
{
	public const int SupportedVersion = 1;

	private readonly Dictionary<string, VegFile> _files;

	private readonly Dictionary<string, VegGrassMap> _grassMaps;

	public int Version { get; }

	public string Game { get; }

	public string Sha256 { get; }

	public IReadOnlyDictionary<string, string> Sources { get; }

	public IReadOnlyList<VegFile> Files { get; }

	public IReadOnlyList<VegGrassMap> GrassMaps { get; }

	public IReadOnlyList<VegStub> Stubs { get; }

	public IReadOnlyDictionary<uint, VegBlade> Blades { get; }

	public IReadOnlyList<VegImageInfo> Images { get; }

	public VegAlbedo Albedo { get; }

	public IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> Counts { get; }

	private VegetationInventory(int version, string game, string sha, IReadOnlyDictionary<string, string> sources, List<VegFile> files, List<VegGrassMap> grassMaps, List<VegStub> stubs, Dictionary<uint, VegBlade> blades, List<VegImageInfo> images, VegAlbedo albedo, Dictionary<string, IReadOnlyDictionary<string, int>> counts)
	{
		Version = version;
		Game = game;
		Sha256 = sha;
		Sources = sources;
		Files = files;
		GrassMaps = grassMaps;
		Stubs = stubs;
		Blades = blades;
		Images = images;
		Albedo = albedo;
		Counts = counts;
		_files = new Dictionary<string, VegFile>(StringComparer.OrdinalIgnoreCase);
		foreach (VegFile file in files)
		{
			if (!_files.TryAdd(file.Name, file))
			{
				throw new InvalidDataException("Опись растительности: файл " + file.Name + " дважды.");
			}
		}
		_grassMaps = new Dictionary<string, VegGrassMap>(StringComparer.OrdinalIgnoreCase);
		foreach (VegGrassMap grassMap in grassMaps)
		{
			if (!_grassMaps.TryAdd(grassMap.Name, grassMap))
			{
				throw new InvalidDataException("Опись растительности: карта травы " + grassMap.Name + " дважды.");
			}
		}
	}

	public static VegetationInventory Load(string dir)
	{
		return LoadFile(VegetationData.InventoryPath(dir));
	}

	public static VegetationInventory LoadFile(string path)
	{
		byte[] array = File.ReadAllBytes(path);
		string sha = Convert.ToHexString(SHA256.HashData(array)).ToLowerInvariant();
		using GZipStream gZipStream = new GZipStream(new MemoryStream(array), CompressionMode.Decompress);
		using MemoryStream memoryStream = new MemoryStream();
		gZipStream.CopyTo(memoryStream);
		using JsonDocument jsonDocument = JsonDocument.Parse(memoryStream.ToArray());
		return Parse(jsonDocument.RootElement, sha);
	}

	public VegFile? Find(string name)
	{
		if (!_files.TryGetValue(name, out VegFile value))
		{
			return null;
		}
		return value;
	}

	public bool TryGet(string name, out VegFile file)
	{
		return _files.TryGetValue(name, out file);
	}

	public VegGrassMap? FindGrassMap(string name)
	{
		if (!_grassMaps.TryGetValue(name, out VegGrassMap value))
		{
			return null;
		}
		return value;
	}

	public IEnumerable<VegFile> OfKind(VegKind kind)
	{
		return Files.Where((VegFile f) => f.Has(kind));
	}

	public IEnumerable<VegFile> OfKind(VegKind kind, string? district)
	{
		return Files.Where((VegFile f) => f.Has(kind) && string.Equals(f.District, district, StringComparison.Ordinal));
	}

	public IEnumerable<VegFile> InDistrict(string? district)
	{
		return Files.Where((VegFile f) => string.Equals(f.District, district, StringComparison.Ordinal));
	}

	public IEnumerable<VegGrassMap> GrassMapsIn(string? district)
	{
		if (district != null)
		{
			return GrassMaps.Where((VegGrassMap m) => m.District == district);
		}
		return GrassMaps;
	}

	public int CountOf(string part, string district)
	{
		if (!Counts.TryGetValue(part, out IReadOnlyDictionary<string, int> value) || !value.TryGetValue(district, out var value2))
		{
			return 0;
		}
		return value2;
	}

	public VegBlade? Blade(uint hash)
	{
		if (!Blades.TryGetValue(hash, out VegBlade value))
		{
			return null;
		}
		return value;
	}

	public static VegKind KindOf(string name)
	{
		return name switch
		{
			"leaves" => VegKind.Leaves, 
			"mapLeaves" => VegKind.MapLeaves, 
			"cards" => VegKind.Cards, 
			"hedge" => VegKind.Hedge, 
			"hedgePalette" => VegKind.HedgePalette, 
			"green" => VegKind.Green, 
			"distant" => VegKind.Distant, 
			"lawn" => VegKind.Lawn, 
			"groundPalette" => VegKind.GroundPalette, 
			"plants" => VegKind.Plants, 
			"stub" => VegKind.Stub, 
			_ => throw new InvalidDataException("Опись растительности: неизвестный вид «" + name + "»."), 
		};
	}

	public static string PartOf(VegKind kind)
	{
		return kind switch
		{
			VegKind.Leaves => "leaves", 
			VegKind.MapLeaves => "mapLeaves", 
			VegKind.Cards => "cards", 
			VegKind.Hedge => "hedge", 
			VegKind.HedgePalette => "hedgePalette", 
			VegKind.Green => "green", 
			VegKind.Distant => "distant", 
			VegKind.Lawn => "lawn", 
			VegKind.GroundPalette => "groundPalette", 
			VegKind.Plants => "plants", 
			VegKind.Stub => "stub", 
			_ => throw new ArgumentOutOfRangeException("kind", kind, "нужен один вид"), 
		};
	}

	public static (string Archive, string Path) SplitAt(string at)
	{
		int num = at.IndexOf(':');
		if (num >= 0)
		{
			string item = at.Substring(0, num);
			int num2 = num + 1;
			return (Archive: item, Path: at.Substring(num2, at.Length - num2));
		}
		return (Archive: at, Path: "");
	}

	private static VegetationInventory Parse(JsonElement root, string sha)
	{
		int @int = root.GetProperty("version").GetInt32();
		if (@int != 1)
		{
			throw new InvalidDataException($"Опись растительности версии {@int}, лаунчер знает {1}.");
		}
		string game = root.GetProperty("game").GetString() ?? "";
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (JsonProperty item in root.GetProperty("sources").EnumerateObject())
		{
			dictionary[item.Name] = item.Value.GetString() ?? "";
		}
		List<VegFile> list = new List<VegFile>();
		foreach (JsonElement item2 in root.GetProperty("files").EnumerateArray())
		{
			VegKind vegKind = VegKind.None;
			foreach (JsonElement item3 in item2.GetProperty("kinds").EnumerateArray())
			{
				vegKind |= KindOf(item3.GetString() ?? "");
			}
			list.Add(new VegFile
			{
				Name = Str(item2, "name"),
				At = Str(item2, "at"),
				District = District(Str(item2, "district")),
				Zone = Str(item2, "zone"),
				Kinds = vegKind,
				Species = Str(item2, "species"),
				Leaves = Strings(item2, "leaves"),
				Cards = Strings(item2, "cards"),
				Hedge = Strings(item2, "hedge"),
				HedgePalettes = Strings(item2, "hedgePalettes"),
				Green = GreenOf(item2),
				Lawns = Strings(item2, "lawns"),
				Palettes = Strings(item2, "palettes"),
				Plants = Strings(item2, "plants"),
				Place = PlaceOf(item2)
			});
		}
		List<VegGrassMap> list2 = new List<VegGrassMap>();
		foreach (JsonElement item4 in root.GetProperty("grassMaps").EnumerateArray())
		{
			list2.Add(new VegGrassMap(Str(item4, "name"), Str(item4, "at"), District(Str(item4, "district")), Str(item4, "zone")));
		}
		List<VegStub> list3 = new List<VegStub>();
		foreach (JsonElement item5 in root.GetProperty("stubs").EnumerateArray())
		{
			list3.Add(new VegStub(Str(item5, "name"), Str(item5, "at"), District(Str(item5, "district"))));
		}
		Dictionary<uint, VegBlade> dictionary2 = new Dictionary<uint, VegBlade>();
		foreach (JsonProperty item6 in root.GetProperty("blades").EnumerateObject())
		{
			uint num = uint.Parse(item6.Name, CultureInfo.InvariantCulture);
			JsonElement value = item6.Value;
			dictionary2[num] = new VegBlade(num, Str(value, "model"), Str(value, "texture"), Floats(value, "sheet"), Floats(value, "mean"), value.GetProperty("instances").GetInt64());
		}
		List<VegImageInfo> list4 = new List<VegImageInfo>();
		int num2 = 0;
		foreach (JsonElement item7 in root.GetProperty("images").EnumerateArray())
		{
			list4.Add(new VegImageInfo(num2++, Str(item7, "format"), item7.GetProperty("width").GetInt32(), item7.GetProperty("height").GetInt32(), item7.GetProperty("levels").GetInt32(), item7.GetProperty("green").GetBoolean()));
		}
		JsonElement property = root.GetProperty("albedo");
		JsonElement property2 = property.GetProperty("rgb");
		VegAlbedo albedo = new VegAlbedo((property.GetProperty("image").ValueKind == JsonValueKind.Number) ? new int?(property.GetProperty("image").GetInt32()) : ((int?)null), property2[0].GetByte(), property2[1].GetByte(), property2[2].GetByte(), property.GetProperty("y").GetDouble(), property.TryGetProperty("fallback", out var value2) && value2.GetBoolean());
		Dictionary<string, IReadOnlyDictionary<string, int>> dictionary3 = new Dictionary<string, IReadOnlyDictionary<string, int>>(StringComparer.Ordinal);
		foreach (JsonProperty item8 in root.GetProperty("counts").EnumerateObject())
		{
			Dictionary<string, int> dictionary4 = new Dictionary<string, int>(StringComparer.Ordinal);
			foreach (JsonProperty item9 in item8.Value.EnumerateObject())
			{
				dictionary4[item9.Name] = item9.Value.GetProperty("files").GetInt32();
			}
			dictionary3[item8.Name] = dictionary4;
		}
		return new VegetationInventory(@int, game, sha, dictionary, list, list2, list3, dictionary2, list4, albedo, dictionary3);
	}

	private static string? District(string? id)
	{
		if (id == null)
		{
			return null;
		}
		if (!VegetationData.IsDistrict(id))
		{
			throw new InvalidDataException("Опись растительности: неизвестный район «" + id + "».");
		}
		return id;
	}

	private static string? Str(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}

	private static IReadOnlyList<string> Strings(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return Array.Empty<string>();
		}
		string[] array = new string[value.GetArrayLength()];
		int num = 0;
		foreach (JsonElement item in value.EnumerateArray())
		{
			array[num++] = item.GetString() ?? "";
		}
		return array;
	}

	private static float[] Floats(JsonElement e, string name)
	{
		JsonElement property = e.GetProperty(name);
		float[] array = new float[property.GetArrayLength()];
		int num = 0;
		foreach (JsonElement item in property.EnumerateArray())
		{
			array[num++] = item.GetSingle();
		}
		return array;
	}

	private static IReadOnlyList<VegGreenTexture> GreenOf(JsonElement e)
	{
		if (!e.TryGetProperty("green", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return Array.Empty<VegGreenTexture>();
		}
		List<VegGreenTexture> list = new List<VegGreenTexture>(value.GetArrayLength());
		foreach (JsonElement item in value.EnumerateArray())
		{
			list.Add(new VegGreenTexture(item[0].GetString() ?? "", item[1].GetInt32(), item[2].GetInt32() != 0));
		}
		return list;
	}

	private static VegPlace? PlaceOf(JsonElement e)
	{
		if (!e.TryGetProperty("place", out var value) || value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 6)
		{
			return null;
		}
		return new VegPlace(value[0].GetSingle(), value[1].GetSingle(), value[2].GetSingle(), value[3].GetSingle(), value[4].GetSingle(), value[5].GetSingle());
	}
}
