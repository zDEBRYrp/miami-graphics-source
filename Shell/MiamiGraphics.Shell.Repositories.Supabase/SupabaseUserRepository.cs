using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Shell.Repositories.Models;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Repositories.Supabase;

internal sealed class SupabaseUserRepository : IUserRepository
{
	private sealed class ReferralAttachRow
	{
		[JsonPropertyName("ok")]
		public bool Ok { get; init; }

		[JsonPropertyName("error")]
		public string? Error { get; init; }
	}

	private sealed class AuthRow
	{
		public string Id { get; set; } = string.Empty;

		public string Username { get; set; } = string.Empty;

		public string Email { get; set; } = string.Empty;

		public string Role { get; set; } = string.Empty;

		public DateTime CreatedAt { get; set; }

		public string? SessionToken { get; set; }

		public bool TesterAccess { get; set; }
	}

	private sealed class ProfileRow
	{
		public string Id { get; set; } = string.Empty;

		public string Username { get; set; } = string.Empty;

		public string? Email { get; set; }

		public string Role { get; set; } = "User";

		public string? AvatarUrl { get; set; }

		public DateTime CreatedAt { get; set; }
	}

	private sealed class UpdateRow
	{
		public string Id { get; set; } = string.Empty;

		public string Username { get; set; } = string.Empty;

		public string? Email { get; set; }

		public string Role { get; set; } = "User";

		public string? AvatarUrl { get; set; }

		public DateTime CreatedAt { get; set; }
	}

	private readonly SupabaseClient _sb;

	public SupabaseUserRepository(SupabaseClient sb)
	{
		_sb = sb;
	}

