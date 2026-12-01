using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Admin;

public sealed class SupabaseUserBuildsRepository : IUserBuildsRepository
{
	private sealed class CounterRow
	{
		public long NewTotal { get; set; }
	}

	private sealed class Row
	{
		public string? Id { get; set; }

		public string HntCode { get; set; } = string.Empty;

		public string Name { get; set; } = string.Empty;

		public string? AuthorUserId { get; set; }

		public string? AuthorUsername { get; set; }

		public string ReduxId { get; set; } = string.Empty;

		public string GunpackId { get; set; } = string.Empty;

		public string? ReduxNameSnapshot { get; set; }

		public string? GunpackNameSnapshot { get; set; }

		public JsonElement GunSlots { get; set; }

		public JsonElement? Armor { get; set; }

		public JsonElement? Arena { get; set; }

		public JsonElement? Minimap { get; set; }

		public JsonElement? Reticle { get; set; }

		public JsonElement? Sounds { get; set; }

		public long DownloadCount { get; set; }

		[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
		public long ViewCount { get; set; }

		public DateTime CreatedAt { get; set; }

		public DateTime UpdatedAt { get; set; }

		public JsonElement Devices { get; set; }

		public decimal? Sensitivity { get; set; }

		public int? Dpi { get; set; }

		public string? Resolution { get; set; }

		public string? VideoUrl { get; set; }

		public string? SettingsXmlUrl { get; set; }

		public string? Description { get; set; }

		public int? Tier { get; set; }

		public string? CoverUrl { get; set; }

		public string Status { get; set; } = "approved";

		public bool SubmittedForReview { get; set; }

		public string? ReviewedBy { get; set; }

		public DateTime? ReviewedAt { get; set; }

		public string? RejectReason { get; set; }

		[JsonPropertyName("family")]
		public string? Family { get; set; }

		[JsonPropertyName("category_label")]
		public string? CategoryLabel { get; set; }

		[JsonPropertyName("fps_avg")]
		public int? FpsAvg { get; set; }

		[JsonPropertyName("monitor_hz")]
		public int? MonitorHz { get; set; }

		[JsonPropertyName("admin_notes")]
		public string? AdminNotes { get; set; }

		public string? Branch { get; set; }

		public string? CopiedFrom { get; set; }
	}

	private readonly SupabaseClient _sb;

	private const string BranchFilter = "branch=eq.public";

	private const string OtherBranchFilter = "branch=eq.testers";

	public SupabaseUserBuildsRepository(SupabaseClient sb)
	{
		_sb = sb;
	}

	public async Task<List<UserBuildItem>> ListAsync(UserBuildFilter? filter = null)
	{
		List<string> baseParts = new List<string> { "select=*", "status=eq.approved", "branch=eq.public", "order=created_at.desc" };
		if (!string.IsNullOrWhiteSpace(filter?.AuthorUserId))
		{
			baseParts.Add("author_user_id=eq." + Uri.EscapeDataString(filter.AuthorUserId));
		}
		List<Row> rows = new List<Row>();
		for (int page = 0; page < 100; page++)
		{
			List<string> values = new List<string>(baseParts)
			{
				$"limit={1000}",
				$"offset={page * 1000}"
			};
			List<Row> list = await _sb.SelectAsync<Row>("user_builds", string.Join("&", values));
			rows.AddRange(list);
			if (list.Count < 1000)
			{
				break;
			}
		}
		IEnumerable<Row> source = rows;
		if (!string.IsNullOrWhiteSpace(filter?.SearchText))
		{
			string t = filter.SearchText.Trim().ToLowerInvariant();
			source = source.Where((Row r) => r.Name.ToLowerInvariant().Contains(t) || (r.AuthorUsername ?? string.Empty).ToLowerInvariant().Contains(t) || r.HntCode.ToLowerInvariant().Contains(t));
		}
		return source.Select(ToItem).ToList();
	}

