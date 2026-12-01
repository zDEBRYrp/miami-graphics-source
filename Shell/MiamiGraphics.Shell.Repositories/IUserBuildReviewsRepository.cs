using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Repositories.Models;

namespace MiamiGraphics.Shell.Repositories;

public interface IUserBuildReviewsRepository
{
	Task<IReadOnlyList<UserBuildReview>> ListAsync(string buildId, CancellationToken ct = default(CancellationToken));

	Task<UserBuildReview> SubmitAsync(string buildId, int rating, string body, CancellationToken ct = default(CancellationToken));

	Task<bool> DeleteAsync(string reviewId, CancellationToken ct = default(CancellationToken));
}
