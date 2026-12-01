using System;
using System.IO;
using System.Text.Json;

namespace MiamiGraphics.Shell.Services;

public static class GunAttachmentSettings
{
	private sealed class Stored
	{
		public bool InvisibleAttachments { get; set; } = true;
	}

	private static readonly object Gate = new object();

	private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
		WriteIndented = true
	};

	private static string ConfigPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config", "gun_attachments.json");

	public static bool InvisibleAttachments
	{
		get
		{
			lock (Gate)
			{
				try
				{
					if (!File.Exists(ConfigPath))
					{
						return true;
					}
					return JsonSerializer.Deserialize<Stored>(File.ReadAllText(ConfigPath), JsonOpts)?.InvisibleAttachments ?? true;
				}
				catch (Exception)
				{
					return true;
				}
			}
		}
	}

	public static void SetInvisibleAttachments(bool invisible)
	{
		lock (Gate)
		{
			string configPath = ConfigPath;
			Directory.CreateDirectory(Path.GetDirectoryName(configPath));
			string text = configPath + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(new Stored
			{
				InvisibleAttachments = invisible
			}, JsonOpts));
			File.Move(text, configPath, overwrite: true);
		}
	}
}
