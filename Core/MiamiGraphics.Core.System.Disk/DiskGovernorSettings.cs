using System.IO;
using System.Text.Json;

namespace MiamiGraphics.Core.System.Disk;

public static class DiskGovernorSettings
{
	private sealed class Stored
	{
		public bool? FastInstall { get; set; }
	}

	public const bool DefaultFastInstall = false;

	public static string DefaultPath => Path.Combine(AppIdentity.DataRoot, "config", "disk_governor.json");

	public static bool FastInstall(string? path = null)
	{
		try
		{
			if (path == null)
			{
				path = DefaultPath;
			}
			if (!File.Exists(path))
			{
				return false;
			}
			return JsonSerializer.Deserialize<Stored>(File.ReadAllText(path))?.FastInstall == true;
		}
		catch
		{
			return false;
		}
	}

	public static void SetFastInstall(bool fast, string? path = null)
	{
		string? path2 = path ?? DefaultPath;
		Directory.CreateDirectory(Path.GetDirectoryName(path2));
		FileSwap.WriteAllTextAtomic(path2, JsonSerializer.Serialize(new Stored
		{
			FastInstall = fast
		}));
		if (path == null)
		{
			DiskGovernor.Shared.FastMode = fast;
		}
	}
}
