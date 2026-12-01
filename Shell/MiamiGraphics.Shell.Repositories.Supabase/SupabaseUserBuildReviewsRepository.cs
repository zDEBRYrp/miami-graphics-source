using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Repositories.Models;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Repositories.Supabase;

internal sealed class SupabaseUserBuildReviewsRepository : IUserBuildReviewsRepository
{
	private sealed class Row
	{
		public string? Id { get; set; }

		public string? UserBuildId { get; set; }

		public string? UserId { get; set; }

		public string? Username { get; set; }

		public string? Role { get; set; }

		public string? AvatarUrl { get; set; }

		public int Rating { get; set; }

		public string? Body { get; set; }

		public DateTime CreatedAt { get; set; }
	}

	private readonly SupabaseClient _sb;

	public SupabaseUserBuildReviewsRepository(SupabaseClient sb)
	{
		_sb = sb;
	}

	public async Task<IReadOnlyList<UserBuildReview>> ListAsync(string buildId, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(buildId))
		{
			return Array.Empty<UserBuildReview>();
		}
		List<Row> list = await _sb.SelectAsync<Row>("user_build_reviews", "select=*&user_build_id=eq." + Uri.EscapeDataString(buildId) + "&order=created_at.desc", ct);
		List<UserBuildReview> list2 = new List<UserBuildReview>(list.Count);
		foreach (Row item in list)
		{
			list2.Add(ToDomain(item));
		}
		return list2;
	}

	public async Task<UserBuildReview> SubmitAsync(string buildId, int rating, string body, CancellationToken ct = default(CancellationToken))
	{
		return ToDomain((await _sb.RpcSingleAsync<Row>("user_build_review_submit_secure", new
		{
			p_token = SupabaseClient.UserSessionToken,
			p_build_id = buildId,
			p_rating = rating,
			p_body = body
		}, ct)) ?? throw new SupabaseException(SupabaseErrorKind.Server, "user_build_review_submit returned no row."));
	}

	public async Task<bool> DeleteAsync(string reviewId, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(reviewId))
		{
			return false;
		}
		await _sb.RpcVoidAsync("user_build_review_delete_secure", new
		{
			p_token = SupabaseClient.UserSessionToken,
			p_review_id = reviewId
		}, ct);
		return true;
	}

	private static UserBuildReview ToDomain(Row r)
	{
		return new UserBuildReview
		{
			Id = (r.Id ?? string.Empty),
			UserBuildId = (r.UserBuildId ?? string.Empty),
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
