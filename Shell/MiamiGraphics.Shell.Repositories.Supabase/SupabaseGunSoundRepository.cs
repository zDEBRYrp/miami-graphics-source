using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Repositories.Supabase;

internal sealed class SupabaseGunSoundRepository : IGunSoundRepository
{
	private sealed class GunRow
	{
		public string? WeaponKey { get; set; }

		public string? DisplayName { get; set; }

		public string? Category { get; set; }

		public string? PreviewUrl { get; set; }

		public int SortOrder { get; set; }

		public bool Enabled { get; set; }

		public DateTime UpdatedAt { get; set; }
	}

	private sealed class VariantRow
	{
		public string? Id { get; set; }

		public string? WeaponKey { get; set; }

		public string? Mode { get; set; }

		public string? Name { get; set; }

		public string? Source { get; set; }

		public string? SourceLibraryId { get; set; }

		public string? OwnerId { get; set; }

		public string? OwnerName { get; set; }

		[JsonPropertyName("wave_sha256")]
		public string? WaveSha256 { get; set; }

		public string? WaveUrl { get; set; }

		public int SampleRate { get; set; }

		public int DurationMs { get; set; }

		public int SizeBytes { get; set; }

		public string? Status { get; set; }

		public int ReportCount { get; set; }

		public DateTime CreatedAt { get; set; }
	}

	private sealed class PackRow
	{
		public string? Id { get; set; }

		public string? OwnerId { get; set; }

		public string? OwnerName { get; set; }

		public string? Name { get; set; }

		public string? Description { get; set; }

		public JsonElement? Items { get; set; }

		public string? Status { get; set; }

		public bool HasUserAudio { get; set; }

		public long DownloadCount { get; set; }

		public int LikeCount { get; set; }

		public int ReportCount { get; set; }

		public DateTime CreatedAt { get; set; }

		public DateTime UpdatedAt { get; set; }

		public DateTime? PublishedAt { get; set; }
	}

	private readonly SupabaseClient _sb;

	private static string? Token => SupabaseClient.UserSessionToken;

	public SupabaseGunSoundRepository(SupabaseClient sb)
	{
		_sb = sb;
	}

	public async Task<IReadOnlyList<GunSoundGunRecord>> ListGunsAsync(CancellationToken ct = default(CancellationToken))
	{
		return (await _sb.SelectAsync<GunRow>("gun_sound_guns", "select=*&enabled=is.true&order=sort_order.asc,weapon_key.asc", ct)).Select(ToGun).ToList();
	}

	public async Task<IReadOnlyList<GunSoundVariantRecord>> ListVariantsAsync(CancellationToken ct = default(CancellationToken))
	{
		return (await _sb.SelectAllPagedAsync<VariantRow>("gun_sound_variants", "select=*&status=eq.published", "created_at.desc,id.asc", 1000, ct)).Select(ToVariant).ToList();
	}

	public async Task<IReadOnlyList<GunSoundPackRecord>> ListPublishedPacksAsync(CancellationToken ct = default(CancellationToken))
	{
		return (await _sb.SelectAllPagedAsync<PackRow>("gun_sound_packs", "select=*&status=eq.published", "published_at.desc.nullslast,id.asc", 1000, ct)).Select(ToPack).ToList();
	}

	public async Task<GunSoundVariantRecord> UploadWaveAsync(byte[] wav, string weaponKey, string mode, string name, CancellationToken ct = default(CancellationToken))
	{
		return ToVariant(JsonSerializer.Deserialize<VariantRow>(await _sb.UploadGunSoundWaveAsync(wav, weaponKey, mode, name, ct), SupabaseClient.Json) ?? throw new SupabaseException(SupabaseErrorKind.Server, "gunsound upload returned no row."));
	}

