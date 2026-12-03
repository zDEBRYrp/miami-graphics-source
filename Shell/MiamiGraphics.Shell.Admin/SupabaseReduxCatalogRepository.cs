using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Admin;

public sealed class SupabaseReduxCatalogRepository : IReduxCatalogRepository
{
	private sealed class Row
	{
		public string Id { get; set; } = string.Empty;

		public string Name { get; set; } = string.Empty;

		public string Author { get; set; } = string.Empty;

		public string AuthorLink { get; set; } = string.Empty;

		public string Description { get; set; } = string.Empty;

		public string VideoUrl { get; set; } = string.Empty;

		public string PreviewUrl { get; set; } = string.Empty;

		public List<string>? GalleryUrls { get; set; }

		public R2UrlsLocal? R2Urls { get; set; }

		public long PatchSizeBytes { get; set; }

		public string? PatchSha256 { get; set; }

		public string TargetGtaVersion { get; set; } = string.Empty;

		public List<string>? SupportedServers { get; set; }

		public bool IsVerified { get; set; }

		public Dictionary<string, ReduxComponentInfo>? Components { get; set; }

		public Dictionary<string, string>? ComponentScreenshots { get; set; }

		public Dictionary<string, List<string>>? ComponentGallery { get; set; }

		public Dictionary<string, Dictionary<string, string>>? ComponentVariants { get; set; }

		public DateTime UploadedAt { get; set; }

		public string UploadedBy { get; set; } = string.Empty;

		public string Status { get; set; } = "published";

		public int ViewerPriority { get; set; }

		public long DownloadCount { get; set; }

		public bool TagNew { get; set; }

		public bool TagBest { get; set; }

		public bool ArmorStandaloneInstallHidden { get; set; }

		public List<string>? CoverRisk { get; set; }
	}

	private readonly SupabaseClient _sb;

	private readonly IAdminConfigService _adminConfig;

	public SupabaseReduxCatalogRepository(SupabaseClient sb, IAdminConfigService adminConfig)
	{
		_sb = sb;
		_adminConfig = adminConfig;
	}

	private async Task<string> ServiceKeyAsync()
	{
		string supabaseServiceKey = (await _adminConfig.GetAsync()).SupabaseServiceKey;
		if (string.IsNullOrWhiteSpace(supabaseServiceKey))
		{
			throw new InvalidOperationException("Не задан Supabase Service Role Key в Admin → Настройки (запись каталога заблокирована RLS для anon).");
		}
		return supabaseServiceKey;
	}

	public async Task<List<ReduxItem>> ListAsync(ReduxFilter? filter = null)
	{
		IEnumerable<Row> source = await _sb.SelectAsync<Row>("redux_items", "select=*&order=uploaded_at.desc");
		if (!string.IsNullOrWhiteSpace(filter?.SearchText))
		{
			string t = filter.SearchText.Trim().ToLowerInvariant();
			source = source.Where((Row x) => x.Name.ToLowerInvariant().Contains(t) || x.Author.ToLowerInvariant().Contains(t));
		}
		if (!string.IsNullOrWhiteSpace(filter?.Server))
		{
			source = source.Where((Row x) => x.SupportedServers != null && x.SupportedServers.Contains(filter.Server));
		}
		if (!string.IsNullOrWhiteSpace(filter?.Status))
		{
			source = source.Where((Row x) => x.Status == filter.Status);
		}
		return source.Select(ToItem).ToList();
	}

	public async Task<ReduxItem?> GetByIdAsync(string id)
	{
		Row row = await _sb.SelectOneAsync<Row>("redux_items", "id=eq." + Uri.EscapeDataString(id) + "&select=*");
		return (row == null) ? null : ToItem(row);
	}

	public async Task<ReduxItem?> FindByPatchSha256Async(string sha256)
	{
		if (string.IsNullOrWhiteSpace(sha256))
		{
			return null;
		}
		Row row = await _sb.SelectOneAsync<Row>("redux_items", "patch_sha256=eq." + Uri.EscapeDataString(sha256) + "&select=*");
		return (row == null) ? null : ToItem(row);
	}