	public async Task<UserBuildItem?> GetByIdAsync(string id)
	{
		Row row = await _sb.SelectOneAsync<Row>("user_builds", "id=eq." + Uri.EscapeDataString(id) + "&select=*");
		return (row == null) ? null : ToItem(row);
	}

	public async Task<UserBuildItem?> GetByHntCodeAsync(string hntCode)
	{
		if (string.IsNullOrWhiteSpace(hntCode))
		{
			return null;
		}
		Row row = await _sb.SelectOneAsync<Row>("user_builds", "hnt_code=eq." + Uri.EscapeDataString(hntCode) + "&select=*");
		return (row == null) ? null : ToItem(row);
	}

	public async Task<UserBuildItem> AddAsync(UserBuildItem item)
	{
		Row row = ToRow(item);
		await _sb.UpsertAsync("user_builds", row);
		return (await GetByHntCodeAsync(item.HntCode)) ?? item;
	}

	public Task DeleteAsync(string id)
	{
		return _sb.DeleteAsync("user_builds", "id=eq." + Uri.EscapeDataString(id));
	}

	public async Task<long> IncrementDownloadsAsync(string id)
	{
		return (await _sb.RpcSingleAsync<CounterRow>("user_build_increment_downloads", new
		{
			p_id = id
		}))?.NewTotal ?? 0;
	}

	public async Task<long> IncrementViewsAsync(string id)
	{
		return (await _sb.RpcSingleAsync<CounterRow>("user_build_increment_views", new
		{
			p_id = id
		}))?.NewTotal ?? 0;
	}

	public async Task<UserBuildItem> SubmitAsync(UserBuildItem item)
	{
		item.Status = "pending";
		item.SubmittedForReview = true;
		item.ReviewedBy = null;
		item.ReviewedAt = null;
		item.RejectReason = null;
		Row row = ToRow(item);
		await _sb.UpsertAsync("user_builds", row);
		return (await GetByHntCodeAsync(item.HntCode)) ?? item;
	}

	public async Task<UserBuildItem> UpdateAsync(string id, IReadOnlyDictionary<string, object?> patch)
	{
		if (string.IsNullOrWhiteSpace(id))
		{
			throw new ArgumentException("id required", "id");
		}
		if (patch.Count == 0)
		{
			return (await GetByIdAsync(id)) ?? throw new InvalidOperationException("build not found");
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"name", "author_username", "redux_id", "gunpack_id", "redux_name_snapshot", "gunpack_name_snapshot", "gun_slots", "armor", "arena", "minimap",
			"devices", "sensitivity", "dpi", "resolution", "video_url", "settings_xml_url", "description", "tier", "cover_url", "family",
			"category_label", "fps_avg", "monitor_hz", "admin_notes", "reticle", "sounds"
		};
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		foreach (var (text2, value) in patch)
		{
			if (hashSet.Contains(text2))
			{
				dictionary[text2] = value;
			}
		}
		string[] array = new string[2] { "gun_slots", "devices" };
		foreach (string key in array)
		{
			if (dictionary.TryGetValue(key, out var value2) && IsJsonNullish(value2))
			{
				dictionary[key] = ParseEmptyObject();
			}
		}
		dictionary["updated_at"] = DateTime.UtcNow;
		await _sb.UpdateAsync("user_builds", "id=eq." + Uri.EscapeDataString(id), dictionary);
		return (await GetByIdAsync(id)) ?? throw new InvalidOperationException("build not found after update");
	}

	public async Task<List<UserBuildItem>> ListPendingAsync()
	{
		return (await _sb.SelectAsync<Row>("user_builds", "select=*&status=eq.pending&submitted_for_review=eq.true&order=created_at.desc")).Select(ToItem).ToList();
	}

