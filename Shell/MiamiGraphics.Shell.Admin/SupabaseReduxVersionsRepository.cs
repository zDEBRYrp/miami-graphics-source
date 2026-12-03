using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Admin;

public sealed class SupabaseReduxVersionsRepository : IReduxVersionsRepository
{
	private sealed class Row
	{
		public Guid? Id { get; set; }

		public string ReduxId { get; set; } = string.Empty;

		public int Slot { get; set; }

		public string Label { get; set; } = string.Empty;

		public string? PatchUrl { get; set; }

		public long PatchSizeBytes { get; set; }

		public string? PatchSha256 { get; set; }

		public string? SourceSha256 { get; set; }

		public string? TargetGtaVersion { get; set; }

		public Dictionary<string, ReduxComponentInfo>? Components { get; set; }

		public Dictionary<string, string>? ComponentUrls { get; set; }

		public string? ManifestUrl { get; set; }

		public string? ComponentMapUrl { get; set; }

		public string? ContentInfoUrl { get; set; }

		public JsonElement? Ships { get; set; }

		public JsonElement? CoverRisk { get; set; }

		public DateTime? CreatedAt { get; set; }

		public DateTime? UpdatedAt { get; set; }
	}

	private readonly SupabaseClient _sb;

	private readonly IAdminConfigService _adminConfig;

	public SupabaseReduxVersionsRepository(SupabaseClient sb, IAdminConfigService adminConfig)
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

	public async Task<List<ReduxVersion>> ListByReduxAsync(string reduxId)
	{
		return (await _sb.SelectAsync<Row>("redux_versions", "redux_id=eq." + Uri.EscapeDataString(reduxId) + "&order=slot.asc&select=*")).Select(ToVersion).ToList();
	}

	public async Task<ReduxVersion?> FindByPatchSha256Async(string sha256)
	{
		if (string.IsNullOrWhiteSpace(sha256))
		{
			return null;
		}
		Row row = await _sb.SelectOneAsync<Row>("redux_versions", "patch_sha256=eq." + Uri.EscapeDataString(sha256) + "&select=*");
		return (row == null) ? null : ToVersion(row);
	}

	public async Task<ReduxVersion?> FindBySourceSha256Async(string sha256)
	{
		if (string.IsNullOrWhiteSpace(sha256))
		{
			return null;
		}
		Row row = await _sb.SelectOneAsync<Row>("redux_versions", "source_sha256=eq." + Uri.EscapeDataString(sha256) + "&select=*");
		return (row == null) ? null : ToVersion(row);
	}

	public async Task UpsertAsync(ReduxVersion v)
	{
		SupabaseClient sb = _sb;
		Row row = ToRow(v);
		await sb.UpsertWithServiceRoleAsync("redux_versions", row, await ServiceKeyAsync());
	}

	public async Task DeleteAsync(Guid id)
	{
		SupabaseClient sb = _sb;
		string query = $"id=eq.{id}";
		await sb.DeleteWithServiceRoleAsync("redux_versions", query, await ServiceKeyAsync());
	}

	private static ReduxVersion ToVersion(Row r)
	{
		return new ReduxVersion
		{
			Id = (r.Id ?? Guid.Empty),
			ReduxId = r.ReduxId,
			Slot = r.Slot,
			Label = r.Label,
			PatchUrl = r.PatchUrl,
			PatchSizeBytes = r.PatchSizeBytes,
			PatchSha256 = r.PatchSha256,
			SourceSha256 = r.SourceSha256,
			TargetGtaVersion = r.TargetGtaVersion,
			Components = (r.Components ?? new Dictionary<string, ReduxComponentInfo>()),
			ComponentUrls = (r.ComponentUrls ?? new Dictionary<string, string>()),
			ManifestUrl = r.ManifestUrl,
			ComponentMapUrl = r.ComponentMapUrl,
			ContentInfoUrl = r.ContentInfoUrl,
			Ships = r.Ships,
			CoverRisk = r.CoverRisk,
			CreatedAt = r.CreatedAt.GetValueOrDefault(),
			UpdatedAt = r.UpdatedAt.GetValueOrDefault()
		};
	}

	private static Row ToRow(ReduxVersion v)
	{
		return new Row
		{
			Id = ((v.Id == Guid.Empty) ? Guid.NewGuid() : v.Id),
			ReduxId = v.ReduxId,
			Slot = v.Slot,
			Label = v.Label,
			PatchUrl = v.PatchUrl,
			PatchSizeBytes = v.PatchSizeBytes,
			PatchSha256 = v.PatchSha256,
			SourceSha256 = v.SourceSha256,
			TargetGtaVersion = v.TargetGtaVersion,
			Components = v.Components,
			ComponentUrls = v.ComponentUrls,
			ManifestUrl = v.ManifestUrl,
			ComponentMapUrl = v.ComponentMapUrl,
			ContentInfoUrl = v.ContentInfoUrl,
			Ships = v.Ships,
			CoverRisk = v.CoverRisk,
			CreatedAt = null,
			UpdatedAt = DateTime.UtcNow
		};
	}
}
