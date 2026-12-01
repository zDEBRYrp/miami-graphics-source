using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Repositories.Models;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Repositories.Supabase;

internal sealed class SupabaseInstallHistoryRepository : IInstallHistoryRepository
{
	private sealed class Row
	{
		public string? UserId { get; set; }

		public string? ReduxId { get; set; }

		public string? Name { get; set; }

		public string? Author { get; set; }

		public string? PreviewUrl { get; set; }

		public DateTime InstalledAt { get; set; }
	}

	private readonly SupabaseClient _sb;

	public SupabaseInstallHistoryRepository(SupabaseClient sb)
	{
		_sb = sb;
	}

	public async Task<IReadOnlyList<InstallHistoryEntry>> ListAsync(string userId, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(userId))
		{
			return Array.Empty<InstallHistoryEntry>();
		}
		List<Row> list = await _sb.SelectAsync<Row>("redux_installs", "select=*&user_id=eq." + Uri.EscapeDataString(userId) + "&order=installed_at.desc", ct);
		List<InstallHistoryEntry> list2 = new List<InstallHistoryEntry>(list.Count);
		foreach (Row item in list)
		{
			list2.Add(ToDomain(item));
		}
		return list2;
	}

	public async Task<InstallHistoryEntry> RecordAsync(string userId, string reduxId, string name, string author, string? previewUrl, CancellationToken ct = default(CancellationToken))
	{
		return ToDomain((await _sb.RpcSingleAsync<Row>("install_record", new
		{
			p_user_id = userId,
			p_redux_id = reduxId,
			p_name = (name ?? string.Empty),
			p_author = (author ?? string.Empty),
			p_preview_url = (previewUrl ?? string.Empty)
		}, ct)) ?? throw new SupabaseException(SupabaseErrorKind.Server, "install_record returned no row."));
	}

	private static InstallHistoryEntry ToDomain(Row r)
	{
		return new InstallHistoryEntry
		{
			UserId = (r.UserId ?? string.Empty),
			ReduxId = (r.ReduxId ?? string.Empty),
			Name = (r.Name ?? string.Empty),
			Author = (r.Author ?? string.Empty),
			PreviewUrl = r.PreviewUrl,
			InstalledAt = r.InstalledAt
		};
	}
}