	public async Task<List<UserBuildItem>> ListMyPendingAsync(string authorUserId)
	{
		if (string.IsNullOrWhiteSpace(authorUserId))
		{
			return new List<UserBuildItem>();
		}
		return (await _sb.SelectAsync<Row>("user_builds", "select=*&author_user_id=eq." + Uri.EscapeDataString(authorUserId) + "&branch=eq.public&status=in.(pending,rejected)&order=created_at.desc")).Select(ToItem).ToList();
	}

	public async Task<UserBuildItem> ApproveAsync(string id, string reviewerUserId, int? tier)
	{
		try
		{
			Row row = await _sb.RpcSingleAsync<Row>("user_build_approve", new
			{
				p_id = id,
				p_reviewer = reviewerUserId,
				p_tier = tier
			});
			if (row != null)
			{
				return ToItem(row);
			}
		}
		catch (Exception ex) when (IsAuthOrMissing(ex))
		{
		}
		object patch = (tier.HasValue ? ((object)new
		{
			status = "approved",
			reviewed_by = reviewerUserId,
			reviewed_at = DateTime.UtcNow,
			reject_reason = (string)null,
			tier = tier.Value,
			updated_at = DateTime.UtcNow
		}) : ((object)new
		{
			status = "approved",
			reviewed_by = reviewerUserId,
			reviewed_at = DateTime.UtcNow,
			reject_reason = (string)null,
			updated_at = DateTime.UtcNow
		}));
		await _sb.UpdateAsync("user_builds", "id=eq." + Uri.EscapeDataString(id) + "&status=eq.pending", patch);
		return ToItem((await _sb.SelectOneAsync<Row>("user_builds", "select=*&id=eq." + Uri.EscapeDataString(id) + "&limit=1")) ?? throw new InvalidOperationException("approve fallback failed (row not found after update)"));
	}

	public async Task<UserBuildItem> RejectAsync(string id, string reviewerUserId, string reason)
	{
		try
		{
			Row row = await _sb.RpcSingleAsync<Row>("user_build_reject", new
			{
				p_id = id,
				p_reviewer = reviewerUserId,
				p_reason = reason
			});
			if (row != null)
			{
				return ToItem(row);
			}
		}
		catch (Exception ex) when (IsAuthOrMissing(ex))
		{
		}
		var patch = new
		{
			status = "rejected",
			reviewed_by = reviewerUserId,
			reviewed_at = DateTime.UtcNow,
			reject_reason = reason,
			updated_at = DateTime.UtcNow
		};
		await _sb.UpdateAsync("user_builds", "id=eq." + Uri.EscapeDataString(id) + "&status=eq.pending", patch);
		return ToItem((await _sb.SelectOneAsync<Row>("user_builds", "select=*&id=eq." + Uri.EscapeDataString(id) + "&limit=1")) ?? throw new InvalidOperationException("reject fallback failed (row not found after update)"));
	}

	private static bool IsAuthOrMissing(Exception ex)
	{
		if (ex is SupabaseException ex2)
		{
			if (ex2.Kind != SupabaseErrorKind.Unauthorized)
			{
				return ex2.Kind == SupabaseErrorKind.NotProvisioned;
			}
			return true;
		}
		return false;
	}