	public async Task<User?> AuthenticateAsync(string login, string password)
	{
		if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(password))
		{
			return null;
		}
		string hash = HashPassword(password);
		AuthRow authRow;
		try
		{
			authRow = await _sb.RpcSingleAsync<AuthRow>("authenticate_user", new
			{
				p_login = login,
				p_password_hash = hash
			});
		}
		catch (SupabaseException)
		{
			throw;
		}
		if (authRow == null)
		{
			return null;
		}
		SupabaseClient.UserSessionToken = authRow.SessionToken;
		return new User
		{
			Id = authRow.Id,
			Username = authRow.Username,
			Email = authRow.Email,
			PasswordHash = hash,
			Role = authRow.Role,
			CreatedAt = authRow.CreatedAt,
			TesterAccess = authRow.TesterAccess
		};
	}

	public async Task RegisterRequestAsync(string email, string username, string password, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(email))
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "Email is required.");
		}
		if (string.IsNullOrWhiteSpace(username))
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "Username is required.");
		}
		if (string.IsNullOrEmpty(password) || password.Length < 8)
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "Password must be at least 8 characters.");
		}
		string p_password_hash = HashPassword(password);
		try
		{
			await _sb.RpcVoidAsync("register_request", new
			{
				p_email = email,
				p_username = username,
				p_password_hash = p_password_hash
			}, ct);
		}
		catch (SupabaseException)
		{
			throw;
		}
	}

	public async Task<User> RegisterConfirmAsync(string email, string code, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(email))
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "Email is required.");
		}
		if (string.IsNullOrWhiteSpace(code))
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "code_required");
		}
		AuthRow authRow;
		try
		{
			authRow = await _sb.RpcSingleAsync<AuthRow>("register_confirm", new
			{
				p_email = email,
				p_code = code
			}, ct);
		}
		catch (SupabaseException)
		{
			throw;
		}
		if (authRow == null)
		{
			throw new SupabaseException(SupabaseErrorKind.Server, "register_confirm returned no row.");
		}
		SupabaseClient.UserSessionToken = authRow.SessionToken;
		return new User
		{
			Id = authRow.Id,
			Username = authRow.Username,
			Email = authRow.Email,
			PasswordHash = string.Empty,
			Role = authRow.Role,
			CreatedAt = authRow.CreatedAt,
			TesterAccess = authRow.TesterAccess
		};
	}

	private static string HashPassword(string password)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password))).ToLowerInvariant();
	}

	public static string ReadInstallerPromo()
	{
		try
		{
			string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MiamiGraphics", "referral.json");
			if (!File.Exists(path))
			{
				return string.Empty;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(path));
			if (!jsonDocument.RootElement.TryGetProperty("promo", out var value))
			{
				return string.Empty;
			}
			string text = (value.GetString() ?? string.Empty).Trim().ToUpperInvariant();
			return Regex.IsMatch(text, "^[A-Z0-9]{2,16}$") ? text : string.Empty;
		}
		catch
		{
			return string.Empty;
		}
	}

	public async Task<bool> AttachReferralAsync(string promo, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(promo))
		{
			return false;
		}
		try
		{
			string userSessionToken = SupabaseClient.UserSessionToken;
			if (string.IsNullOrEmpty(userSessionToken))
			{
				return false;
			}
			JsonNode jsonNode = await _sb.RpcJsonAsync("referral_attach_signup_secure", new
			{
				p_token = userSessionToken,
				p_promo = promo.Trim().ToUpperInvariant()
			}, ct);
			return jsonNode != null && jsonNode["ok"]?.GetValue<bool>() == true;
		}
		catch (SupabaseException)
		{
			return false;
		}
	}

	public async Task<bool> RevokeSessionAsync(string token, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrEmpty(token))
		{
			return false;
		}
		try
		{
			await _sb.RpcVoidAsync("session_revoke_secure", new
			{
				p_token = token
			}, ct);
			return true;
		}
		catch (Exception ex)
		{
			SessionLog.Warn("auth", "серверная сессия при выходе не отозвана: " + ex.GetType().Name + ": " + ex.Message);
			return false;
		}
	}

	public async Task<bool> RegisterCodesRequiredAsync(CancellationToken ct = default(CancellationToken))
	{
		bool required = default;
		return (await _sb.RpcJsonAsync("register_codes_required", new { }, ct) is JsonValue jsonValue && jsonValue.TryGetValue<bool>(out required)) & required;
	}

	public async Task<User?> GetProfileAsync(string userId, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(userId))
		{
			return null;
		}
		ProfileRow profileRow = await _sb.RpcSingleAsync<ProfileRow>("user_get_profile", new
		{
			p_user_id = userId
		}, ct);
		if (profileRow == null)
		{
			return null;
		}
		return ToUserFromProfile(profileRow);
	}

	public async Task RequestPasswordResetAsync(string email, CancellationToken ct = default(CancellationToken))
	{
		await _sb.RpcVoidAsync("password_reset_request", new
		{
			p_email = (email ?? string.Empty)
		}, ct);
	}

	public async Task ConsumePasswordResetAsync(string code, string newPassword, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrEmpty(newPassword) || newPassword.Length < 8)
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "password_hash_invalid");
		}
		string p_new_password_hash = HashPassword(newPassword);
		await _sb.RpcVoidAsync("password_reset_consume", new
		{
			p_code = code,
			p_new_password_hash = p_new_password_hash
		}, ct);
	}

	public async Task ChangePasswordRequestAsync(string userId, string oldPassword, string newPassword, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(userId))
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "user_required");
		}
		if (string.IsNullOrEmpty(oldPassword))
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "password_hash_invalid");
		}
		if (string.IsNullOrEmpty(newPassword) || newPassword.Length < 8)
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "password_hash_invalid");
		}
		string p_old_hash = HashPassword(oldPassword);
		string p_new_hash = HashPassword(newPassword);
		await _sb.RpcVoidAsync("change_password_request_secure", new
		{
			p_token = SupabaseClient.UserSessionToken,
			p_old_hash = p_old_hash,
			p_new_hash = p_new_hash
		}, ct);
	}

	public async Task ChangePasswordConfirmAsync(string userId, string code, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(userId))
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "user_required");
		}
		if (string.IsNullOrWhiteSpace(code))
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "code_required");
		}
		await _sb.RpcVoidAsync("change_password_confirm_secure", new
		{
			p_token = SupabaseClient.UserSessionToken,
			p_code = code
		}, ct);
	}

	public async Task ChangeEmailRequestAsync(string userId, string currentPassword, string newEmail, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(userId))
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "user_required");
		}
		if (string.IsNullOrEmpty(currentPassword))
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "password_hash_invalid");
		}
		if (string.IsNullOrWhiteSpace(newEmail))
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "email_required");
		}
		string p_password_hash = HashPassword(currentPassword);
		await _sb.RpcVoidAsync("change_email_request_secure", new
		{
			p_token = SupabaseClient.UserSessionToken,
			p_password_hash = p_password_hash,
			p_new_email = newEmail
		}, ct);
	}

	public async Task<User> ChangeEmailConfirmAsync(string userId, string code, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(userId))
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "user_required");
		}
		if (string.IsNullOrWhiteSpace(code))
		{
			throw new SupabaseException(SupabaseErrorKind.BadRequest, "code_required");
		}
		AuthRow authRow = await _sb.RpcSingleAsync<AuthRow>("change_email_confirm_secure", new
		{
			p_token = SupabaseClient.UserSessionToken,
			p_code = code
		}, ct);
		if (authRow == null)
		{
			throw new SupabaseException(SupabaseErrorKind.Server, "change_email_confirm returned no row.");
		}
		return new User
		{
			Id = authRow.Id,
			Username = authRow.Username,
			Email = authRow.Email,
			PasswordHash = string.Empty,
			Role = authRow.Role,
			CreatedAt = authRow.CreatedAt
		};
	}

	public async Task<User> UpdateProfileAsync(string userId, string username, string? avatarUrl, CancellationToken ct = default(CancellationToken))
	{
		UpdateRow updateRow = await _sb.RpcSingleAsync<UpdateRow>("user_update_profile_secure", new
		{
			p_token = SupabaseClient.UserSessionToken,
			p_username = username,
			p_avatar_url = (avatarUrl ?? string.Empty)
		}, ct);
		if (updateRow == null)
		{
			throw new SupabaseException(SupabaseErrorKind.Server, "user_update_profile returned no row.");
		}
		return new User
		{
			Id = updateRow.Id,
			Username = updateRow.Username,
			Email = (updateRow.Email ?? string.Empty),
			Role = updateRow.Role,
			CreatedAt = updateRow.CreatedAt,
			AvatarUrl = updateRow.AvatarUrl
		};
	}

	public async Task<bool?> DiscordInviteSeenAsync(CancellationToken ct = default(CancellationToken))
	{
		string userSessionToken = SupabaseClient.UserSessionToken;
		if (string.IsNullOrEmpty(userSessionToken))
		{
			return null;
		}
		try
		{
			bool value;
			return (await _sb.RpcJsonAsync("user_discord_invite_get_secure", new
			{
				p_token = userSessionToken
			}, ct) is JsonValue jsonValue && jsonValue.TryGetValue<bool>(out value)) ? new bool?(value) : ((bool?)null);
		}
		catch (Exception)
		{
			return null;
		}
	}

	public async Task<bool> DiscordInviteMarkSeenAsync(CancellationToken ct = default(CancellationToken))
	{
		string userSessionToken = SupabaseClient.UserSessionToken;
		if (string.IsNullOrEmpty(userSessionToken))
		{
			return false;
		}
		try
		{
			await _sb.RpcVoidAsync("user_discord_invite_mark_secure", new
			{
				p_token = userSessionToken
			}, ct);
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static User ToUserFromProfile(ProfileRow r)
	{
		return new User
		{
			Id = r.Id,
			Username = r.Username,
			Email = (r.Email ?? string.Empty),
			Role = r.Role,
			CreatedAt = r.CreatedAt,
			AvatarUrl = r.AvatarUrl
		};
	}

	public Task<IReadOnlyList<User>> GetAllAsync()
	{
		throw new NotImplementedException("TODO: future prompt");
	}

	public Task<User?> GetByIdAsync(string id)
	{
		throw new NotImplementedException("TODO: future prompt");
	}

	public Task UpsertAsync(User user)
	{
		throw new NotImplementedException("TODO: future prompt");
	}

	public Task DeleteAsync(string id)
	{
		throw new NotImplementedException("TODO: future prompt");
	}
}
