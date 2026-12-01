using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Bridge;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Shell.Services;

public sealed class SupabaseClient
{
	private enum RetryScope
	{
		Repeatable,
		PreSendOnly
	}

	private readonly record struct HostAttempt(HttpResponseMessage? Response, Exception? Error, bool CapFired, bool RequestSent);

	private static readonly object _regionLock = new object();

	private static ServerRegion _cachedRegion = ServerRegion.NotSelected;

	private static string _cachedUrl = "https://eu.miamigraphicsstorage.uk";

	private static string[] _cachedBaseUrls = ServerRegionConfig.AllUrls(ServerRegion.Eu);

	public const string AnonKey = "";

	private static string? _userSessionToken;

	private static bool _sessionLoaded;

	private static readonly HashSet<string> IdempotentRpcs = new HashSet<string>(StringComparer.Ordinal)
	{
		"user_get_profile", "account_stats_secure", "activity_install_counts", "app_runtime_config", "beta_code_check", "referral_check_promo", "custom_guns_mine_secure", "custom_gun_list_pending_secure", "custom_gun_admin_list_secure", "hnt_my_codes",
		"user_discord_invite_get_secure", "authenticate_user", "referral_attach_signup_secure", "big_map_review_submit_secure", "big_map_review_delete_secure", "user_build_review_submit_secure", "user_build_review_delete_secure", "redux_review_delete_secure", "custom_gun_delete_secure", "custom_gun_admin_delete_secure",
		"user_discord_invite_mark_secure"
	};

	private static readonly TimeSpan HostAttemptBudget = TimeSpan.FromSeconds(8.0);

	private static readonly TimeSpan BodyReadBudget = TimeSpan.FromSeconds(60.0);

	private static volatile string? _stickyHost;

	private static long _stickyUntilTicks;

	private static readonly TimeSpan StickyWinnerTtl = TimeSpan.FromSeconds(60.0);

	private static readonly TimeSpan PingHostBudget = TimeSpan.FromSeconds(7.0);

	private static readonly TimeSpan PingFallbackHeadStart = TimeSpan.FromSeconds(1.0);

	private static readonly TimeSpan ResponseWaitBudget = TimeSpan.FromSeconds(18.0);

	public static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
		PropertyNameCaseInsensitive = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private readonly HttpClient _http;

