using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Repositories.Models;

namespace MiamiGraphics.Shell.Repositories;

public interface IBigMapReviewsRepository
{
	Task<IReadOnlyList<BigMapReview>> ListAsync(string mapId, CancellationToken ct = default(CancellationToken));

	Task<IReadOnlyDictionary<string, BigMapRatingAggregate>> AggregateAllAsync(CancellationToken ct = default(CancellationToken));

	Task<BigMapReview> SubmitAsync(string mapId, string userId, string username, string role, string? avatarUrl, int rating, string body, CancellationToken ct = default(CancellationToken));

	Task<bool> DeleteAsync(string reviewId, CancellationToken ct = default(CancellationToken));
}
