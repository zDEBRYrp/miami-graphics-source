using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MiamiGraphics.Bridge;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Admin;

public sealed class SupabaseUserMapRepository
{
	private sealed class Row
	{
		public string? Id { get; set; }

		public string? OwnerId { get; set; }

		public string? OwnerName { get; set; }

		public string? Name { get; set; }

		public string? BaseId { get; set; }

		public string? PreviewUrl { get; set; }

		public string? Status { get; set; }

		public long DownloadCount { get; set; }

		public DateTime CreatedAt { get; set; }

		public DateTime UpdatedAt { get; set; }

		public JsonElement? Recipe { get; set; }
	}

	private readonly SupabaseClient _sb;

	private const string ListColumns = "id,owner_id,owner_name,name,base_id,preview_url,status,download_count,created_at,updated_at";

	private static string? Token => SupabaseClient.UserSessionToken;

	public SupabaseUserMapRepository(SupabaseClient sb)
	{
		_sb = sb;
	}

	public async Task<List<UserMapDto>> ListPublishedAsync()
	{
		return (await _sb.SelectAllPagedAsync<Row>("user_maps", "select=id,owner_id,owner_name,name,base_id,preview_url,status,download_count,created_at,updated_at&status=eq.published")).OrderByDescending((Row r) => r.CreatedAt).Select(ToDto).ToList();
	}

	public async Task<List<UserMapDto>> MineAsync()
	{
		if (string.IsNullOrEmpty(Token))
		{
			return new List<UserMapDto>();
		}
		return (await _sb.RpcManyAsync<Row>("user_maps_mine_secure", new
		{
			p_token = Token
		})).Select(ToDto).ToList();
	}

	public async Task<UserMapDto?> GetAsync(string id)
	{
		Row row = await _sb.RpcSingleAsync<Row>("user_map_get", new
		{
			p_token = (Token ?? string.Empty),
			p_id = id
		});
		return (row == null) ? null : ToDto(row);
	}

	public async Task<UserMapDto?> SaveAsync(string? id, string name, string baseId, JsonElement recipe, string? previewUrl, bool publish)
	{
		Row row = await _sb.RpcSingleAsync<Row>("user_map_save_secure", new
		{
			p_token = Token,
			p_id = id,
			p_name = name,
			p_base_id = baseId,
			p_recipe = recipe,
			p_preview_url = previewUrl,
			p_publish = publish
		});
		return (row == null) ? null : ToDto(row);
	}

	public async Task<UserMapDto?> PublishAsync(string id, bool publish)
	{
		Row row = await _sb.RpcSingleAsync<Row>("user_map_publish_secure", new
		{
			p_token = Token,
			p_id = id,
			p_publish = publish
		});
		return (row == null) ? null : ToDto(row);
	}

	public Task DeleteAsync(string id)
	{
		return _sb.RpcVoidAsync("user_map_delete_secure", new
		{
			p_token = Token,
			p_id = id
		});
	}

	public Task IncrementDownloadsAsync(string id)
	{
		return _sb.RpcVoidAsync("user_map_increment_downloads", new
		{
			p_id = id
		});
	}

	private static UserMapDto ToDto(Row r)
	{
		string? id = r.Id ?? string.Empty;
		string? ownerId = r.OwnerId ?? string.Empty;
		string? ownerName = r.OwnerName ?? string.Empty;
		string? name = r.Name ?? string.Empty;
		string? baseId = r.BaseId ?? "vanilla";
		string? previewUrl = r.PreviewUrl;
		string? status = r.Status ?? "saved";
		long downloadCount = r.DownloadCount;
		DateTime createdAt = r.CreatedAt;
		DateTime updatedAt = r.UpdatedAt;
		JsonElement? recipe = r.Recipe;
		JsonElement? recipe2;
		if (recipe.HasValue)
		{
			JsonElement valueOrDefault = recipe.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Object)
			{
				recipe2 = valueOrDefault;
				goto IL_00a5;
			}
		}
		recipe2 = null;
		goto IL_00a5;
		IL_00a5:
		return new UserMapDto(id, ownerId, ownerName, name, baseId, previewUrl, status, downloadCount, createdAt, updatedAt, recipe2);
	}
}
