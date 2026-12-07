using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Update;

public static class BadVersions
{
	public sealed record Entry([property: JsonPropertyName("version")] string Version, [property: JsonPropertyName("reason")] string Reason, [property: JsonPropertyName("utc")] DateTime Utc);

	public const int MaxEntries = 20;

	public static List<Entry> Load(string? path = null)
	{
		try
		{
			if (path == null)
			{
				path = BootTrial.BadVersionsPath;
			}
			if (!File.Exists(path))
			{
				return new List<Entry>();
			}
			return JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(path))?.Where((Entry e) => !string.IsNullOrWhiteSpace(e.Version)).ToList() ?? new List<Entry>();
		}
		catch
		{
			return new List<Entry>();
		}
	}

	public static bool Contains(IEnumerable<Entry> list, string? version)
	{
		if (!string.IsNullOrWhiteSpace(version))
		{
			return list.Any((Entry e) => BootTrial.SameVersion(e.Version, version));
		}
		return false;
	}

	public static List<Entry> With(IEnumerable<Entry> list, string version, string reason, DateTime utc)
	{
		List<Entry> list2 = list.Where((Entry e) => !BootTrial.SameVersion(e.Version, version)).ToList();
		list2.Add(new Entry(version, reason, utc));
		return list2.OrderBy((Entry e) => e.Utc).Skip(Math.Max(0, list2.Count - 20)).ToList();
	}

	public static List<Entry> Without(IEnumerable<Entry> list, string version)
	{
		return list.Where((Entry e) => !BootTrial.SameVersion(e.Version, version)).ToList();
	}

	public static void Add(string version, string reason, string? path = null)
	{
		Save(With(Load(path), version, reason, DateTime.UtcNow), path);
	}

	public static void Remove(string version, string? path = null)
	{
		List<Entry> list = Load(path);
		if (Contains(list, version))
		{
			Save(Without(list, version), path);
		}
	}

	private static void Save(List<Entry> list, string? path)
	{
		try
		{
			if (path == null)
			{
				path = BootTrial.BadVersionsPath;
			}
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			string text = path + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(list, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
			File.Move(text, path, overwrite: true);
		}
		catch
		{
		}
	}

	public static T? PickLatestAllowed<T>(IEnumerable<T> rows, Func<T, string?> version, string current, IEnumerable<Entry> bad) where T : class
	{
		IReadOnlyCollection<Entry> badList = (bad as IReadOnlyCollection<Entry>) ?? bad.ToList();
		Version cur = BootTrial.NormalizeVersion(current);
		return (from r in rows
			where !string.IsNullOrWhiteSpace(version(r))
			where BootTrial.NormalizeVersion(version(r)) > cur
			where !Contains(badList, version(r))
			orderby BootTrial.NormalizeVersion(version(r)) descending
			select r).FirstOrDefault();
	}
}
