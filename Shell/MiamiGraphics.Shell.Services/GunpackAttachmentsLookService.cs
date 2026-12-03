using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.System;
using MiamiGraphics.Shell.Admin;
using MiamiGraphics.Shell.Bridge;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Shell.Services;

internal static class GunpackAttachmentsLookService
{
	public sealed record Entry(string Sha, string Look, List<string> Visible, List<string> Invisible);

	private sealed class UserPackRow
	{
		public string Id { get; set; } = "";

		public string? Attachments { get; set; }
	}

	private static readonly object Gate = new object();

	private static readonly SemaphoreSlim ProbeGate = new SemaphoreSlim(3, 3);

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNameCaseInsensitive = true
	};

	private static Dictionary<string, Entry>? _cache;

	private static string CachePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "cache", "gunpack_attachments.json");

	private static string LocalUserPackAttachmentsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "cache", "user_gunpack_attachments.json");

	private static Dictionary<string, Entry> Cache()
	{
		lock (Gate)
		{
			if (_cache != null)
			{
				return _cache;
			}
			try
			{
				if (File.Exists(CachePath))
				{
					_cache = new Dictionary<string, Entry>(JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(CachePath), Json) ?? new Dictionary<string, Entry>(), StringComparer.OrdinalIgnoreCase);
				}
			}
			catch (Exception)
			{
			}
			return _cache ?? (_cache = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase));
		}
	}

	private static void Remember(string packId, Entry e)
	{
		lock (Gate)
		{
			Dictionary<string, Entry> dictionary = Cache();
			dictionary[packId] = e;
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(CachePath));
				string text = CachePath + ".tmp";
				File.WriteAllText(text, JsonSerializer.Serialize(dictionary, Json));
				File.Move(text, CachePath, overwrite: true);
			}
			catch (Exception)
			{
			}
		}
	}

	private static string ShaKey(string? sha)
	{
		if (!string.IsNullOrWhiteSpace(sha))
		{
			return sha.Trim().ToLowerInvariant();
		}
		return "nosha";
	}

	public static Dictionary<string, string> CachedLooks(IEnumerable<GunpackItem> packs)
	{
		Dictionary<string, Entry> dictionary = Cache();
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		lock (Gate)
		{
			foreach (GunpackItem pack in packs)
			{
				if (dictionary.TryGetValue(pack.Id, out var value) && value.Sha == ShaKey(pack.WeaponsRpfSha256))
				{
					dictionary2[pack.Id] = value.Look;
				}
			}
			return dictionary2;
		}
	}

	public static async Task<Entry?> ProbeAsync(GunpackItem pack, CancellationToken ct)
	{
		if (pack.IsAnimated || string.IsNullOrWhiteSpace(pack.Id))
		{
			return null;
		}
		string sha = ShaKey(pack.WeaponsRpfSha256);
		lock (Gate)
		{
			if (Cache().TryGetValue(pack.Id, out Entry value) && value.Sha == sha)
			{
				return value;
			}
		}
		await ProbeGate.WaitAsync(ct);
		try
		{
			lock (Gate)
			{
				if (Cache().TryGetValue(pack.Id, out Entry value2) && value2.Sha == sha)
				{
					return value2;
				}
			}
			GunpackAttachmentsLook.Result res = null;
			string local = Path.Combine(WorkDirDefaults.ResultBaseDir, "Gunpacks", "install-" + Safe(pack.Id), "miami_weapon.rpf");
			if (File.Exists(local) && new FileInfo(local).Length == pack.WeaponsRpfSize && pack.WeaponsRpfSize > 0)
			{
				try
				{
					res = await Task.Run(() => RpfFileMutator.ClassifyAttachments(File.ReadAllBytes(local)), ct);
				}
				catch (Exception)
				{
				}
			}
			if ((object)res == null && !string.IsNullOrWhiteSpace(pack.WeaponsRpfUrl))
			{
				res = await Task.Run(() => ReadRemote(pack.WeaponsRpfUrl, ct), ct);
			}
			if ((object)res == null)
			{
				return null;
			}
			Entry entry = new Entry(sha, res.Look, res.Visible.ToList(), res.Invisible.ToList());
			Remember(pack.Id, entry);
			SessionLog.Info("gun-attach-look", $"«{pack.Name}»: {res.Look} (своих видимых {res.Visible.Count}, пустых {res.Invisible.Count})");
			return entry;
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception)
		{
			return null;
		}
		finally
		{
			ProbeGate.Release();
		}
	}

	private static GunpackAttachmentsLook.Result? ReadRemote(string url, CancellationToken ct)
	{
		foreach (string item in AppBridge.BuildDownloadCandidates(url))
		{
			ct.ThrowIfCancellationRequested();
			try
			{
				using HttpClient http = HttpClientFactory.CreateFragmenting(TimeSpan.FromSeconds(30.0));
				using HttpRangeStream stream = HttpRangeStream.OpenAsync(http, item, ct).GetAwaiter().GetResult();
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, Path.GetFileName(new Uri(item).AbsolutePath));
				Dictionary<string, IArchiveFile> byName = new Dictionary<string, IArchiveFile>(StringComparer.OrdinalIgnoreCase);
				IArchiveFile[] files = rageArchiveWrapper.Root.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					if (OverlayStubPolicy.IsAttachment(archiveFile.Name))
					{
						byName.TryAdd(archiveFile.Name, archiveFile);
					}
				}
				return GunpackAttachmentsLook.Classify(byName.Values.Select((IArchiveFile f) => (Name: f.Name, f.Size)), (string name) =>
				{
					if (!byName.TryGetValue(name, out IArchiveFile value))
					{
						return (byte[]?)null;
					}
					using MemoryStream memoryStream = new MemoryStream();
					value.Export(memoryStream);
					return memoryStream.ToArray();
				});
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception)
			{
			}
		}
		return null;
	}

	public static string? ClassifyFile(string rpfPath)
	{
		try
		{
			return RpfFileMutator.ClassifyAttachments(File.ReadAllBytes(rpfPath)).Look;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static async Task TryWriteDbAsync(string packId, string? look, string serviceRoleKey)
	{
		if (!GunpackAttachmentsLook.IsKnown(look) || string.IsNullOrWhiteSpace(serviceRoleKey))
		{
			return;
		}
		try
		{
			await new SupabaseClient().UpdateWithServiceRoleAsync("gunpacks", "id=eq." + Uri.EscapeDataString(packId), new Dictionary<string, object> { ["attachments"] = look }, serviceRoleKey);
		}
		catch (Exception)
		{
		}
	}

	public static Dictionary<string, string> LoadLocalUserPackAttachments()
	{
		try
		{
			if (File.Exists(LocalUserPackAttachmentsPath))
			{
				return new Dictionary<string, string>(JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(LocalUserPackAttachmentsPath)) ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
			}
		}
		catch
		{
		}
		return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
	}

	public static void SaveLocalUserPackAttachment(string packId, string value)
	{
		try
		{
			Dictionary<string, string> dictionary = LoadLocalUserPackAttachments();
			dictionary[packId] = value;
			Directory.CreateDirectory(Path.GetDirectoryName(LocalUserPackAttachmentsPath));
			File.WriteAllText(LocalUserPackAttachmentsPath, JsonSerializer.Serialize(dictionary));
		}
		catch (Exception)
		{
		}
	}

	public static async Task<bool> UserGunpackHidesAttachmentsAsync(string? userGunpackId)
	{
		if (string.IsNullOrWhiteSpace(userGunpackId))
		{
			return false;
		}
		try
		{
			string text = (await new SupabaseClient().SelectAsync<UserPackRow>("user_gunpacks", "select=id,attachments&id=eq." + Uri.EscapeDataString(userGunpackId))).FirstOrDefault()?.Attachments;
			if ((text == "hide" || text == "show") ? true : false)
			{
				return text == "hide";
			}
		}
		catch (Exception)
		{
		}
		string value;
		return LoadLocalUserPackAttachments().TryGetValue(userGunpackId, out value) && value == "hide";
	}

	public static async Task AddAttachmentStubsIfUserPackHidesAsync(string? userGunpackId, IDictionary<string, byte[]> files)
	{
		if (!(await UserGunpackHidesAttachmentsAsync(userGunpackId)))
		{
			return;
		}
		string text = AdditionalsResolver.TemplatesPath("overlaymags");
		if (text == null)
		{
			return;
		}
		int added = 0;
		foreach (string item in Directory.EnumerateFiles(text, "*.ydr"))
		{
			string fileName = Path.GetFileName(item);
			if (!files.ContainsKey(fileName))
			{
				string key = fileName;
				files[key] = await File.ReadAllBytesAsync(item);
				added++;
			}
		}
		SessionLog.Info("gun-attach-look", $"user pack {userGunpackId} hides attachments: +{added} stubs");
	}

	private static string Safe(string id)
	{
		StringBuilder stringBuilder = new StringBuilder(id.Length);
		foreach (char c in id)
		{
			stringBuilder.Append(Enumerable.Contains(Path.GetInvalidFileNameChars(), c) ? '_' : c);
		}
		string text = stringBuilder.ToString().TrimEnd('.', ' ');
		if (text.Length != 0)
		{
			return text;
		}
		return "_";
	}
}
