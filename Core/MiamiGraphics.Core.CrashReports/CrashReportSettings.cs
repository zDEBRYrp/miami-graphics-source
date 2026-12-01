using System.IO;
using System.Text.Json;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.CrashReports;

public static class CrashReportSettings
{
	private sealed class Stored
	{
		public bool? Enabled { get; set; }
	}

	public const bool DefaultEnabled = true;

	public static string DefaultPath => Path.Combine(AppIdentity.DataRoot, "config", "crash_reports.json");

	public static bool IsEnabled(string? path = null)
	{
		try
		{
			if (path == null)
			{
				path = DefaultPath;
			}
			if (!File.Exists(path))
			{
				return true;
			}
			return JsonSerializer.Deserialize<Stored>(File.ReadAllText(path))?.Enabled ?? true;
		}
		catch
		{
			return true;
		}
	}

	public static void Set(bool enabled, string? path = null)
	{
		if (path == null)
		{
			path = DefaultPath;
		}
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		string text = path + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(new Stored
		{
			Enabled = enabled
		}));
		File.Move(text, path, overwrite: true);
	}
}
