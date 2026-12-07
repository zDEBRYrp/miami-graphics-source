using System;
using System.IO;
using System.Text.Json;

namespace MiamiGraphics.Core.Update;

public static class ReleaseState
{
	public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config", "release_state.json");

	public static long InstalledSequence(string currentVersion, string? path = null)
	{
		try
		{
			if (path == null)
			{
				path = DefaultPath;
			}
			if (!File.Exists(path))
			{
				return 0L;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(path));
			JsonElement rootElement = jsonDocument.RootElement;
			string? a = ((rootElement.TryGetProperty("version", out var value) && value.ValueKind == JsonValueKind.String) ? value.GetString() : null);
			long val = ((rootElement.TryGetProperty("sequence", out var value2) && value2.ValueKind == JsonValueKind.Number && value2.TryGetInt64(out var value3)) ? value3 : 0);
			return SameVersion(a, currentVersion) ? Math.Max(0L, val) : 0;
		}
		catch
		{
			return 0L;
		}
	}

	public static void Save(SignedRelease rel, string? path = null)
	{
		if (path == null)
		{
			path = DefaultPath;
		}
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		string text = path + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(new
		{
			version = rel.Version,
			sequence = rel.Sequence
		}));
		File.Move(text, path, overwrite: true);
	}

	public static bool SameVersion(string? a, string? b)
	{
		Version version = NormVersion(a);
		if (version != null)
		{
			return version == NormVersion(b);
		}
		return false;
	}

	public static bool IsNewer(string? candidate, string? installed)
	{
		Version version = NormVersion(candidate);
		if ((object)version == null)
		{
			return false;
		}
		Version version2 = NormVersion(installed);
		if ((object)version2 != null)
		{
			return version > version2;
		}
		return true;
	}

	private static Version? NormVersion(string? s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return null;
		}
		string text = s.Trim();
		int num = text.IndexOfAny(new char[3] { '-', '+', ' ' });
		if (num > 0)
		{
			text = text.Substring(0, num);
		}
		if (!Version.TryParse(text, out Version result))
		{
			return null;
		}
		return new Version(result.Major, result.Minor, Math.Max(0, result.Build), Math.Max(0, result.Revision));
	}
}
