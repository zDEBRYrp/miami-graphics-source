using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Admin;

public sealed class SupabaseFeaturedPicksRepository : IFeaturedPicksRepository
{
	private sealed class Row
	{
		public int SlotIndex { get; set; }

		public string ReduxId { get; set; } = string.Empty;

		public string? Kind { get; set; }

		public DateTime? UpdatedAt { get; set; }
	}

	private readonly SupabaseClient _sb;

	private readonly IAdminConfigService _adminConfig;

	public SupabaseFeaturedPicksRepository(SupabaseClient sb, IAdminConfigService adminConfig)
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

	public async Task<List<FeaturedPick>> ListAsync()
	{
		return (await _sb.SelectAsync<Row>("featured_picks", "select=*&order=slot_index.asc")).Select(ToPick).ToList();
	}

	public async Task UpsertAsync(int slotIndex, string reduxId, string kind = "redux")
	{
		SupabaseClient sb = _sb;
		Row row = new Row
		{
			SlotIndex = slotIndex,
			ReduxId = reduxId,
			Kind = (string.Equals(kind, "gunpack", StringComparison.OrdinalIgnoreCase) ? "gunpack" : "redux"),
			UpdatedAt = null
		};
		await sb.UpsertWithServiceRoleAsync("featured_picks", row, await ServiceKeyAsync());
	}

	public async Task DeleteAsync(int slotIndex)
	{
		SupabaseClient sb = _sb;
		string query = $"slot_index=eq.{slotIndex}";
		await sb.DeleteWithServiceRoleAsync("featured_picks", query, await ServiceKeyAsync());
	}

	private static FeaturedPick ToPick(Row r)
	{
		return new FeaturedPick
		{
			SlotIndex = r.SlotIndex,
			ReduxId = r.ReduxId,
			Kind = (string.IsNullOrWhiteSpace(r.Kind) ? "redux" : r.Kind),
			UpdatedAt = r.UpdatedAt.GetValueOrDefault()
		};
	}
}
