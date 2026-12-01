using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Repositories.Models;

namespace MiamiGraphics.Shell.Repositories;

public interface IReduxReviewsRepository
{
	Task<IReadOnlyList<ReduxReview>> ListAsync(string reduxId, CancellationToken ct = default(CancellationToken));

	Task<IReadOnlyDictionary<string, ReduxRatingAggregate>> AggregateAllAsync(CancellationToken ct = default(CancellationToken));

	Task<ReduxReview> SubmitAsync(string reduxId, string userId, string username, string role, string? avatarUrl, int rating, string body, CancellationToken ct = default(CancellationToken));

	Task<bool> DeleteAsync(string reviewId, CancellationToken ct = default(CancellationToken));
}
