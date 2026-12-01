using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiamiGraphics.Core.Services.Vegetation.Contract;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed class InstalledManifest
{
	public static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		WriteIndented = false,
		DefaultIgnoreCondition = JsonIgnoreCondition.Never
	};

	public string Project { get; set; } = "";

	public string Signature { get; set; } = "";

	public DateTime At { get; set; }

	public List<string> Packs { get; set; } = new List<string>();

	public List<InstalledFile> Files { get; set; } = new List<InstalledFile>();

	public Dictionary<string, string> Sources { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public List<string> Missing { get; set; } = new List<string>();

	public string InventoryVersion { get; set; } = "";

	public int BuildVersion { get; set; } = 1;

	public long Bytes { get; set; }

	public static InstalledManifest FromBuild(VegetationPlan plan, VegetationBuildResult result, IEnumerable<string> packs, string inventoryVersion)
	{
		return new InstalledManifest
		{
			Project = VegetationProject.Serialize(plan.Project),
			Signature = plan.Signature,
			At = DateTime.UtcNow,
			Packs = packs.ToList(),
			Files = (from m in result.Manifest.Values.OrderBy((VegManifestEntry m) => m.Name, StringComparer.Ordinal)
				select new InstalledFile(m.Name, m.Sha256, m.Size, m.Identity)).ToList(),
			Sources = new Dictionary<string, string>(result.Sources, StringComparer.OrdinalIgnoreCase),
			Missing = result.Report.Missing.OrderBy((string n) => n, StringComparer.Ordinal).ToList(),
			InventoryVersion = inventoryVersion,
			BuildVersion = 1,
			Bytes = result.Manifest.Values.Sum((VegManifestEntry m) => m.Size)
		};
	}

	public string ToJson()
	{
		return JsonSerializer.Serialize(this, Json);
	}

	public static InstalledManifest? FromJson(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return null;
		}
		try
		{
			InstalledManifest installedManifest = JsonSerializer.Deserialize<InstalledManifest>(json, Json);
			if (installedManifest == null)
			{
				return null;
			}
			installedManifest.Sources = new Dictionary<string, string>(installedManifest.Sources ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
			return installedManifest;
		}
		catch
		{
			return null;
		}
	}

	public static InstalledManifest? Load(string path)
	{
		if (!File.Exists(path))
		{
			return null;
		}
		return FromJson(File.ReadAllText(path));
	}

	public void Save(string path)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
		string text = path + ".tmp";
		File.WriteAllText(text, ToJson());
		File.Move(text, path, overwrite: true);
	}

	public VegProject ProjectModel()
	{
		return VegetationProject.Normalize(Project);
	}
}
