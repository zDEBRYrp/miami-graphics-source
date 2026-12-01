using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.Services.Fingerprints;

public sealed class FingerprintIndex
{
	public sealed class Entry
	{
		[JsonPropertyName("redux")]
		public string Redux { get; set; } = "";

		[JsonPropertyName("slot")]
		public int Slot { get; set; }

		[JsonPropertyName("label")]
		public string? Label { get; set; }

		[JsonPropertyName("stamp")]
		public string Stamp { get; set; } = "";

		[JsonPropertyName("fps")]
		public Dictionary<string, string> Fps { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

		[JsonPropertyName("error")]
		public string? Error { get; set; }
	}

	public sealed record Row(string Id, string ReduxId, int Slot, string? Label, string UpdatedAt, IReadOnlyDictionary<string, string> ComponentUrls)
	{
		public string Stamp => UpdatedAt + "|" + string.Join("|", ComponentFingerprints.SourceComponents.Select((string c) => (!ComponentUrls.TryGetValue(c, out string value)) ? "" : value));
	}

	public sealed record Match(string Kind, string Fp, string VersionId, Entry Entry);

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = false
	};

	[JsonPropertyName("v")]
	public int V { get; set; } = 1;

	[JsonPropertyName("updated")]
	public DateTime Updated { get; set; }

	[JsonPropertyName("versions")]
	public Dictionary<string, Entry> Versions { get; set; } = new Dictionary<string, Entry>(StringComparer.Ordinal);

	public static FingerprintIndex Load(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				FingerprintIndex fingerprintIndex = JsonSerializer.Deserialize<FingerprintIndex>(File.ReadAllText(path));
				if (fingerprintIndex != null && fingerprintIndex.V == 1)
				{
					fingerprintIndex.Versions = new Dictionary<string, Entry>(fingerprintIndex.Versions, StringComparer.Ordinal);
					return fingerprintIndex;
				}
			}
		}
		catch
		{
		}
		return new FingerprintIndex();
	}

	public void Save(string path)
	{
		Updated = DateTime.UtcNow;
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
		string text = path + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(this, Json));
		File.Move(text, path, overwrite: true);
	}

	public async Task<int> RefreshAsync(IReadOnlyList<Row> rows, Func<string, CancellationToken, Task<Stream?>> openRemote, int parallel, Action<string>? log, CancellationToken ct)
	{
		HashSet<string> ids = rows.Select((Row r) => r.Id).ToHashSet(StringComparer.Ordinal);
		foreach (string item in Versions.Keys.Where((string k) => !ids.Contains(k)).ToList())
		{
			Versions.Remove(item);
		}
		List<Row> todo = rows.Where((Row r) => !Versions.TryGetValue(r.Id, out Entry value2) || value2.Stamp != r.Stamp || value2.Error != null).ToList();
		if (todo.Count == 0)
		{
			return 0;
		}
		ConcurrentDictionary<string, Entry> done = new ConcurrentDictionary<string, Entry>(StringComparer.Ordinal);
		int n = 0;
		await Parallel.ForEachAsync(todo, new ParallelOptions
		{
			MaxDegreeOfParallelism = Math.Max(1, parallel),
			CancellationToken = ct
		}, async (Row r, CancellationToken token) =>
		{
			Entry e = new Entry
			{
				Redux = r.ReduxId,
				Slot = r.Slot,
				Label = r.Label,
				Stamp = r.Stamp
			};
			List<IDisposable> opened = new List<IDisposable>();
			try
			{
				Dictionary<string, ComponentFingerprints.ISource> sources = new Dictionary<string, ComponentFingerprints.ISource>(StringComparer.Ordinal);
				string[] sourceComponents = ComponentFingerprints.SourceComponents;
				foreach (string c in sourceComponents)
				{
					if (r.ComponentUrls.TryGetValue(c, out string value2) && !string.IsNullOrWhiteSpace(value2))
					{
						Stream stream = await openRemote(value2, token);
						if (stream != null)
						{
							opened.Add(stream);
							ZipArchive zipArchive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
							opened.Add(zipArchive);
							sources[c] = new ComponentFingerprints.ZipSource(zipArchive);
						}
					}
				}
				Entry entry2 = e;
				entry2.Fps = await Task.Run(() => ComponentFingerprints.Compute((string key2) => (!sources.TryGetValue(key2, out ComponentFingerprints.ISource value4)) ? null : value4), token);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex2)
			{
				e.Error = ex2.Message;
			}
			finally
			{
				for (int num = opened.Count - 1; num >= 0; num--)
				{
					try
					{
						opened[num].Dispose();
					}
					catch
					{
					}
				}
			}
			done[r.Id] = e;
			int value3 = Interlocked.Increment(ref n);
			log?.Invoke($"{value3}/{todo.Count} {r.ReduxId} v{r.Slot}" + ((e.Error != null) ? (" ERROR " + e.Error) : ""));
		});
		foreach (var (key, value) in done)
		{
			Versions[key] = value;
		}
		return todo.Count;
	}

	public List<Match> Find(IReadOnlyDictionary<string, string> fps, string? excludeRedux)
	{
		List<Match> list = new List<Match>();
		foreach (KeyValuePair<string, Entry> version in Versions)
		{
			version.Deconstruct(out var key, out var value);
			string versionId = key;
			Entry entry = value;
			if (excludeRedux != null && string.Equals(entry.Redux, excludeRedux, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			foreach (KeyValuePair<string, string> fp in fps)
			{
				fp.Deconstruct(out key, out var value2);
				string text = key;
				string text2 = value2;
				if (entry.Fps.TryGetValue(text, out string value3) && value3 == text2)
				{
					list.Add(new Match(text, text2, versionId, entry));
				}
			}
		}
		return list.OrderBy((Match m) => Array.IndexOf(ComponentFingerprints.Kinds, m.Kind)).ThenBy((Match m) => m.Entry.Redux, StringComparer.Ordinal).ThenBy((Match m) => m.Entry.Slot)
			.ToList();
	}

	public List<(string Kind, string Fp, List<(string VersionId, Entry Entry)> Items)> Groups()
	{
		List<(string, string, List<(string, Entry)>)> list = new List<(string, string, List<(string, Entry)>)>();
		string[] kinds = ComponentFingerprints.Kinds;
		foreach (string kind in kinds)
		{
			foreach (IGrouping<string, KeyValuePair<string, Entry>> item in Versions.Where((KeyValuePair<string, Entry> kv) => kv.Value.Fps.ContainsKey(kind)).GroupBy((KeyValuePair<string, Entry> kv) => kv.Value.Fps[kind], StringComparer.Ordinal))
			{
				List<(string, Entry)> list2 = item.Select((KeyValuePair<string, Entry> kv) => (Key: kv.Key, Value: kv.Value)).OrderBy(((string Key, Entry Value) x) => x.Value.Redux, StringComparer.Ordinal).ThenBy(((string Key, Entry Value) x) => x.Value.Slot)
					.ToList();
				if (list2.Select(((string Key, Entry Value) x) => x.Value.Redux).Distinct(StringComparer.OrdinalIgnoreCase).Count() >= 2)
				{
					list.Add((kind, item.Key, list2));
				}
			}
		}
		return list;
	}
}
