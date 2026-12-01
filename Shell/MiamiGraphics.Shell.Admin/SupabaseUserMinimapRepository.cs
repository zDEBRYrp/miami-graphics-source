using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Admin;

public sealed class SupabaseUserMinimapRepository
{
	public sealed class Row
	{
		public string? Id { get; set; }

		public string? Name { get; set; }

		public JsonElement? Tweaks { get; set; }

		public string? BaseKind { get; set; }

		public string? BaseId { get; set; }

		public string? BaseName { get; set; }

		public string? ShareCode { get; set; }

		public string? FromCode { get; set; }

		public DateTime CreatedAt { get; set; }

		public DateTime UpdatedAt { get; set; }
	}

	private sealed class CodeRow
	{
		public string? Code { get; set; }
	}

	private readonly SupabaseClient _sb;

	private static string? Token => SupabaseClient.UserSessionToken;

	public SupabaseUserMinimapRepository(SupabaseClient sb)
	{
		_sb = sb;
	}

	public Task<List<Row>> MineAsync()
	{
		return _sb.RpcManyAsync<Row>("user_minimaps_mine_secure", new
		{
			p_token = Token
		});
	}

	public Task<Row?> GetAsync(string id)
	{
		return _sb.RpcSingleAsync<Row>("user_minimap_get_secure", new
		{
			p_token = Token,
			p_id = id
		});
	}

	public Task<Row?> SaveAsync(string? id, string name, JsonElement tweaks, string? baseKind, string? baseId, string? baseName, string? fromCode)
	{
		return _sb.RpcSingleAsync<Row>("user_minimap_save_secure", new
		{
			p_token = Token,
			p_id = id,
			p_name = name,
			p_tweaks = tweaks,
			p_base_kind = baseKind,
			p_base_id = baseId,
			p_base_name = baseName,
			p_from_code = fromCode
		});
	}

	public Task DeleteAsync(string id)
	{
		return _sb.RpcVoidAsync("user_minimap_delete_secure", new
		{
			p_token = Token,
			p_id = id
		});
	}

	public async Task<string?> ShareAsync(string id)
	{
		return (await _sb.RpcSingleAsync<CodeRow>("user_minimap_share_secure", new
		{
			p_token = Token,
			p_id = id
		}))?.Code;
	}

	public Task<Row?> ByCodeAsync(string code)
	{
		return _sb.RpcSingleAsync<Row>("user_minimap_by_code", new
		{
			p_code = code
		});
	}
}