	public async Task<IReadOnlyList<GunSoundVariantRecord>> MyVariantsAsync(CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrEmpty(Token))
		{
			return Array.Empty<GunSoundVariantRecord>();
		}
		return (await _sb.RpcManyAsync<VariantRow>("gun_sound_variants_mine_secure", new
		{
			p_token = Token
		}, ct)).Select(ToVariant).ToList();
	}

	public async Task<bool> DeleteVariantAsync(string id, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(id))
		{
			return false;
		}
		return AsBool(await _sb.RpcJsonAsync("gun_sound_variant_delete_secure", new
		{
			p_token = Token,
			p_id = id
		}, ct));
	}

	public async Task<IReadOnlyList<GunSoundPackRecord>> MyPacksAsync(CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrEmpty(Token))
		{
			return Array.Empty<GunSoundPackRecord>();
		}
		return (await _sb.RpcManyAsync<PackRow>("gun_sound_packs_mine_secure", new
		{
			p_token = Token
		}, ct)).Select(ToPack).ToList();
	}

	public async Task<GunSoundPackRecord> SavePackAsync(string? id, string name, string description, IReadOnlyDictionary<string, GunSoundPackItem> items, CancellationToken ct = default(CancellationToken))
	{
		Dictionary<string, Dictionary<string, string>> dictionary = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
		foreach (var (key, gunSoundPackItem2) in items)
		{
			if (gunSoundPackItem2.Normal != null || gunSoundPackItem2.Suppressed != null)
			{
				dictionary[key] = new Dictionary<string, string>
				{
					["normal"] = gunSoundPackItem2.Normal,
					["suppressed"] = gunSoundPackItem2.Suppressed
				};
			}
		}
		PackRow packRow = await _sb.RpcSingleAsync<PackRow>("gun_sound_pack_save_secure", new
		{
			p_token = Token,
			p_id = (string.IsNullOrWhiteSpace(id) ? null : id),
			p_name = name,
			p_description = (description ?? string.Empty),
			p_items = dictionary
		}, ct);
		if (packRow != null)
		{
			return ToPack(packRow);
		}
		throw new SupabaseException(SupabaseErrorKind.Server, "gun_sound_pack_save_secure returned no row.");
	}

	public async Task<GunSoundPackRecord> PublishPackAsync(string id, CancellationToken ct = default(CancellationToken))
	{
		PackRow packRow = await _sb.RpcSingleAsync<PackRow>("gun_sound_pack_publish_secure", new
		{
			p_token = Token,
			p_id = id
		}, ct);
		if (packRow != null)
		{
			return ToPack(packRow);
		}
		throw new SupabaseException(SupabaseErrorKind.Server, "gun_sound_pack_publish_secure returned no row.");
	}

	public async Task<GunSoundPackRecord> UnpublishPackAsync(string id, CancellationToken ct = default(CancellationToken))
	{
		PackRow packRow = await _sb.RpcSingleAsync<PackRow>("gun_sound_pack_unpublish_secure", new
		{
			p_token = Token,
			p_id = id
		}, ct);
		if (packRow != null)
		{
			return ToPack(packRow);
		}
		throw new SupabaseException(SupabaseErrorKind.Server, "gun_sound_pack_unpublish_secure returned no row.");
	}

	public async Task<bool> DeletePackAsync(string id, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(id))
		{
			return false;
		}
		return AsBool(await _sb.RpcJsonAsync("gun_sound_pack_delete_secure", new
		{
			p_token = Token,
			p_id = id
		}, ct));
	}

	public async Task<int> LikePackAsync(string id, bool like, CancellationToken ct = default(CancellationToken))
	{
		return (int)AsLong(await _sb.RpcJsonAsync("gun_sound_pack_like_secure", new
		{
			p_token = Token,
			p_id = id,
			p_like = like
		}, ct));
	}

	public async Task<IReadOnlyList<string>> LikedPackIdsAsync(CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrEmpty(Token))
		{
			return Array.Empty<string>();
		}
		JsonNode jsonNode = await _sb.RpcJsonAsync("gun_sound_pack_liked_secure", new
		{
			p_token = Token
		}, ct);
		List<string> list = new List<string>();
		if (!(jsonNode is JsonArray jsonArray))
		{
			return list;
		}
		foreach (JsonNode item in jsonArray)
		{
			string text;
			if (!(item is JsonValue jsonValue))
			{
				if (!(item is JsonObject source))
				{
					goto IL_0119;
				}
				text = source.FirstOrDefault().Value?.GetValue<string>();
			}
			else
			{
				if (!jsonValue.TryGetValue<string>(out string value))
				{
					goto IL_0119;
				}
				text = value;
			}
			goto IL_011c;
			IL_0119:
			text = null;
			goto IL_011c;
			IL_011c:
			string text2 = text;
			if (!string.IsNullOrEmpty(text2))
			{
				list.Add(text2);
			}
		}
		return list;
	}

	public async Task<bool> ReportPackAsync(string id, string reason, CancellationToken ct = default(CancellationToken))
	{
		return AsBool(await _sb.RpcJsonAsync("gun_sound_pack_report_secure", new
		{
			p_token = Token,
			p_id = id,
			p_reason = (reason ?? string.Empty)
		}, ct));
	}

	public Task IncrementDownloadsAsync(string id, CancellationToken ct = default(CancellationToken))
	{
		return _sb.RpcVoidAsync("gun_sound_pack_increment_downloads", new
		{
			p_id = id
		}, ct);
	}

	public async Task<GunSoundGunRecord?> AdminGunUpsertAsync(string weaponKey, string displayName, string category, string? previewUrl, int sortOrder, bool enabled, CancellationToken ct = default(CancellationToken))
	{
		GunRow gunRow = await _sb.RpcSingleAsync<GunRow>("gun_sound_admin_gun_upsert", new
		{
			p_token = Token,
			p_weapon_key = weaponKey,
			p_display_name = displayName,
			p_category = category,
			p_preview_url = previewUrl,
			p_sort_order = sortOrder,
			p_enabled = enabled
		}, ct);
		return (gunRow == null) ? null : ToGun(gunRow);
	}

	public async Task<GunSoundVariantRecord> AdminVariantInsertAsync(string? weaponKey, string mode, string name, string source, string? sourceLibraryId, string waveSha256, string waveUrl, int sampleRate, int durationMs, int sizeBytes, CancellationToken ct = default(CancellationToken))
	{
		VariantRow variantRow = await _sb.RpcSingleAsync<VariantRow>("gun_sound_admin_variant_insert", new
		{
			p_token = Token,
			p_weapon_key = weaponKey,
			p_mode = mode,
			p_name = name,
			p_source = source,
			p_source_library_id = sourceLibraryId,
			p_wave_sha256 = waveSha256,
			p_wave_url = waveUrl,
			p_sample_rate = sampleRate,
			p_duration_ms = durationMs,
			p_size_bytes = sizeBytes
		}, ct);
		if (variantRow != null)
		{
			return ToVariant(variantRow);
		}
		throw new SupabaseException(SupabaseErrorKind.Server, "gun_sound_admin_variant_insert returned no row.");
	}

	public async Task<bool> AdminVariantSetStatusAsync(string id, string status, CancellationToken ct = default(CancellationToken))
	{
		return AsBool(await _sb.RpcJsonAsync("gun_sound_admin_variant_set_status", new
		{
			p_token = Token,
			p_id = id,
			p_status = status
		}, ct));
	}

	public async Task<bool> AdminPackSetStatusAsync(string id, string status, CancellationToken ct = default(CancellationToken))
	{
		return AsBool(await _sb.RpcJsonAsync("gun_sound_admin_pack_set_status", new
		{
			p_token = Token,
			p_id = id,
			p_status = status
		}, ct));
	}

	public async Task<IReadOnlyList<GunSoundPackRecord>> AdminPacksListAsync(string status, CancellationToken ct = default(CancellationToken))
	{
		return (await _sb.RpcManyAsync<PackRow>("gun_sound_admin_packs_list", new
		{
			p_token = Token,
			p_status = status
		}, ct)).Select(ToPack).ToList();
	}

	private static bool AsBool(JsonNode? node)
	{
		bool value;
		if (!(node is JsonValue jsonValue))
		{
			if (node is JsonArray { Count: >0 } jsonArray)
			{
				return AsBool(jsonArray[0]);
			}
		}
		else if (jsonValue.TryGetValue<bool>(out value))
		{
			return value;
		}
		return false;
	}

	private static long AsLong(JsonNode? node)
	{
		if (!(node is JsonValue jsonValue))
		{
			if (node is JsonArray { Count: >0 } jsonArray)
			{
				return AsLong(jsonArray[0]);
			}
		}
		else
		{
			if (jsonValue.TryGetValue<long>(out var value))
			{
				return value;
			}
			if (jsonValue.TryGetValue<int>(out var value2))
			{
				return value2;
			}
		}
		return 0L;
	}

	private static GunSoundGunRecord ToGun(GunRow r)
	{
		return new GunSoundGunRecord(r.WeaponKey ?? string.Empty, r.DisplayName ?? r.WeaponKey ?? string.Empty, r.Category ?? "other", string.IsNullOrWhiteSpace(r.PreviewUrl) ? null : r.PreviewUrl, r.SortOrder, r.Enabled, r.UpdatedAt);
	}

	private static GunSoundVariantRecord ToVariant(VariantRow r)
	{
		return new GunSoundVariantRecord(r.Id ?? string.Empty, r.WeaponKey, r.Mode ?? "normal", r.Name ?? string.Empty, r.Source ?? "user", r.SourceLibraryId, r.OwnerId, r.OwnerName ?? string.Empty, r.WaveSha256 ?? string.Empty, r.WaveUrl ?? string.Empty, r.SampleRate, r.DurationMs, r.SizeBytes, r.Status ?? "published", r.ReportCount, r.CreatedAt);
	}

	private static GunSoundPackRecord ToPack(PackRow r)
	{
		return new GunSoundPackRecord(r.Id ?? string.Empty, r.OwnerId ?? string.Empty, r.OwnerName ?? string.Empty, r.Name ?? string.Empty, r.Description ?? string.Empty, ParseItems(r.Items), r.Status ?? "saved", r.HasUserAudio, r.DownloadCount, r.LikeCount, r.ReportCount, r.CreatedAt, r.UpdatedAt, r.PublishedAt);
	}

	private static IReadOnlyDictionary<string, GunSoundPackItem> ParseItems(JsonElement? items)
	{
		Dictionary<string, GunSoundPackItem> dictionary = new Dictionary<string, GunSoundPackItem>(StringComparer.Ordinal);
		if (items.HasValue)
		{
			JsonElement valueOrDefault = items.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Object)
			{
				{
					foreach (JsonProperty item in valueOrDefault.EnumerateObject())
					{
						JsonProperty gun = item;
						if (gun.Value.ValueKind == JsonValueKind.Object)
						{
							GunSoundPackItem gunSoundPackItem = new GunSoundPackItem(Mode("normal"), Mode("suppressed"));
							if (gunSoundPackItem.Normal != null || gunSoundPackItem.Suppressed != null)
							{
								dictionary[gun.Name] = gunSoundPackItem;
							}
						}
						string? Mode(string name)
						{
							if (!gun.Value.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
							{
								return null;
							}
							return value.GetString();
						}
					}
					return dictionary;
				}
			}
		}
		return dictionary;
	}
}
