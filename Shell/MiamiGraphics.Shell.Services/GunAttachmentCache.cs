using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.System;
using MiamiGraphics.Shell.Admin;
using MiamiGraphics.Shell.Bridge;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Shell.Services;

internal sealed class GunAttachmentCache
{
	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	public async Task<Dictionary<string, byte[]>> FetchAsync(GunpackItem pack, IReadOnlyCollection<string> models, CancellationToken ct)
	{
		Dictionary<string, byte[]> result = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		if (models.Count == 0 || string.IsNullOrWhiteSpace(pack.WeaponsRpfUrl))
		{
			return result;
		}
		string s = (string.IsNullOrWhiteSpace(pack.WeaponsRpfSha256) ? "nosha" : pack.WeaponsRpfSha256.Substring(0, Math.Min(12, pack.WeaponsRpfSha256.Length)));
		string dir = Path.Combine(WorkDirDefaults.ResultBaseDir, "Gunpacks", "attach-" + Safe(pack.Id) + "-" + Safe(s));
		string indexPath = Path.Combine(dir, "index.json");
		Dictionary<string, List<string>> index = ReadIndex(indexPath);
		List<string> missing = models.Where((string m) => !index.ContainsKey(m)).ToList();
		if (missing.Count > 0)
		{
			List<(string, byte[])> list = await Task.Run(() => ReadFromRemote(pack.WeaponsRpfUrl, missing, ct), ct);
			Directory.CreateDirectory(dir);
			foreach (string item2 in missing)
			{
				index[item2] = new List<string>();
			}
			foreach (var item3 in list)
			{
				string name = item3.Item1;
				byte[] item = item3.Item2;
				string model = GunAttachments.ModelOf(name, missing);
				if (model != null)
				{
					await File.WriteAllBytesAsync(Path.Combine(dir, name), item, ct);
					index[model].Add(name);
				}
			}
			await File.WriteAllTextAsync(indexPath, JsonSerializer.Serialize(index, Json), ct);
		}
		foreach (string model2 in models)
		{
			if (!index.TryGetValue(model2, out List<string> value))
			{
				continue;
			}
			foreach (string item4 in value)
			{
				string path = Path.Combine(dir, item4);
				if (File.Exists(path))
				{
					Dictionary<string, byte[]> dictionary = result;
					string name = item4;
					dictionary[name] = await File.ReadAllBytesAsync(path, ct);
				}
			}
		}
		return result;
	}

	private static List<(string Name, byte[] Bytes)> ReadFromRemote(string url, IReadOnlyCollection<string> models, CancellationToken ct)
	{
		Exception ex = null;
		foreach (string item in AppBridge.BuildDownloadCandidates(url))
		{
			ct.ThrowIfCancellationRequested();
			try
			{
				using HttpClient http = HttpClientFactory.CreateFragmenting(TimeSpan.FromSeconds(30.0));
				using HttpRangeStream stream = HttpRangeStream.OpenAsync(http, item, ct).GetAwaiter().GetResult();
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, Path.GetFileName(new Uri(item).AbsolutePath));
				List<(string, byte[])> found = new List<(string, byte[])>();
				Walk(rageArchiveWrapper.Root);
				return found;
				void Walk(IArchiveDirectory d)
				{
					IArchiveFile[] files = d.GetFiles();
					foreach (IArchiveFile archiveFile in files)
					{
						if (GunAttachments.ModelOf(archiveFile.Name, models) != null)
						{
							using MemoryStream memoryStream = new MemoryStream();
							archiveFile.Export(memoryStream);
							found.Add((archiveFile.Name, memoryStream.ToArray()));
						}
					}
					IArchiveDirectory[] directories = d.GetDirectories();
					for (int i = 0; i < directories.Length; i++)
					{
						Walk(directories[i]);
					}
				}
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception ex3)
			{
				ex = ex3;
			}
		}
		throw new IOException("pack attachments unreadable: " + ex?.Message, ex);
	}

	private static Dictionary<string, List<string>> ReadIndex(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				return new Dictionary<string, List<string>>(JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(path)) ?? new Dictionary<string, List<string>>(), StringComparer.OrdinalIgnoreCase);
			}
		}
		catch
		{
		}
		return new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
	}

	private static string Safe(string s)
	{
		return string.Concat((s ?? "").Select((char c) =>
		{
			bool flag = char.IsAsciiLetterOrDigit(c);
			if (!flag)
			{
				bool flag2 = ((c == '-' || c == '_') ? true : false);
				flag = flag2;
			}
			return (!flag) ? '_' : c;
		}));
	}
}
