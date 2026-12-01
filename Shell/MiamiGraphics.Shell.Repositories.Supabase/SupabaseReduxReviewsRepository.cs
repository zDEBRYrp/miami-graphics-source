using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Repositories.Models;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Repositories.Supabase;

internal sealed class SupabaseReduxReviewsRepository : IReduxReviewsRepository
{
	private sealed class AggRow
	{
		public string? ReduxId { get; set; }

		public int Rating { get; set; }
	}

	private sealed class Row
	{
		public string? Id { get; set; }

		public string? ReduxId { get; set; }

		public string? UserId { get; set; }

		public string? Username { get; set; }

		public string? Role { get; set; }

		public string? AvatarUrl { get; set; }

		public int Rating { get; set; }

		public string? Body { get; set; }

		public DateTime CreatedAt { get; set; }
	}

	private readonly SupabaseClient _sb;

	public SupabaseReduxReviewsRepository(SupabaseClient sb)
	{
		_sb = sb;
	}

	public async Task<IReadOnlyList<ReduxReview>> ListAsync(string reduxId, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(reduxId))
		{
			return Array.Empty<ReduxReview>();
		}
		List<Row> list = await _sb.SelectAsync<Row>("redux_reviews", "select=*&redux_id=eq." + Uri.EscapeDataString(reduxId) + "&order=created_at.desc", ct);
		List<ReduxReview> list2 = new List<ReduxReview>(list.Count);
		foreach (Row item in list)
		{
			list2.Add(ToDomain(item));
		}
		return list2;
	}

	public async Task<IReadOnlyDictionary<string, ReduxRatingAggregate>> AggregateAllAsync(CancellationToken ct = default(CancellationToken))
	{
		List<AggRow> list = await _sb.SelectAllPagedAsync<AggRow>("redux_reviews", "select=redux_id,rating", "id.asc", 1000, ct);
		Dictionary<string, long> dictionary = new Dictionary<string, long>(StringComparer.Ordinal);
		Dictionary<string, int> dictionary2 = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (AggRow item in list)
		{
			if (!string.IsNullOrEmpty(item.ReduxId))
			{
				dictionary.TryGetValue(item.ReduxId, out var value);
				dictionary2.TryGetValue(item.ReduxId, out var value2);
				dictionary[item.ReduxId] = value + item.Rating;
				dictionary2[item.ReduxId] = value2 + 1;
			}
		}
		Dictionary<string, ReduxRatingAggregate> dictionary3 = new Dictionary<string, ReduxRatingAggregate>(dictionary2.Count, StringComparer.Ordinal);
		foreach (var (key, num2) in dictionary2)
		{
			double avg = ((num2 == 0) ? 0.0 : Math.Round((double)dictionary[key] / (double)num2, 2));
			dictionary3[key] = new ReduxRatingAggregate(avg, num2);
		}
		return dictionary3;
	}

	public async Task<ReduxReview> SubmitAsync(string reduxId, string userId, string username, string role, string? avatarUrl, int rating, string body, CancellationToken ct = default(CancellationToken))
	{
		return ToDomain((await _sb.RpcSingleAsync<Row>("redux_review_submit_secure", new
		{
			p_token = SupabaseClient.UserSessionToken,
			p_redux_id = reduxId,
			p_rating = rating,
			p_body = body
		}, ct)) ?? throw new SupabaseException(SupabaseErrorKind.Server, "redux_review_submit returned no row."));
	}

	public async Task<bool> DeleteAsync(string reviewId, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(reviewId))
		{
			return false;
		}
		await _sb.RpcVoidAsync("redux_review_delete_secure", new
		{
			p_token = SupabaseClient.UserSessionToken,
			p_review_id = reviewId
		}, ct);
		return true;
	}

	private static ReduxReview ToDomain(Row r)
	{
		return new ReduxReview
		{
			Id = (r.Id ?? string.Empty),
			ReduxId = (r.ReduxId ?? string.Empty),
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
