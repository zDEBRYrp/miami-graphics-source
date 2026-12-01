using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Repositories.Models;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Repositories.Supabase;

internal sealed class SupabaseHntCodesRepository : IHntCodesRepository
{
	private sealed class Row
	{
		public string? Code { get; set; }

		public JsonElement Payload { get; set; }

		public string? CreatedBy { get; set; }

		public DateTime CreatedAt { get; set; }

		public DateTime LastDownloadedAt { get; set; }

		public int DownloadsCount { get; set; }
	}

	private readonly SupabaseClient _sb;

	public SupabaseHntCodesRepository(SupabaseClient sb)
	{
		_sb = sb;
	}

	public async Task<HntCode> ExportAsync(string userId, JsonElement payload, CancellationToken ct = default(CancellationToken))
	{
		return ToDomain((await _sb.RpcSingleAsync<Row>("hnt_export", new
		{
			p_user_id = userId,
			p_payload = payload
		}, ct)) ?? throw new SupabaseException(SupabaseErrorKind.Server, "hnt_export returned no row."));
	}

	public async Task<HntCode> ImportAsync(string code, CancellationToken ct = default(CancellationToken))
	{
		return ToDomain((await _sb.RpcSingleAsync<Row>("hnt_import", new
		{
			p_code = code
		}, ct)) ?? throw new SupabaseException(SupabaseErrorKind.Server, "hnt_import returned no row."));
	}

	public async Task<HntCode> DeleteAsync(string code, string userId, CancellationToken ct = default(CancellationToken))
	{
		return ToDomain((await _sb.RpcSingleAsync<Row>("hnt_delete", new
		{
			p_code = code,
			p_user_id = userId
		}, ct)) ?? throw new SupabaseException(SupabaseErrorKind.Server, "hnt_delete returned no row."));
	}

	public async Task<IReadOnlyList<HntCode>> ListMyAsync(string userId, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(userId))
		{
			return Array.Empty<HntCode>();
		}
		List<Row> list = await _sb.RpcManyAsync<Row>("hnt_my_codes", new
		{
			p_user_id = userId
		}, ct);
		List<HntCode> list2 = new List<HntCode>(list.Count);
		foreach (Row item in list)
		{
			list2.Add(ToDomain(item));
		}
		return list2;
	}

	private static HntCode ToDomain(Row r)
	{
		return new HntCode
		{
			Code = (r.Code ?? string.Empty),
			Payload = r.Payload,
			CreatedBy = (r.CreatedBy ?? string.Empty),
			CreatedAt = r.CreatedAt,
			LastDownloadedAt = r.LastDownloadedAt,
			DownloadsCount = r.DownloadsCount
		};
	}
}