	public async Task<int> CopyFromOtherBranchAsync(string authorUserId)
	{
		if (string.IsNullOrWhiteSpace(authorUserId))
		{
			return 0;
		}
		string uid = Uri.EscapeDataString(authorUserId);
		List<Row> theirs = await _sb.SelectAsync<Row>("user_builds", $"select=*&author_user_id=eq.{uid}&{"branch=eq.testers"}&order=created_at.asc&limit=500");
		if (theirs.Count == 0)
		{
			return 0;
		}
		HashSet<string> already = new HashSet<string>(from r in await _sb.SelectAsync<Row>("user_builds", $"select=id,copied_from&author_user_id=eq.{uid}&{"branch=eq.public"}&limit=1000")
			select r.CopiedFrom ?? "" into x
			where x.Length > 0
			select x, StringComparer.OrdinalIgnoreCase);
		int copied = 0;
		foreach (Row item in theirs)
		{
			if (!string.IsNullOrEmpty(item.Id) && !already.Contains(item.Id))
			{
				UserBuildItem userBuildItem = ToItem(item);
				userBuildItem.Id = string.Empty;
				userBuildItem.HntCode = NewHntCode();
				userBuildItem.Branch = "public";
				userBuildItem.CopiedFrom = item.Id;
				userBuildItem.DownloadCount = 0L;
				userBuildItem.ViewCount = 0L;
				userBuildItem.CreatedAt = DateTime.UtcNow;
				userBuildItem.Status = "pending";
				userBuildItem.SubmittedForReview = item.Status == "approved" || item.SubmittedForReview;
				userBuildItem.Tier = null;
				userBuildItem.ReviewedBy = null;
				userBuildItem.ReviewedAt = null;
				userBuildItem.RejectReason = null;
				userBuildItem.AdminNotes = null;
				await _sb.UpsertAsync("user_builds", ToRow(userBuildItem));
				copied++;
			}
		}
		return copied;
	}

	private static string NewHntCode()
	{
		char[] array = new char[8];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"[RandomNumberGenerator.GetInt32("ABCDEFGHJKLMNPQRSTUVWXYZ23456789".Length)];
		}
		return "HNT-" + new string(array);
	}

	public async Task<UserBuildItem> ResubmitAsync(string id)
	{
		return ToItem((await _sb.RpcSingleAsync<Row>("user_build_resubmit", new
		{
			p_id = id
		})) ?? throw new InvalidOperationException("resubmit failed (row not rejected or not found)"));
	}

	private static UserBuildItem ToItem(Row r)
	{
		return new UserBuildItem
		{
			Id = (r.Id ?? string.Empty),
			HntCode = r.HntCode,
			Name = r.Name,
			AuthorUserId = r.AuthorUserId,
			AuthorUsername = (r.AuthorUsername ?? string.Empty),
			ReduxId = r.ReduxId,
			GunpackId = r.GunpackId,
			ReduxNameSnapshot = (r.ReduxNameSnapshot ?? string.Empty),
			GunpackNameSnapshot = (r.GunpackNameSnapshot ?? string.Empty),
			GunSlotsJson = (JsonElementToString(r.GunSlots) ?? "{}"),
			ArmorJson = JsonElementToString(r.Armor),
			ArenaJson = JsonElementToString(r.Arena),
			MinimapJson = JsonElementToString(r.Minimap),
			ReticleJson = JsonElementToString(r.Reticle),
			SoundsJson = JsonElementToString(r.Sounds),
			DownloadCount = r.DownloadCount,
			ViewCount = r.ViewCount,
			CreatedAt = r.CreatedAt,
			UpdatedAt = r.UpdatedAt,
			DevicesJson = JsonElementToString(r.Devices),
			Sensitivity = r.Sensitivity,
			Dpi = r.Dpi,
			Resolution = r.Resolution,
			VideoUrl = r.VideoUrl,
			SettingsXmlUrl = r.SettingsXmlUrl,
			Description = (r.Description ?? string.Empty),
			Tier = r.Tier,
			CoverUrl = r.CoverUrl,
			Status = (string.IsNullOrEmpty(r.Status) ? "approved" : r.Status),
			SubmittedForReview = r.SubmittedForReview,
			ReviewedBy = r.ReviewedBy,
			ReviewedAt = r.ReviewedAt,
			RejectReason = r.RejectReason,
			Family = r.Family,
			CategoryLabel = r.CategoryLabel,
			FpsAvg = r.FpsAvg,
			MonitorHz = r.MonitorHz,
			AdminNotes = r.AdminNotes,
			Branch = r.Branch,
			CopiedFrom = r.CopiedFrom
		};
	}

