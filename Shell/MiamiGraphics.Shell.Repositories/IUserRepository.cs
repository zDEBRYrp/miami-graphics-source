using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Repositories.Models;

namespace MiamiGraphics.Shell.Repositories;

public interface IUserRepository
{
	Task<User?> AuthenticateAsync(string login, string password);

	Task RegisterRequestAsync(string email, string username, string password, CancellationToken ct = default(CancellationToken));

	Task<User> RegisterConfirmAsync(string email, string code, CancellationToken ct = default(CancellationToken));

	Task<User?> GetProfileAsync(string userId, CancellationToken ct = default(CancellationToken));

	Task RequestPasswordResetAsync(string email, CancellationToken ct = default(CancellationToken));

	Task ConsumePasswordResetAsync(string code, string newPassword, CancellationToken ct = default(CancellationToken));

	Task<User> UpdateProfileAsync(string userId, string username, string? avatarUrl, CancellationToken ct = default(CancellationToken));

	Task ChangePasswordRequestAsync(string userId, string oldPassword, string newPassword, CancellationToken ct = default(CancellationToken));

	Task ChangePasswordConfirmAsync(string userId, string code, CancellationToken ct = default(CancellationToken));

	Task ChangeEmailRequestAsync(string userId, string currentPassword, string newEmail, CancellationToken ct = default(CancellationToken));

	Task<User> ChangeEmailConfirmAsync(string userId, string code, CancellationToken ct = default(CancellationToken));

	Task<bool?> DiscordInviteSeenAsync(CancellationToken ct = default(CancellationToken));

	Task<bool> DiscordInviteMarkSeenAsync(CancellationToken ct = default(CancellationToken));

	Task<IReadOnlyList<User>> GetAllAsync();

	Task<User?> GetByIdAsync(string id);

	Task UpsertAsync(User user);

	Task DeleteAsync(string id);
}