	private static readonly JsonSerializerOptions BulkJson = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
		PropertyNameCaseInsensitive = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.Never
	};

	private static readonly JsonSerializerOptions AiJson = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private static readonly JsonSerializerOptions RpcJson = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
		PropertyNameCaseInsensitive = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.Never
	};

	public const long CustomGunMaxBytes = 94371840L;

	private static readonly HttpClient UploadHttp = new HttpClient(new FragmentingHttpHandler())
	{
		Timeout = Timeout.InfiniteTimeSpan
	};

	public static string Url
	{
		get
		{
			EnsureRegionLoaded();
			return _cachedUrl;
		}
	}

	public static string? AdminApiTokenOverride { get; set; }

	private static string? AdminApiToken => null;

	public static string? UserSessionToken
	{
		get
		{
			if (!_sessionLoaded)
			{
				_userSessionToken = LoadPersistedSessionToken();
				_sessionLoaded = true;
			}
			return _userSessionToken;
		}
		set
		{
			_userSessionToken = value;
			_sessionLoaded = true;
			PersistSessionToken(value);
		}
	}

	private static string SessionTokenFilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config", "session.bin");

	private static string[] BaseUrls
	{
		get
		{
			EnsureRegionLoaded();
			return _cachedBaseUrls;
		}
	}

	private static string? LoadPersistedSessionToken()
	{
		try
		{
			string sessionTokenFilePath = SessionTokenFilePath;
			if (!File.Exists(sessionTokenFilePath))
			{
				return null;
			}
			byte[] array = File.ReadAllBytes(sessionTokenFilePath);
			if (array.Length == 0)
			{
				return null;
			}
			byte[] bytes = ProtectedData.Unprotect(array, null, DataProtectionScope.CurrentUser);
			string text = Encoding.UTF8.GetString(bytes);
			return string.IsNullOrWhiteSpace(text) ? null : text;
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static void PersistSessionToken(string? token)
	{
		try
		{
			string sessionTokenFilePath = SessionTokenFilePath;
			if (string.IsNullOrWhiteSpace(token))
			{
				if (File.Exists(sessionTokenFilePath))
				{
					File.Delete(sessionTokenFilePath);
				}
			}
			else
			{
				Directory.CreateDirectory(Path.GetDirectoryName(sessionTokenFilePath));
				byte[] bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser);
				File.WriteAllBytes(sessionTokenFilePath, bytes);
			}
		}
		catch (Exception)
		{
		}
	}

	private static string[] OrderByStickyWinner(string[] hosts)
	{
		if (hosts.Length < 2)
		{
			return hosts;
		}
		string stickyHost = _stickyHost;
		if (stickyHost == null)
		{
			return hosts;
		}
		if (Environment.TickCount64 > Interlocked.Read(in _stickyUntilTicks))
		{
			return hosts;
		}
		int num = Array.IndexOf(hosts, stickyHost);
		if (num <= 0)
		{
			return hosts;
		}
		string[] array = new string[hosts.Length];
		array[0] = stickyHost;
		int num2 = 1;
		for (int i = 0; i < hosts.Length; i++)
		{
			if (i != num)
			{
				array[num2++] = hosts[i];
			}
		}
		return array;
	}

	private static void NoteHostWin(string winner, string regionPrimary)
	{
		if (string.Equals(winner, regionPrimary, StringComparison.OrdinalIgnoreCase))
		{
			if (_stickyHost != null)
			{
				_stickyHost = null;
			}
		}
		else
		{
			string.Equals(_stickyHost, winner, StringComparison.OrdinalIgnoreCase);
			_stickyHost = winner;
			Interlocked.Exchange(ref _stickyUntilTicks, Environment.TickCount64 + (long)StickyWinnerTtl.TotalMilliseconds);
		}
	}

	public static void ReloadRegion()
	{
		lock (_regionLock)
		{
			_cachedRegion = ServerRegion.NotSelected;
		}
	}

	private static void EnsureRegionLoaded()
	{
		if (_cachedRegion != ServerRegion.NotSelected)
		{
			return;
		}
		lock (_regionLock)
		{
			if (_cachedRegion == ServerRegion.NotSelected)
			{
				ServerRegion region = (_cachedRegion = ServerRegionStore.Load());
				_cachedUrl = ServerRegionConfig.PrimaryUrl(region);
				_cachedBaseUrls = ServerRegionConfig.AllUrls(region);
			}
		}
	}

	public SupabaseClient()
	{
		_http = new HttpClient(new FragmentingHttpHandler(decompress: true))
		{
			Timeout = TimeSpan.FromSeconds(60.0)
		};
		if (!string.IsNullOrWhiteSpace(""))
		{
			_http.DefaultRequestHeaders.Add("apikey", "");
			_http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "");
		}
	}

	public async Task<bool> PingAsync(CancellationToken ct = default(CancellationToken))
	{
		string[] baseUrls = BaseUrls;
		if (baseUrls.Length == 0)
		{
			return false;
		}
		CancellationTokenSource race = CancellationTokenSource.CreateLinkedTokenSource(ct);
		TaskCompletionSource[] failed;
		try
		{
			failed = baseUrls.Select((string _) => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).ToArray();
			List<Task<bool>> probes = baseUrls.Select((string h, int i) => ProbeAsync(h, i, race.Token)).ToList();
			bool result;
			try
			{
				while (true)
				{
					if (probes.Count > 0)
					{
						Task<bool> task = await Task.WhenAny(probes);
						probes.Remove(task);
						if (await task)
						{
							result = true;
							break;
						}
						continue;
					}
					result = false;
					break;
				}
			}
			finally
			{
				race.Cancel();
				try
				{
					await Task.WhenAll(probes);
				}
				catch
				{
				}
			}
			return result;
		}
		finally
		{
			if (race != null)
			{
				((IDisposable)race).Dispose();
			}
		}
		async Task<bool> ProbeAsync(string baseUrl, int index, CancellationToken token)
		{
			using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(token);
			_ = 1;
			try
			{
				if (index > 0)
				{
					await Task.WhenAny(Task.Delay(PingFallbackHeadStart * index, cts.Token), failed[index - 1].Task);
					cts.Token.ThrowIfCancellationRequested();
				}
				cts.CancelAfter(PingHostBudget);
				using (await _http.GetAsync(AbsoluteUrl(baseUrl, "rest/v1/"), cts.Token))
				{
					return true;
				}
			}
			catch (Exception)
			{
				failed[index].TrySetResult();
				return false;
			}
		}
	}

	public async Task<List<T>> SelectAsync<T>(string table, string? query = null, CancellationToken ct = default(CancellationToken))
	{
		string url = "rest/v1/" + table + (string.IsNullOrEmpty(query) ? "" : ("?" + query));
		return await SendAsync(HttpMethod.Get, url, null, ct, async (HttpResponseMessage resp) =>
		{
			List<T> result;
			await using (Stream stream = await resp.Content.ReadAsStreamAsync(ct))
			{
				result = (await JsonSerializer.DeserializeAsync<List<T>>(stream, Json, ct)) ?? new List<T>();
			}
			return result;
		});
	}

	public async Task<T?> SelectOneAsync<T>(string table, string query, CancellationToken ct = default(CancellationToken)) where T : class
	{
		return (await SelectAsync<T>(table, query + "&limit=1", ct)).FirstOrDefault();
	}

	public async Task<List<T>> SelectAllPagedAsync<T>(string table, string query, string order = "id.asc", int pageSize = 1000, CancellationToken ct = default(CancellationToken))
	{
		List<T> all = new List<T>();
		for (int offset = 0; offset <= 200000; offset += pageSize)
		{
			List<T> list = await SelectAsync<T>(table, $"{query}&order={order}&limit={pageSize}&offset={offset}", ct);
			all.AddRange(list);
			if (list.Count < pageSize)
			{
				break;
			}
		}
		return all;
	}

	public async Task UpsertAsync<T>(string table, T row, CancellationToken ct = default(CancellationToken))
	{
		await SendAsync(HttpMethod.Post, "rest/v1/" + table, () =>
		{
			JsonContent jsonContent = JsonContent.Create(new T[1] { row }, null, Json);
			jsonContent.Headers.Add("Prefer", "resolution=merge-duplicates,return=minimal");
			return jsonContent;
		}, ct, (HttpResponseMessage _) => Task.FromResult<object>(null));
	}

	public async Task UpsertManyAsync<T>(string table, IEnumerable<T> rows, CancellationToken ct = default(CancellationToken))
	{
		IReadOnlyCollection<T> list = (rows as IReadOnlyCollection<T>) ?? rows.ToList();
		if (list.Count != 0)
		{
			await SendAsync(HttpMethod.Post, "rest/v1/" + table, () =>
			{
				JsonContent jsonContent = JsonContent.Create(list, null, BulkJson);
				jsonContent.Headers.Add("Prefer", "resolution=merge-duplicates,return=minimal");
				return jsonContent;
			}, ct, (HttpResponseMessage _) => Task.FromResult<object>(null));
		}
	}

	public async Task DeleteAsync(string table, string query, CancellationToken ct = default(CancellationToken))
	{
		await SendAsync(HttpMethod.Delete, "rest/v1/" + table + "?" + query, null, ct, (HttpResponseMessage _) => Task.FromResult<object>(null), (HttpRequestMessage req) =>
		{
			req.Headers.Add("Prefer", "return=minimal");
		});
	}

	public async Task<int> DeleteWithServiceRoleAsync(string table, string query, string serviceRoleKey, CancellationToken ct = default(CancellationToken))
	{
		string relative = "rest/v1/" + table + "?" + query;
		string[] bases = BaseUrls;
		Exception ex = null;
		for (int i = 0; i < bases.Length; i++)
		{
			string requestUri = AbsoluteUrl(bases[i], relative);
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Delete, requestUri);
			ApplyAdminWriteAuth(req);
			req.Headers.Add("Prefer", "return=minimal,count=exact");
			HttpResponseMessage resp;
			try
			{
				resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct);
			}
			catch (Exception ex2) when ((ex2 is HttpRequestException || ex2 is TaskCanceledException) && !ct.IsCancellationRequested)
			{
				ex = ex2;
				goto end_IL_0083;
			}
			using (resp)
			{
				if (!resp.IsSuccessStatusCode)
				{
					string s = await resp.Content.ReadAsStringAsync(ct);
					ex = new InvalidOperationException($"Supabase service-role DELETE failed [{(int)resp.StatusCode}]: {Truncate(s, 200)}");
					if (resp.StatusCode < HttpStatusCode.InternalServerError)
					{
						throw ex;
					}
					continue;
				}
				int result = 0;
				if (resp.Content.Headers.TryGetValues("Content-Range", out IEnumerable<string> values))
				{
					string text = values.FirstOrDefault();
					if (text != null)
					{
						int num = text.IndexOf('/');
						if (num > 0 && int.TryParse(text.AsSpan(num + 1), out var result2))
						{
							result = result2;
						}
					}
				}
				return result;
			}
			end_IL_0083:;
		}
		throw ex ?? new InvalidOperationException($"Supabase service-role DELETE failed: no region reachable for {table}?{query}.");
	}

	public async Task<string> UploadAvatarViaApiAsync(string userId, string localPath, string ext, CancellationToken ct = default(CancellationToken))
	{
		if (!File.Exists(localPath))
		{
			throw new FileNotFoundException(Loc.T("error.fileNotFound"), localPath);
		}
		var inputValue = new
		{
			userId = userId,
			ext = ext,
			data = Convert.ToBase64String(await File.ReadAllBytesAsync(localPath, ct))
		};
		string requestUri = BaseUrls[0].TrimEnd('/') + "/api/avatar/upload";
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, requestUri)
		{
			Content = JsonContent.Create(inputValue, null, Json)
		};
		req.Headers.Remove("apikey");
		req.Headers.Authorization = null;
		AttachSessionToken(req);
		using HttpResponseMessage resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct);
		string text = await resp.Content.ReadAsStringAsync(ct);
		if (!resp.IsSuccessStatusCode)
		{
			throw new InvalidOperationException($"vps-api avatar upload failed [{(int)resp.StatusCode}]: {Truncate(text, 200)}");
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(text);
			string? text2 = jsonDocument.RootElement.GetProperty("url").GetString();
			if (string.IsNullOrWhiteSpace(text2))
			{
				throw new InvalidOperationException("vps-api returned empty url");
			}
			return text2;
		}
		catch (JsonException innerException)
		{
			throw new InvalidOperationException("vps-api returned non-JSON body for avatar upload", innerException);
		}
	}

	public async Task<PcDiagAiResultDto> PcDiagAiAsync(object payload, CancellationToken ct = default(CancellationToken))
	{
		string text = BaseUrls[0].TrimEnd('/');
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, text + "/api/pcdiag/ai")
		{
			Content = JsonContent.Create(payload, null, AiJson)
		};
		req.Headers.Remove("apikey");
		req.Headers.Authorization = null;
		AttachSessionToken(req);
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(TimeSpan.FromSeconds(90.0));
		using HttpResponseMessage resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token);
		string json = await resp.Content.ReadAsStringAsync(cts.Token);
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			if (resp.IsSuccessStatusCode && jsonDocument.RootElement.TryGetProperty("text", out var value))
			{
				return new PcDiagAiResultDto(Ok: true, value.GetString() ?? "", "");
			}
			string error = (jsonDocument.RootElement.TryGetProperty("error", out var value2) ? (value2.GetString() ?? "ai_failed") : "ai_failed");
			return new PcDiagAiResultDto(Ok: false, "", error);
		}
		catch (JsonException)
		{
			return new PcDiagAiResultDto(Ok: false, "", "ai_failed");
		}
	}

	public async Task<AssistantChatResultDto> AssistantChatAsync(object payload, CancellationToken ct = default(CancellationToken))
	{
		string text = BaseUrls[0].TrimEnd('/');
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, text + "/api/assistant/chat")
		{
			Content = JsonContent.Create(payload, null, AiJson)
		};
		req.Headers.Remove("apikey");
		req.Headers.Authorization = null;
		AttachSessionToken(req);
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(TimeSpan.FromSeconds(90.0));
		using HttpResponseMessage resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token);
		string json = await resp.Content.ReadAsStringAsync(cts.Token);
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			if (resp.IsSuccessStatusCode && jsonDocument.RootElement.TryGetProperty("reply", out var value) && value.ValueKind == JsonValueKind.Object)
			{
				return new AssistantChatResultDto(Ok: true, value.GetRawText(), "");
			}
			string error = (jsonDocument.RootElement.TryGetProperty("error", out var value2) ? (value2.GetString() ?? "ai_failed") : "ai_failed");
			return new AssistantChatResultDto(Ok: false, "", error);
		}
		catch (JsonException)
		{
			return new AssistantChatResultDto(Ok: false, "", "ai_failed");
		}
	}

	public async Task UpdateAsync<T>(string table, string query, T patch, CancellationToken ct = default(CancellationToken))
	{
		await SendAsync(HttpMethod.Patch, "rest/v1/" + table + "?" + query, () =>
		{
			JsonContent jsonContent = JsonContent.Create(patch, null, Json);
			jsonContent.Headers.Add("Prefer", "return=minimal");
			return jsonContent;
		}, ct, (HttpResponseMessage _) => Task.FromResult<object>(null));
	}

	public async Task InsertWithServiceRoleAsync<T>(string table, T row, string serviceRoleKey, CancellationToken ct = default(CancellationToken))
	{
		string requestUri = Url.TrimEnd('/') + "/rest/v1/" + table;
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, requestUri)
		{
			Content = JsonContent.Create(row, null, Json)
		};
		ApplyAdminWriteAuth(req);
		req.Headers.Add("Prefer", "return=minimal");
		using HttpResponseMessage resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct);
		if (!resp.IsSuccessStatusCode)
		{
			string s = await resp.Content.ReadAsStringAsync(ct);
			throw new InvalidOperationException($"Supabase service-role INSERT failed [{(int)resp.StatusCode}]: {Truncate(s, 200)}");
		}
	}

	public async Task UpsertWithServiceRoleAsync<T>(string table, T row, string serviceRoleKey, CancellationToken ct = default(CancellationToken))
	{
		string requestUri = Url.TrimEnd('/') + "/rest/v1/" + table;
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, requestUri)
		{
			Content = JsonContent.Create(new T[1] { row }, null, Json)
		};
		ApplyAdminWriteAuth(req);
		req.Headers.Add("Prefer", "resolution=merge-duplicates,return=minimal");
		using HttpResponseMessage resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct);
		if (!resp.IsSuccessStatusCode)
		{
			string s = await resp.Content.ReadAsStringAsync(ct);
			throw new InvalidOperationException($"Supabase service-role UPSERT failed [{(int)resp.StatusCode}]: {Truncate(s, 200)}");
		}
	}

	public async Task UpsertManyWithServiceRoleAsync<T>(string table, IEnumerable<T> rows, string serviceRoleKey, CancellationToken ct = default(CancellationToken))
	{
		IReadOnlyCollection<T> readOnlyCollection = (rows as IReadOnlyCollection<T>) ?? rows.ToList();
		if (readOnlyCollection.Count == 0)
		{
			return;
		}
		string requestUri = Url.TrimEnd('/') + "/rest/v1/" + table;
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, requestUri)
		{
			Content = JsonContent.Create(readOnlyCollection, null, BulkJson)
		};
		ApplyAdminWriteAuth(req);
		req.Headers.Add("Prefer", "resolution=merge-duplicates,return=minimal");
		using HttpResponseMessage resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct);
		if (!resp.IsSuccessStatusCode)
		{
			string s = await resp.Content.ReadAsStringAsync(ct);
			throw new InvalidOperationException($"Supabase service-role bulk UPSERT failed [{(int)resp.StatusCode}]: {Truncate(s, 200)}");
		}
	}

	public async Task<int> UpdateWithServiceRoleAsync<T>(string table, string query, T patch, string serviceRoleKey, CancellationToken ct = default(CancellationToken))
	{
		string requestUri = $"{Url.TrimEnd('/')}/rest/v1/{table}?{query}";
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Patch, requestUri)
		{
			Content = JsonContent.Create(patch, null, Json)
		};
		ApplyAdminWriteAuth(req);
		req.Headers.Add("Prefer", "return=minimal,count=exact");
		using HttpResponseMessage resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct);
		if (!resp.IsSuccessStatusCode)
		{
			string s = await resp.Content.ReadAsStringAsync(ct);
			throw new InvalidOperationException($"Supabase service-role PATCH failed [{(int)resp.StatusCode}]: {Truncate(s, 200)}");
		}
		int result = 0;
		if (resp.Content.Headers.TryGetValues("Content-Range", out IEnumerable<string> values))
		{
			string text = values.FirstOrDefault();
			if (text != null)
			{
				int num = text.IndexOf('/');
				if (num > 0 && int.TryParse(text.AsSpan(num + 1), out var result2))
				{
					result = result2;
				}
			}
		}
		return result;
	}

	public Task<T?> RpcSingleAsync<T>(string fn, object args, CancellationToken ct = default(CancellationToken)) where T : class
	{
		return SendAsync(HttpMethod.Post, "rest/v1/rpc/" + fn, () => JsonContent.Create(args, null, RpcJson), ct, async (HttpResponseMessage resp) =>
		{
			T result;
			await using (Stream stream = await resp.Content.ReadAsStreamAsync(ct))
			{
				List<T> list = await JsonSerializer.DeserializeAsync<List<T>>(stream, Json, ct);
				result = ((list != null) ? list.FirstOrDefault() : null);
			}
			return result;
		});
	}

	public Task<T?> RpcSingleHeadAsync<T>(string fn, object args, string stopAtProperty, CancellationToken ct = default(CancellationToken)) where T : class
	{
		return SendAsync(HttpMethod.Post, "rest/v1/rpc/" + fn, () => JsonContent.Create(args, null, RpcJson), ct, async (HttpResponseMessage resp) =>
		{
			T result;
			await using (Stream stream = await resp.Content.ReadAsStreamAsync(ct))
			{
				List<T> list = await JsonSerializer.DeserializeAsync<List<T>>(stream, Json, ct);
				result = ((list != null) ? list.FirstOrDefault() : null);
			}
			return result;
		}, null, stopAtProperty);
	}

	internal static async Task<byte[]> ReadJsonHeadAsync(Stream stream, string stopAtProperty, CancellationToken ct)
	{
		byte[] marker = Encoding.UTF8.GetBytes("\"" + stopAtProperty + "\"");
		using MemoryStream ms = new MemoryStream();
		byte[] buf = new byte[16384];
		int scanFrom = 0;
		byte[] array;
		while (true)
		{
			int num = await stream.ReadAsync(buf, ct);
			if (num == 0)
			{
				return ms.ToArray();
			}
			ms.Write(buf, 0, num);
			array = CutJsonHead(ms.GetBuffer(), (int)ms.Length, marker, scanFrom);
			if (array != null)
			{
				break;
			}
			scanFrom = Math.Max(0, (int)ms.Length - marker.Length - 64);
		}
		return array;
	}

	private static byte[]? CutJsonHead(byte[] buffer, int length, byte[] marker, int scanFrom)
	{
		Span<byte> span = buffer.AsSpan(0, length);
		for (int num = IndexOf(span, marker, scanFrom); num >= 0; num = IndexOf(span, marker, num + 1))
		{
			int num2 = num - 1;
			while (num2 >= 0 && IsJsonSpace(span[num2]))
			{
				num2--;
			}
			int i;
			for (i = num + marker.Length; i < span.Length && IsJsonSpace(span[i]); i++)
			{
			}
			if (i >= span.Length)
			{
				return null;
			}
			if (num2 >= 0 && (span[num2] == 44 || span[num2] == 123) && span[i] == 58)
			{
				int num3 = ((span[num2] == 44) ? num2 : (num2 + 1));
				byte[] array = new byte[num3 + 2];
				span.Slice(0, num3).CopyTo(array);
				array[num3] = 125;
				array[num3 + 1] = 93;
				return array;
			}
		}
		return null;
		static int IndexOf(ReadOnlySpan<byte> data, byte[] needle, int from)
		{
			if (from >= data.Length)
			{
				return -1;
			}
			int num4 = data.Slice(from, data.Length - from).IndexOf(needle);
			if (num4 >= 0)
			{
				return from + num4;
			}
			return -1;
		}
		static bool IsJsonSpace(byte b)
		{
			if ((uint)(b - 9) <= 1u || b == 13 || b == 32)
			{
				return true;
			}
			return false;
		}
	}

	public Task<JsonNode?> RpcJsonAsync(string fn, object args, CancellationToken ct = default(CancellationToken))
	{
		return SendAsync(HttpMethod.Post, "rest/v1/rpc/" + fn, () => JsonContent.Create(args, null, RpcJson), ct, async (HttpResponseMessage resp) =>
		{
			JsonNode result;
			await using (Stream stream = await resp.Content.ReadAsStreamAsync(ct))
			{
				CancellationToken cancellationToken = ct;
				result = await JsonNode.ParseAsync(stream, null, default, cancellationToken);
			}
			return result;
		});
	}

	public async Task RpcVoidAsync(string fn, object args, CancellationToken ct = default(CancellationToken))
	{
		await SendAsync(HttpMethod.Post, "rest/v1/rpc/" + fn, () => JsonContent.Create(args, null, RpcJson), ct, (HttpResponseMessage _) => Task.FromResult<object>(null));
	}

	public Task<List<T>> RpcManyAsync<T>(string fn, object args, CancellationToken ct = default(CancellationToken))
	{
		return SendAsync(HttpMethod.Post, "rest/v1/rpc/" + fn, () => JsonContent.Create(args, null, RpcJson), ct, async (HttpResponseMessage resp) =>
		{
			List<T> result;
			await using (Stream stream = await resp.Content.ReadAsStreamAsync(ct))
			{
				result = (await JsonSerializer.DeserializeAsync<List<T>>(stream, Json, ct)) ?? new List<T>();
			}
			return result;
		});
	}

	public async Task<string?> UploadCustomGunFileAsync(byte[] bytes, string kind, CancellationToken ct = default(CancellationToken))
	{
		if (bytes == null || bytes.Length <= 0)
		{
			throw new ArgumentException("empty payload", "bytes");
		}
		if ((long)bytes.Length > 94371840L)
		{
			throw new InvalidOperationException(TooBig());
		}
		string relative = "api/customgun/upload?kind=" + Uri.EscapeDataString(kind);
		using (CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
		{
			cts.CancelAfter(TimeSpan.FromMinutes(5.0));
			string text = null;
			for (int i = 0; i < BaseUrls.Length; i++)
			{
				string requestUri = AbsoluteUrl(BaseUrls[i], relative);
				try
				{
					using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, requestUri))
					{
						ByteArrayContent byteArrayContent = new ByteArrayContent(bytes);
						byteArrayContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
						req.Content = byteArrayContent;
						AttachSessionToken(req);
						using HttpResponseMessage resp = await UploadHttp.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token);
						string text2 = await resp.Content.ReadAsStringAsync(cts.Token);
						if (resp.IsSuccessStatusCode)
						{
							using JsonDocument jsonDocument = JsonDocument.Parse(text2);
							JsonElement value;
							return jsonDocument.RootElement.TryGetProperty("url", out value) ? value.GetString() : null;
						}
						text = ((resp.StatusCode == HttpStatusCode.RequestEntityTooLarge) ? TooBig() : $"vps-api customgun upload [{(int)resp.StatusCode}]: {ProxyErrorText(text2)}");
						if (resp.StatusCode < HttpStatusCode.InternalServerError)
						{
							break;
						}
					}
					continue;
				}
				catch (OperationCanceledException) when (ct.IsCancellationRequested)
				{
					throw;
				}
				catch (OperationCanceledException)
				{
					text = Loc.T("error.skinUploadTimeout", ("mb", bytes.Length / 1024 / 1024));
					continue;
				}
				catch (HttpRequestException ex3)
				{
					text = Loc.T("error.uploadServerUnreachable", ("reason", ex3.Message));
					continue;
				}
			}
			throw new InvalidOperationException(text ?? "vps-api customgun upload failed.");
		}
		string TooBig()
		{
			return Loc.T("error.customGunUploadTooBig", ("mb", Math.Round((double)bytes.Length / 1024.0 / 1024.0, 1)), ("max", 90L));
		}
	}

	public async Task<string> UploadClothingFileAsync(byte[] bytes, string kind, CancellationToken ct = default(CancellationToken))
	{
		if (bytes == null || bytes.Length <= 0)
		{
			throw new ArgumentException("empty payload", "bytes");
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(await PostToProxyAsync("api/clothing/community/upload?kind=" + Uri.EscapeDataString(kind), () =>
		{
			ByteArrayContent byteArrayContent = new ByteArrayContent(bytes);
			byteArrayContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
			return byteArrayContent;
		}, TimeSpan.FromMinutes(5.0), "clothing.upload", ct));
		return jsonDocument.RootElement.GetProperty("path").GetString() ?? throw new InvalidOperationException(Loc.T("error.supabase.proxyNoPath"));
	}

	public Task<string> PublishClothingAsync(object entry, CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/clothing/community/publish", () => JsonContent.Create(entry), TimeSpan.FromMinutes(1.0), "clothing.publish", ct);
	}

	public Task<string> CountClothingInstallAsync(string id, CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/clothing/community/installed", () => JsonContent.Create(new { id }), TimeSpan.FromSeconds(30.0), "clothing.installed", ct);
	}

	public Task<string> SaveWorkMetaAsync(string kind, string id, string name, string metaJson, long bytes, CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/works/meta", () => JsonContent.Create(new
		{
			kind = kind,
			id = id,
			name = (name ?? ""),
			meta = JsonNode.Parse(metaJson ?? "{}"),
			bytes = bytes
		}), TimeSpan.FromSeconds(30.0), "works.meta", ct);
	}

	public Task<string> UploadSupportLogsAsync(byte[] zip, CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/logs/upload", () =>
		{
			ByteArrayContent byteArrayContent = new ByteArrayContent(zip);
			byteArrayContent.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
			return byteArrayContent;
		}, TimeSpan.FromMinutes(3.0), "support.logs", ct);
	}

	public async Task<int> SendCrashReportAsync(string json, CancellationToken ct = default(CancellationToken))
	{
		int num = 0;
		string[] baseUrls = BaseUrls;
		foreach (string baseUrl in baseUrls)
		{
			try
			{
				using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
				cts.CancelAfter(TimeSpan.FromSeconds(20.0));
				using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, AbsoluteUrl(baseUrl, "api/crash/report"))
				{
					Content = new StringContent(json, Encoding.UTF8, "application/json")
				};
				using HttpResponseMessage httpResponseMessage = await UploadHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
				num = (int)httpResponseMessage.StatusCode;
				if (num < 500 && num != 404)
				{
					return num;
				}
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch
			{
				num = 0;
			}
		}
		return num;
	}

	public Task<string> SupportFileRequestsAsync(CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/logs/requests", () => JsonContent.Create(new { }), TimeSpan.FromSeconds(20.0), "support.fileRequests", ct);
	}

	public Task<string> UploadSupportFilesAsync(byte[] zip, string foundJson, CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/logs/files/upload", () =>
		{
			ByteArrayContent byteArrayContent = new ByteArrayContent(zip);
			byteArrayContent.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
			byteArrayContent.Headers.TryAddWithoutValidation("x-mg-found", Uri.EscapeDataString(foundJson));
			return byteArrayContent;
		}, TimeSpan.FromMinutes(15.0), "support.files", ct);
	}

	public Task<string> MyWorksAsync(CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/works/mine", () => JsonContent.Create(new { }), TimeSpan.FromSeconds(30.0), "works.mine", ct);
	}

	public Task<string> DeleteWorkAsync(string kind, string id, CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/works/delete", () => JsonContent.Create(new { kind, id }), TimeSpan.FromSeconds(30.0), "works.delete", ct);
	}

	public Task<string> CountClothingPresetInstallAsync(string id, CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/clothing/presets/installed", () => JsonContent.Create(new { id }), TimeSpan.FromSeconds(30.0), "clothing.presetInstalled", ct);
	}

	public Task<string> RemoveClothingPublicationAsync(string id, CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/clothing/community/remove", () => JsonContent.Create(new { id }), TimeSpan.FromMinutes(1.0), "clothing.remove", ct);
	}

	public async Task<string> UploadArmorCommunityFileAsync(byte[] bytes, string kind, CancellationToken ct = default(CancellationToken))
	{
		if (bytes == null || bytes.Length <= 0)
		{
			throw new ArgumentException("empty payload", "bytes");
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(await PostToProxyAsync("api/armor/community/upload?kind=" + Uri.EscapeDataString(kind), () =>
		{
			ByteArrayContent byteArrayContent = new ByteArrayContent(bytes);
			byteArrayContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
			return byteArrayContent;
		}, TimeSpan.FromMinutes(5.0), "armor.upload", ct));
		return jsonDocument.RootElement.GetProperty("path").GetString() ?? throw new InvalidOperationException(Loc.T("error.supabase.proxyNoPath"));
	}

	public Task<string> PublishArmorCommunityAsync(object entry, CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/armor/community/publish", () => JsonContent.Create(entry), TimeSpan.FromMinutes(1.0), "armor.publish", ct);
	}

	public Task<string> UpdateArmorCommunityAsync(object entry, CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/armor/community/update", () => JsonContent.Create(entry), TimeSpan.FromMinutes(1.0), "armor.update", ct);
	}

	public Task<string> CountArmorCommunityInstallAsync(string id, CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/armor/community/installed", () => JsonContent.Create(new { id }), TimeSpan.FromSeconds(30.0), "armor.installed", ct);
	}

	public Task<string> RemoveArmorCommunityAsync(string id, CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/armor/community/remove", () => JsonContent.Create(new { id }), TimeSpan.FromMinutes(1.0), "armor.remove", ct);
	}

	public Task<string> ModRemoveCommunityAsync(string kind, string id, string? reason, CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/community/mod-remove", () => JsonContent.Create(new
		{
			kind = kind,
			id = id,
			reason = (reason ?? "")
		}), TimeSpan.FromMinutes(1.0), "community.modRemove", ct);
	}

	public Task<string> ModRestoreCommunityAsync(string kind, string id, CancellationToken ct = default(CancellationToken))
	{
		return PostToProxyAsync("api/community/mod-restore", () => JsonContent.Create(new { kind, id }), TimeSpan.FromMinutes(1.0), "community.modRestore", ct);
	}

	private async Task<string> PostToProxyAsync(string relative, Func<HttpContent> content, TimeSpan budget, string label, CancellationToken ct)
	{
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(budget);
		string text = null;
		for (int i = 0; i < BaseUrls.Length; i++)
		{
			string requestUri = AbsoluteUrl(BaseUrls[i], relative);
			try
			{
				using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, requestUri)
				{
					Content = content()
				})
				{
					AttachSessionToken(req);
					using HttpResponseMessage resp = await UploadHttp.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token);
					string text2 = await resp.Content.ReadAsStringAsync(cts.Token);
					if (resp.IsSuccessStatusCode)
					{
						return text2;
					}
					text = ((resp.StatusCode == HttpStatusCode.Unauthorized) ? "Войдите в аккаунт лаунчера - выкладывать для всех можно только со входом." : $"[{(int)resp.StatusCode}] {ProxyErrorText(text2)}");
					if (resp.StatusCode < HttpStatusCode.InternalServerError)
					{
						break;
					}
				}
				continue;
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (OperationCanceledException)
			{
				text = "Сервер не ответил вовремя - попробуйте ещё раз.";
				continue;
			}
			catch (HttpRequestException ex3)
			{
				text = Loc.T("error.uploadServerUnreachable", ("reason", ex3.Message));
				continue;
			}
		}
		throw new InvalidOperationException(text ?? (label + " failed."));
	}

	public async Task<string> UploadGunSoundWaveAsync(byte[] wav, string weaponKey, string mode, string name, CancellationToken ct = default(CancellationToken))
	{
		if (wav == null || wav.Length <= 0)
		{
			throw new ArgumentException("empty payload", "wav");
		}
		string relative = $"api/gunsound/upload?weapon={Uri.EscapeDataString(weaponKey)}&mode={Uri.EscapeDataString(mode)}&name={Uri.EscapeDataString(name ?? string.Empty)}";
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(TimeSpan.FromMinutes(1.0));
		string text = null;
		for (int i = 0; i < BaseUrls.Length; i++)
		{
			string requestUri = AbsoluteUrl(BaseUrls[i], relative);
			try
			{
				using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, requestUri))
				{
					ByteArrayContent byteArrayContent = new ByteArrayContent(wav);
					byteArrayContent.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
					req.Content = byteArrayContent;
					AttachSessionToken(req);
					using HttpResponseMessage resp = await UploadHttp.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token);
					string text2 = await resp.Content.ReadAsStringAsync(cts.Token);
					if (resp.IsSuccessStatusCode)
					{
						return text2;
					}
					text = $"vps-api gunsound upload [{(int)resp.StatusCode}]: {ProxyErrorText(text2)}";
					if (resp.StatusCode < HttpStatusCode.InternalServerError)
					{
						break;
					}
				}
				continue;
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (OperationCanceledException)
			{
				text = Loc.T("error.uploadServerUnreachable", ("reason", "timeout"));
				continue;
			}
			catch (HttpRequestException ex3)
			{
				text = Loc.T("error.uploadServerUnreachable", ("reason", ex3.Message));
				continue;
			}
		}
		throw new InvalidOperationException(text ?? "vps-api gunsound upload failed.");
	}

	private static string ProxyErrorText(string raw)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(raw);
			if (jsonDocument.RootElement.TryGetProperty("error", out var value) && value.ValueKind == JsonValueKind.String)
			{
				return value.GetString() ?? Truncate(raw, 200);
			}
		}
		catch
		{
		}
		return Truncate(raw, 200);
	}

	private static RetryScope ClassifyRetry(HttpMethod method, string url)
	{
		if (method == HttpMethod.Get || method == HttpMethod.Head || method == HttpMethod.Delete || method == HttpMethod.Patch)
		{
			return RetryScope.Repeatable;
		}
		string text = url.TrimStart('/');
		if (!text.StartsWith("rest/v1/", StringComparison.Ordinal))
		{
			return RetryScope.PreSendOnly;
		}
		string text2 = text.Substring("rest/v1/".Length);
		if (text2.StartsWith("rpc/", StringComparison.Ordinal))
		{
			if (!IdempotentRpcs.Contains(text2.Substring(4).Split('?')[0]))
			{
				return RetryScope.PreSendOnly;
			}
			return RetryScope.Repeatable;
		}
		return RetryScope.Repeatable;
	}

	private async Task<HostAttempt> SendOnHostAsync(string baseUrl, HttpMethod method, string url, Func<HttpContent>? content, CancellationToken ct, Action<HttpRequestMessage>? extraHeaders, RetryScope scope, TimeSpan? budget, string? bodyStopAt = null)
	{
		CancellationTokenSource attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		try
		{
			int sent = 0;
			using HttpRequestMessage req = new HttpRequestMessage(method, AbsoluteUrl(baseUrl, url));
			if (content != null)
			{
				req.Content = new SendProbeContent(content(), () =>
				{
					Interlocked.Exchange(ref sent, 1);
					if (scope == RetryScope.PreSendOnly)
					{
						attemptCts.CancelAfter(ResponseWaitBudget);
					}
				});
			}
			extraHeaders?.Invoke(req);
			AttachSessionToken(req);
			if (budget.HasValue)
			{
				TimeSpan valueOrDefault = budget.GetValueOrDefault();
				attemptCts.CancelAfter(valueOrDefault);
			}
			HttpResponseMessage resp = null;
			try
			{
				resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, attemptCts.Token);
				attemptCts.CancelAfter(BodyReadBudget);
				byte[] content2 = ((bodyStopAt == null || !resp.IsSuccessStatusCode) ? (await resp.Content.ReadAsByteArrayAsync(attemptCts.Token)) : (await ReadJsonHeadAsync(await resp.Content.ReadAsStreamAsync(attemptCts.Token), bodyStopAt, attemptCts.Token)));
				ByteArrayContent byteArrayContent = new ByteArrayContent(content2);
				foreach (KeyValuePair<string, IEnumerable<string>> header in resp.Content.Headers)
				{
					if (!string.Equals(header.Key, "Content-Length", StringComparison.OrdinalIgnoreCase))
					{
						byteArrayContent.Headers.TryAddWithoutValidation(header.Key, header.Value);
					}
				}
				resp.Content.Dispose();
				resp.Content = byteArrayContent;
				HttpResponseMessage response = resp;
				resp = null;
				return new HostAttempt(response, null, CapFired: false, RequestSent: true);
			}
			catch (Exception ex) when (((ex is HttpRequestException || ex is OperationCanceledException) ? true : false) && !ct.IsCancellationRequested)
			{
				bool requestSent = Volatile.Read(in sent) == 1;
				if (ex is HttpRequestException ex2 && IsProvablyPreSendError(ex2))
				{
					requestSent = false;
				}
				return new HostAttempt(null, ex, attemptCts.IsCancellationRequested, requestSent);
			}
			finally
			{
				resp?.Dispose();
			}
		}
		finally
		{
			if (attemptCts != null)
			{
				((IDisposable)attemptCts).Dispose();
			}
		}
	}

	private async Task<T> SendAsync<T>(HttpMethod method, string url, Func<HttpContent>? content, CancellationToken ct, Func<HttpResponseMessage, Task<T>> handle, Action<HttpRequestMessage>? extraHeaders = null, string? bodyStopAt = null)
	{
		RetryScope scope = ClassifyRetry(method, url);
		string[] baseUrls = BaseUrls;
		string regionPrimary = baseUrls[0];
		string[] hosts = OrderByStickyWinner(baseUrls);
		TimeSpan? chainBudget = ((hosts.Length > 1) ? new TimeSpan?(HostAttemptBudget) : ((TimeSpan?)null));
		List<(string Host, TimeSpan? Budget)> plan = new List<(string, TimeSpan?)>();
		string[] array = hosts;
		foreach (string item in array)
		{
			plan.Add((item, chainBudget));
		}
		bool lastResortQueued = false;
		Exception lastError = null;
		bool capFired = false;
		bool allPreSend = true;
		for (int j = 0; j < plan.Count; j++)
		{
			(string Host, TimeSpan? Budget) step = plan[j];
			HostAttempt hostAttempt = await SendOnHostAsync(step.Host, method, url, content, ct, extraHeaders, scope, step.Budget, bodyStopAt);
			bool mayMoveOn = true;
			if (hostAttempt.Error != null)
			{
				lastError = hostAttempt.Error;
				capFired |= hostAttempt.CapFired;
				if (hostAttempt.RequestSent)
				{
					allPreSend = false;
				}
				mayMoveOn = scope == RetryScope.Repeatable || !hostAttempt.RequestSent;
				if (mayMoveOn)
				{
				}
			}
			else
			{
				HttpResponseMessage resp = hostAttempt.Response;
				try
				{
					if (resp.IsSuccessStatusCode)
					{
						_ = j;
						_ = 0;
						NoteHostWin(step.Host, regionPrimary);
						return await handle(resp);
					}
					int status = (int)resp.StatusCode;
					string body = await resp.Content.ReadAsStringAsync(ct);
					SupabaseException ex = BuildResponseException(resp.StatusCode, status, resp.ReasonPhrase, body);
					bool flag = status == 500 && IsProxyOwnErrorPage(body);
					if (!((status == 502 || status == 503) | flag) || (scope != RetryScope.Repeatable && !flag))
					{
						throw ex;
					}
					lastError = ex;
					allPreSend = false;
				}
				finally
				{
					resp.Dispose();
				}
			}
			if (!mayMoveOn)
			{
				break;
			}
			if (j == plan.Count - 1 && !lastResortQueued && chainBudget.HasValue && lastError != null && ((scope == RetryScope.Repeatable) | allPreSend) && (capFired | allPreSend))
			{
				lastResortQueued = true;
				plan.Add((hosts[0], (scope == RetryScope.Repeatable) ? ((TimeSpan?)null) : new TimeSpan?(HostAttemptBudget)));
				await Task.Delay(TimeSpan.FromSeconds(1.0), ct);
			}
		}
		if (lastError is SupabaseException ex2)
		{
			throw ex2;
		}
		bool flag2 = lastError is OperationCanceledException;
		string message;
		if (flag2)
		{
			message = Loc.T("error.noHostRespondedInTime", ("hosts", string.Join(", ", hosts)));
		}
		else
		{
			message = (IsSocketAccessDenied(lastError) ? Loc.T("error.socketAccessDenied") : ("Supabase host unreachable: " + lastError?.Message));
		}
		throw new SupabaseException(SupabaseErrorKind.Network, message, null, lastError);
	}

	private static bool IsSocketAccessDenied(Exception? ex)
	{
		for (Exception ex2 = ex; ex2 != null; ex2 = ex2.InnerException)
		{
			if (ex2 is SocketException { SocketErrorCode: SocketError.AccessDenied })
			{
				return true;
			}
		}
		return false;
	}

	private static SupabaseException BuildResponseException(HttpStatusCode statusCode, int status, string? reason, string body)
	{
		bool flag = statusCode == HttpStatusCode.NotFound || body.Contains("PGRST202", StringComparison.Ordinal) || body.Contains("PGRST116", StringComparison.Ordinal) || body.Contains("42P01", StringComparison.Ordinal) || body.Contains("42883", StringComparison.Ordinal);
		SupabaseErrorKind supabaseErrorKind;
		switch (statusCode)
		{
		case HttpStatusCode.Unauthorized:
		case HttpStatusCode.Forbidden:
			supabaseErrorKind = SupabaseErrorKind.Unauthorized;
			break;
		case HttpStatusCode.Conflict:
			supabaseErrorKind = SupabaseErrorKind.Conflict;
			break;
		case HttpStatusCode.BadRequest:
			supabaseErrorKind = SupabaseErrorKind.BadRequest;
			break;
		default:
			supabaseErrorKind = (flag ? SupabaseErrorKind.NotProvisioned : SupabaseErrorKind.Server);
			break;
		}
		SupabaseErrorKind supabaseErrorKind2 = supabaseErrorKind;
		if (supabaseErrorKind2 == SupabaseErrorKind.Unauthorized && body.Contains("\"28000\"", StringComparison.Ordinal))
		{
			return new SupabaseException(supabaseErrorKind2, Loc.T("error.sessionExpired"), status)
			{
				SessionRejected = true
			};
		}
		if (supabaseErrorKind2 == SupabaseErrorKind.Server && IsProxyOwnErrorPage(body))
		{
			return new SupabaseException(supabaseErrorKind2, Loc.T("error.proxyOwnError", ("status", status.ToString())), status);
		}
		supabaseErrorKind = supabaseErrorKind2;
		return new SupabaseException(supabaseErrorKind, supabaseErrorKind2 switch
		{
			SupabaseErrorKind.Unauthorized => "Supabase rejected the API key (401/403). Check anon key and RLS policies.", 
			SupabaseErrorKind.NotProvisioned => "Supabase schema is not provisioned. Apply supabase/migrations/0001_initial.sql in the Supabase SQL Editor, then retry.", 
			SupabaseErrorKind.Conflict => "Supabase 409 Conflict: " + Truncate(body, 256), 
			SupabaseErrorKind.BadRequest => "Supabase 400 Bad Request: " + Truncate(body, 256), 
			_ => $"Supabase {status} {reason}: {Truncate(body, 256)}", 
		}, status);
	}

	internal static bool IsProxyOwnErrorPage(string body)
	{
		return body.Contains("<center>nginx", StringComparison.OrdinalIgnoreCase);
	}

	private static bool IsProvablyPreSendError(HttpRequestException ex)
	{
		HttpRequestError httpRequestError = ex.HttpRequestError;
		if (httpRequestError == HttpRequestError.NameResolutionError || httpRequestError == HttpRequestError.SecureConnectionError)
		{
			return true;
		}
		return false;
	}

	private static void AttachSessionToken(HttpRequestMessage req)
	{
		string userSessionToken = UserSessionToken;
		if (!string.IsNullOrEmpty(userSessionToken))
		{
			req.Headers.TryAddWithoutValidation("x-mg-session", userSessionToken);
		}
	}

	private static void ApplyAdminWriteAuth(HttpRequestMessage req)
	{
		if (string.IsNullOrWhiteSpace(AdminApiToken))
		{
			throw new InvalidOperationException(Loc.T("error.admin.apiTokenHint1") + Loc.T("error.admin.apiTokenHint2"));
		}
		req.Headers.Remove("apikey");
		req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AdminApiToken);
	}

	private static string AbsoluteUrl(string baseUrl, string relativeUrl)
	{
		return baseUrl.TrimEnd('/') + "/" + relativeUrl.TrimStart('/');
	}

	private static string Truncate(string s, int max)
	{
		if (!string.IsNullOrEmpty(s) && s.Length > max)
		{
			return s.Substring(0, max) + "…";
		}
		return s;
	}
}
