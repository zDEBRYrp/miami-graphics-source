using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MiamiGraphics.Bridge;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Admin;

public sealed class SupabaseMappingWorksRepository
{
	private sealed class DraftRow
	{
		public string? Kind { get; set; }

		public JsonElement? Recipe { get; set; }

		public DateTime UpdatedAt { get; set; }
	}

	private sealed class Row
	{
		public string? Id { get; set; }

		public string? OwnerId { get; set; }

		public string? OwnerName { get; set; }

		public string? Kind { get; set; }

		public string? Name { get; set; }

		public string? PreviewUrl { get; set; }

		public string? Status { get; set; }

		public long DownloadCount { get; set; }

		public DateTime CreatedAt { get; set; }

		public DateTime UpdatedAt { get; set; }

		public JsonElement? Recipe { get; set; }

		public string[]? Sites { get; set; }

		public Dictionary<string, string>? SitePreviews { get; set; }
	}

	private readonly SupabaseClient _sb;

	private static readonly string[] ListColumnSets = new string[3] { "id,owner_id,owner_name,kind,name,preview_url,status,download_count,created_at,updated_at,sites,site_previews", "id,owner_id,owner_name,kind,name,preview_url,status,download_count,created_at,updated_at,sites", "id,owner_id,owner_name,kind,name,preview_url,status,download_count,created_at,updated_at" };

	private static volatile int _listColumnSet;

	private const string StopAt = "recipe";

	private static string? Token => SupabaseClient.UserSessionToken;

	public SupabaseMappingWorksRepository(SupabaseClient sb)
	{
		_sb = sb;
	}

	public async Task<List<MappingWorkDto>> ListPublishedAsync(string kind)
	{
		string filter = "&status=eq.published&kind=eq." + Uri.EscapeDataString(kind);
		List<Row> source;
		while (true)
		{
			int set = _listColumnSet;
			try
			{
				source = await _sb.SelectAllPagedAsync<Row>("user_mapping_works", "select=" + ListColumnSets[set] + filter);
			}
			catch (SupabaseException ex) when (set < ListColumnSets.Length - 1 && ex.Kind == SupabaseErrorKind.BadRequest && ex.Message.Contains("42703", StringComparison.Ordinal))
			{
				_listColumnSet = Math.Max(_listColumnSet, set + 1);
				continue;
			}
			break;
		}
		return source.OrderByDescending((Row r) => r.CreatedAt).Select(ToDto).ToList();
	}

	public async Task<List<MappingWorkDto>> MineAsync(string kind)
	{
		if (string.IsNullOrEmpty(Token))
		{
			return new List<MappingWorkDto>();
		}
		return (await _sb.RpcManyAsync<Row>("user_mapping_works_mine_secure", new
		{
			p_token = Token,
			p_kind = kind
		})).Select(ToDto).ToList();
	}

	public async Task<MappingWorkDto?> GetAsync(string id)
	{
		Row row = await _sb.RpcSingleAsync<Row>("user_mapping_work_get", new
		{
			p_token = (Token ?? string.Empty),
			p_id = id
		});
		return (row == null) ? null : ToDto(row);
	}

	public async Task<MappingWorkDto?> SaveAsync(string? id, string kind, string name, JsonElement recipe, string? previewUrl, bool publish)
	{
		Row row = await _sb.RpcSingleHeadAsync<Row>("user_mapping_work_save_secure", new
		{
			p_token = Token,
			p_id = id,
			p_kind = kind,
			p_name = name,
			p_recipe = recipe,
			p_preview_url = previewUrl,
			p_publish = publish
		}, "recipe");
		return (row == null) ? null : ToDto(WithoutRecipe(row, publish, previewUrl));
	}

	public async Task<MappingWorkDto?> PublishAsync(string id, bool publish)
	{
		Row row = await _sb.RpcSingleHeadAsync<Row>("user_mapping_work_publish_secure", new
		{
			p_token = Token,
			p_id = id,
			p_publish = publish
		}, "recipe");
		return (row == null) ? null : ToDto(WithoutRecipe(row, publish, null));
	}

	private static Row WithoutRecipe(Row r, bool publish, string? previewUrl)
	{
		Row row = r;
		if (row.Status == null)
		{
			string text = (row.Status = (publish ? "published" : "saved"));
		}
		row = r;
		if (row.PreviewUrl == null)
		{
			string text = (row.PreviewUrl = previewUrl);
		}
		if (r.UpdatedAt == default(DateTime))
		{
			r.UpdatedAt = DateTime.UtcNow;
		}
		if (r.CreatedAt == default(DateTime))
		{
			r.CreatedAt = r.UpdatedAt;
		}
		return r;
	}

	public Task DeleteAsync(string id)
	{
		return _sb.RpcVoidAsync("user_mapping_work_delete_secure", new
		{
			p_token = Token,
			p_id = id
		});
	}

	public Task IncrementDownloadsAsync(string id)
	{
		return _sb.RpcVoidAsync("user_mapping_work_increment_downloads", new
		{
			p_id = id
		});
	}

	public Task DraftSaveAsync(string kind, JsonElement recipe)
	{
		return _sb.RpcVoidAsync("user_mapping_draft_save_secure", new
		{
			p_token = Token,
			p_kind = kind,
			p_recipe = recipe
		});
	}

	public async Task<(JsonElement Recipe, DateTime UpdatedAt)?> DraftGetAsync(string kind)
	{
		DraftRow draftRow = (await _sb.RpcManyAsync<DraftRow>("user_mapping_draft_get_secure", new
		{
			p_token = Token,
			p_kind = kind
		})).FirstOrDefault();
		JsonElement? jsonElement = draftRow?.Recipe;
		(JsonElement, DateTime)? result;
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Object)
			{
				result = (valueOrDefault, draftRow.UpdatedAt);
				goto IL_00ea;
			}
		}
		result = null;
		goto IL_00ea;
		IL_00ea:
		return result;
	}

	public async Task<List<string>> DraftsMineAsync()
	{
		return (from r in await _sb.RpcManyAsync<DraftRow>("user_mapping_drafts_mine_secure", new
			{
				p_token = Token
			})
			select r.Kind ?? "" into k
			where k.Length > 0
			select k).ToList();
	}

	public Task DraftDeleteAsync(string kind)
	{
		return _sb.RpcVoidAsync("user_mapping_draft_delete_secure", new
		{
			p_token = Token,
			p_kind = kind
		});
	}

	private static MappingWorkDto ToDto(Row r)
	{
		string? id = r.Id ?? string.Empty;
		string? kind = r.Kind ?? string.Empty;
		string? ownerId = r.OwnerId ?? string.Empty;
		string? ownerName = r.OwnerName ?? string.Empty;
		string? name = r.Name ?? string.Empty;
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
		string[] sites = r.Sites;
		string[] sites2 = ((sites != null && sites.Length > 0) ? sites : null);
		Dictionary<string, string> sitePreviews = r.SitePreviews;
		return new MappingWorkDto(id, kind, ownerId, ownerName, name, previewUrl, status, downloadCount, createdAt, updatedAt, recipe2, sites2, (sitePreviews != null && sitePreviews.Count > 0) ? sitePreviews : null);
	}
}
