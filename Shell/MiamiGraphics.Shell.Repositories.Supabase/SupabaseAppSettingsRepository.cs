using System;
using System.Threading.Tasks;
using MiamiGraphics.Bridge;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Repositories.Supabase;

internal sealed class SupabaseAppSettingsRepository : IAppSettingsRepository
{
	private sealed class Row
	{
		public string DeviceId { get; set; } = string.Empty;

		public string Language { get; set; } = "ru";

		public string AccentColor { get; set; } = "slate";

		public string? Background { get; set; } = "cubes";

		public bool PolygonsEnabled { get; set; } = true;

		public bool SidebarCollapsed { get; set; }

		public DateTime UpdatedAt { get; set; }
	}

	private readonly SupabaseClient _sb;

	private readonly string _deviceId;

	private static AppSettingsDto Defaults => new AppSettingsDto(Loc.Language, "slate", "cubes", PolygonsEnabled: true, SidebarCollapsed: false);

	public SupabaseAppSettingsRepository(SupabaseClient sb, string deviceId)
	{
		_sb = sb;
		_deviceId = deviceId;
	}

	public async Task<AppSettingsDto> GetAsync()
	{
		Row row;
		try
		{
			row = await _sb.SelectOneAsync<Row>("app_settings", "device_id=eq." + Uri.EscapeDataString(_deviceId) + "&select=*");
		}
		catch
		{
			return Defaults;
		}
		if (row == null)
		{
			return Defaults;
		}
		string background = ((string.IsNullOrEmpty(row.Background) || row.Background == "polygons") ? Defaults.Background : row.Background);
		return new AppSettingsDto(row.Language, row.AccentColor, background, row.PolygonsEnabled, row.SidebarCollapsed);
	}

	public Task SaveAsync(AppSettingsDto settings)
	{
		Row row = new Row
		{
			DeviceId = _deviceId,
			Language = settings.Language,
			AccentColor = settings.AccentColor,
			Background = settings.Background,
			PolygonsEnabled = settings.PolygonsEnabled,
			SidebarCollapsed = settings.SidebarCollapsed,
			UpdatedAt = DateTime.UtcNow
		};
		return _sb.UpsertAsync("app_settings", row);
	}
}
