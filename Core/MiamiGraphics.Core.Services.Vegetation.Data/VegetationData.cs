using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MiamiGraphics.Core.Services.Vegetation.Data;

public static class VegetationData
{
	public const string InventoryFile = "inventory.v1.json.gz";

	public const string GreenFile = "green.v1.mgvp";

	public const string LocationsFile = "locations.v1.json";

	public static readonly IReadOnlyList<string> Districts = new string[9] { "city", "vinewood", "chumash", "tataviam", "harmony", "zancudo", "desert", "grapeseed", "paleto" };

	public static bool IsDistrict(string? id)
	{
		if (id != null)
		{
			return Districts.Contains(id);
		}
		return false;
	}

	public static string? LocateDir(string? explicitDir = null)
	{
		if (!string.IsNullOrWhiteSpace(explicitDir))
		{
			string fullPath = Path.GetFullPath(explicitDir);
			if (HasData(fullPath))
			{
				return fullPath;
			}
		}
		string text = Path.Combine(AppContext.BaseDirectory, "templates", "vegetation");
		if (HasData(text))
		{
			return Path.GetFullPath(text);
		}
		for (DirectoryInfo directoryInfo = new DirectoryInfo(AppContext.BaseDirectory); directoryInfo != null; directoryInfo = directoryInfo.Parent)
		{
			string text2 = Path.Combine(directoryInfo.FullName, "MiamiGraphics.Core", "templates", "vegetation");
			if (HasData(text2))
			{
				return text2;
			}
		}
		return null;
	}

	public static string RequireDir(string? explicitDir = null)
	{
		return LocateDir(explicitDir) ?? throw new DirectoryNotFoundException("Нет данных растительности (templates/vegetation). Переустанови лаунчер.");
	}

	public static string InventoryPath(string dir)
	{
		return Path.Combine(dir, "inventory.v1.json.gz");
	}

	public static string GreenPath(string dir)
	{
		return Path.Combine(dir, "green.v1.mgvp");
	}

	public static string LocationsPath(string dir)
	{
		return Path.Combine(dir, "locations.v1.json");
	}

	private static bool HasData(string dir)
	{
		return File.Exists(Path.Combine(dir, "inventory.v1.json.gz"));
	}
}
