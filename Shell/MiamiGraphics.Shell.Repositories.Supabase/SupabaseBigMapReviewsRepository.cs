using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Repositories.Models;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Repositories.Supabase;

internal sealed class SupabaseBigMapReviewsRepository : IBigMapReviewsRepository
{
	private sealed class AggRow
	{
		public string? MapId { get; set; }

		public int Rating { get; set; }
	}

	private sealed class Row
	{
		public string? Id { get; set; }

		public string? MapId { get; set; }

		public string? UserId { get; set; }

		public string? Username { get; set; }

		public string? Role { get; set; }

		public string? AvatarUrl { get; set; }

		public int Rating { get; set; }

		public string? Body { get; set; }

		public DateTime CreatedAt { get; set; }
	}

	private readonly SupabaseClient _sb;

	public SupabaseBigMapReviewsRepository(SupabaseClient sb)
	{
		_sb = sb;
	}

	public async Task<IReadOnlyList<BigMapReview>> ListAsync(string mapId, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(mapId))
		{
			return Array.Empty<BigMapReview>();
		}
		List<Row> list = await _sb.SelectAsync<Row>("big_map_reviews", "select=*&map_id=eq." + Uri.EscapeDataString(mapId) + "&order=created_at.desc", ct);
		List<BigMapReview> list2 = new List<BigMapReview>(list.Count);
		foreach (Row item in list)
		{
			list2.Add(ToDomain(item));
		}
		return list2;
	}

	public async Task<IReadOnlyDictionary<string, BigMapRatingAggregate>> AggregateAllAsync(CancellationToken ct = default(CancellationToken))
	{
		List<AggRow> list = await _sb.SelectAllPagedAsync<AggRow>("big_map_reviews", "select=map_id,rating", "id.asc", 1000, ct);
		Dictionary<string, long> dictionary = new Dictionary<string, long>(StringComparer.Ordinal);
		Dictionary<string, int> dictionary2 = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (AggRow item in list)
		{
			if (!string.IsNullOrEmpty(item.MapId))
			{
				dictionary.TryGetValue(item.MapId, out var value);
				dictionary2.TryGetValue(item.MapId, out var value2);
				dictionary[item.MapId] = value + item.Rating;
				dictionary2[item.MapId] = value2 + 1;
			}
		}
		Dictionary<string, BigMapRatingAggregate> dictionary3 = new Dictionary<string, BigMapRatingAggregate>(dictionary2.Count, StringComparer.Ordinal);
		foreach (var (key, num2) in dictionary2)
		{
			double avg = ((num2 == 0) ? 0.0 : Math.Round((double)dictionary[key] / (double)num2, 2));
			dictionary3[key] = new BigMapRatingAggregate(avg, num2);
		}
		return dictionary3;
	}

	public async Task<BigMapReview> SubmitAsync(string mapId, string userId, string username, string role, string? avatarUrl, int rating, string body, CancellationToken ct = default(CancellationToken))
	{
		return ToDomain((await _sb.RpcSingleAsync<Row>("big_map_review_submit_secure", new
		{
			p_token = SupabaseClient.UserSessionToken,
			p_map_id = mapId,
			p_rating = rating,
			p_body = body
		}, ct)) ?? throw new SupabaseException(SupabaseErrorKind.Server, "big_map_review_submit returned no row."));
	}

	public async Task<bool> DeleteAsync(string reviewId, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(reviewId))
		{
			return false;
		}
		await _sb.RpcVoidAsync("big_map_review_delete_secure", new
		{
			p_token = SupabaseClient.UserSessionToken,
			p_review_id = reviewId
		}, ct);
		return true;
	}

	private static BigMapReview ToDomain(Row r)
	{
		return new BigMapReview
		{
			Id = (r.Id ?? string.Empty),
			MapId = (r.MapId ?? string.Empty),
			UserId = (r.UserId ?? string.Empty),
			Username = (r.Username ?? string.Empty),
			Role = (r.Role ?? "User"),
			AvatarUrl = r.AvatarUrl,
			Rating = r.Rating,
			Body = (r.Body ?? string.Empty),
			CreatedAt = r.CreatedAt
		};
	}
}