	private static Row ToRow(UserBuildItem i)
	{
		return new Row
		{
			Id = (string.IsNullOrEmpty(i.Id) ? null : i.Id),
			HntCode = i.HntCode,
			Name = i.Name,
			AuthorUserId = (string.IsNullOrEmpty(i.AuthorUserId) ? null : i.AuthorUserId),
			AuthorUsername = i.AuthorUsername,
			ReduxId = i.ReduxId,
			GunpackId = i.GunpackId,
			ReduxNameSnapshot = i.ReduxNameSnapshot,
			GunpackNameSnapshot = i.GunpackNameSnapshot,
			GunSlots = (StringToJsonElement(i.GunSlotsJson) ?? ParseEmptyObject()),
			Armor = StringToJsonElement(i.ArmorJson),
			Arena = StringToJsonElement(i.ArenaJson),
			Minimap = StringToJsonElement(i.MinimapJson),
			Reticle = StringToJsonElement(i.ReticleJson),
			Sounds = StringToJsonElement(i.SoundsJson),
			DownloadCount = i.DownloadCount,
			CreatedAt = ((i.CreatedAt == default(DateTime)) ? DateTime.UtcNow : i.CreatedAt),
			UpdatedAt = DateTime.UtcNow,
			Devices = (StringToJsonElement(i.DevicesJson) ?? ParseEmptyObject()),
			Sensitivity = i.Sensitivity,
			Dpi = i.Dpi,
			Resolution = (string.IsNullOrEmpty(i.Resolution) ? null : i.Resolution),
			VideoUrl = (string.IsNullOrEmpty(i.VideoUrl) ? null : i.VideoUrl),
			SettingsXmlUrl = (string.IsNullOrEmpty(i.SettingsXmlUrl) ? null : i.SettingsXmlUrl),
			Description = (i.Description ?? string.Empty),
			Tier = i.Tier,
			CoverUrl = (string.IsNullOrEmpty(i.CoverUrl) ? null : i.CoverUrl),
			Status = (string.IsNullOrEmpty(i.Status) ? "approved" : i.Status),
			SubmittedForReview = i.SubmittedForReview,
			ReviewedBy = (string.IsNullOrEmpty(i.ReviewedBy) ? null : i.ReviewedBy),
			ReviewedAt = i.ReviewedAt,
			RejectReason = (string.IsNullOrEmpty(i.RejectReason) ? null : i.RejectReason),
			Family = (string.IsNullOrEmpty(i.Family) ? null : i.Family),
			CategoryLabel = (string.IsNullOrEmpty(i.CategoryLabel) ? null : i.CategoryLabel),
			FpsAvg = i.FpsAvg,
			MonitorHz = i.MonitorHz,
			AdminNotes = (string.IsNullOrEmpty(i.AdminNotes) ? null : i.AdminNotes),
			Branch = (string.IsNullOrEmpty(i.Branch) ? "public" : i.Branch),
			CopiedFrom = (string.IsNullOrEmpty(i.CopiedFrom) ? null : i.CopiedFrom)
		};
	}

	private static string? JsonElementToString(JsonElement? je)
	{
		if (!je.HasValue)
		{
			return null;
		}
		if (je.Value.ValueKind == JsonValueKind.Null || je.Value.ValueKind == JsonValueKind.Undefined)
		{
			return null;
		}
		return je.Value.GetRawText();
	}

	private static JsonElement? StringToJsonElement(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return null;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			return jsonDocument.RootElement.Clone();
		}
		catch
		{
			return null;
		}
	}

	private static JsonElement ParseEmptyObject()
	{
		using JsonDocument jsonDocument = JsonDocument.Parse("{}");
		return jsonDocument.RootElement.Clone();
	}

	private static bool IsJsonNullish(object? v)
	{
		if (v == null)
		{
			return true;
		}
		if (v is JsonElement { ValueKind: var valueKind })
		{
			if (valueKind == JsonValueKind.Undefined || valueKind == JsonValueKind.Null)
			{
				return true;
			}
			return false;
		}
		return false;
	}
}