	public async Task AddAsync(ReduxItem item)
	{
		SupabaseClient sb = _sb;
		Row row = ToRow(item);
		await sb.UpsertWithServiceRoleAsync("redux_items", row, await ServiceKeyAsync());
	}

	public async Task UpdateAsync(string id, Action<ReduxItem> update)
	{
		ReduxItem reduxItem = await GetByIdAsync(id);
		if (reduxItem != null)
		{
			update(reduxItem);
			SupabaseClient sb = _sb;
			Row row = ToRow(reduxItem);
			await sb.UpsertWithServiceRoleAsync("redux_items", row, await ServiceKeyAsync());
		}
	}

	public async Task DeleteAsync(string id)
	{
		SupabaseClient sb = _sb;
		string query = "id=eq." + Uri.EscapeDataString(id);
		await sb.DeleteWithServiceRoleAsync("redux_items", query, await ServiceKeyAsync());
	}

	private static ReduxItem ToItem(Row r)
	{
		ReduxItem reduxItem = new ReduxItem
		{
			Id = r.Id,
			Name = r.Name,
			Author = r.Author,
			AuthorLink = r.AuthorLink,
			Description = r.Description,
			VideoUrl = r.VideoUrl,
			PreviewUrl = r.PreviewUrl,
			GalleryUrls = (r.GalleryUrls ?? new List<string>()),
			R2Urls = r.R2Urls,
			PatchSizeBytes = r.PatchSizeBytes,
			PatchSha256 = (r.PatchSha256 ?? string.Empty),
			TargetGtaVersion = r.TargetGtaVersion,
			SupportedServers = (r.SupportedServers ?? new List<string>()),
			IsVerified = r.IsVerified,
			Components = (r.Components ?? new Dictionary<string, ReduxComponentInfo>()),
			ComponentScreenshots = (r.ComponentScreenshots ?? new Dictionary<string, string>()),
			ComponentGallery = (r.ComponentGallery ?? new Dictionary<string, List<string>>()),
			ComponentVariants = (r.ComponentVariants ?? new Dictionary<string, Dictionary<string, string>>()),
			UploadedAt = r.UploadedAt,
			UploadedBy = r.UploadedBy,
			Status = r.Status,
			ViewerPriority = r.ViewerPriority,
			DownloadCount = r.DownloadCount,
			TagNew = r.TagNew,
			TagBest = r.TagBest,
			ArmorStandaloneInstallHidden = r.ArmorStandaloneInstallHidden
		};
		List<string> coverRisk = r.CoverRisk;
		reduxItem.CoverRisk = ((coverRisk != null && coverRisk.Count > 0) ? coverRisk : null);
		return reduxItem;
	}

	private static Row ToRow(ReduxItem i)
	{
		return new Row
		{
			Id = i.Id,
			Name = i.Name,
			Author = i.Author,
			AuthorLink = i.AuthorLink,
			Description = i.Description,
			VideoUrl = i.VideoUrl,
			PreviewUrl = i.PreviewUrl,
			GalleryUrls = i.GalleryUrls,
			R2Urls = i.R2Urls,
			PatchSizeBytes = i.PatchSizeBytes,
			PatchSha256 = i.PatchSha256,
			TargetGtaVersion = i.TargetGtaVersion,
			SupportedServers = i.SupportedServers,
			IsVerified = i.IsVerified,
			Components = i.Components,
			ComponentScreenshots = i.ComponentScreenshots,
			ComponentGallery = i.ComponentGallery,
			ComponentVariants = i.ComponentVariants,
			UploadedAt = i.UploadedAt,
			UploadedBy = i.UploadedBy,
			Status = i.Status,
			ViewerPriority = i.ViewerPriority,
			DownloadCount = i.DownloadCount,
			TagNew = i.TagNew,
			TagBest = i.TagBest,
			ArmorStandaloneInstallHidden = i.ArmorStandaloneInstallHidden
		};
	}
}
