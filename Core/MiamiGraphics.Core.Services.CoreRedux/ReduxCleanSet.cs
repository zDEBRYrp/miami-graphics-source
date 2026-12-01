using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class ReduxCleanSet
{
	private static readonly Regex OriginalTail = new Regex("^(?<root>/(?:.*/)?)redux/[^/]+/v\\d+/patch\\.zip$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RulesShape = new Regex("^[a-z0-9]{1,16}$", RegexOptions.CultureInvariant);

	public static TimeSpan PassportTimeout { get; internal set; } = TimeSpan.FromSeconds(8.0);

	public static TimeSpan ManifestTimeout { get; internal set; } = TimeSpan.FromSeconds(20.0);

	public static bool IsSha256(string? s)
	{
		if (s != null && s.Length == 64)
		{
			return s.All((char c) =>
			{
				switch (c)
				{
				case '0':
				case '1':
				case '2':
				case '3':
				case '4':
				case '5':
				case '6':
				case '7':
				case '8':
				case '9':
				case 'a':
				case 'b':
				case 'c':
				case 'd':
				case 'e':
				case 'f':
					return true;
				default:
					return false;
				}
			});
		}
		return false;
	}

	public static string? SetUrl(string? originalPatchUrl, string? rules, string? patchSha256, string file)
	{
		if (string.IsNullOrWhiteSpace(originalPatchUrl) || rules == null || patchSha256 == null)
		{
			return null;
		}
		if (!Uri.TryCreate(originalPatchUrl.Trim(), UriKind.Absolute, out Uri result))
		{
			return null;
		}
		if (result.Scheme != Uri.UriSchemeHttps && result.Scheme != Uri.UriSchemeHttp)
		{
			return null;
		}
		if (!string.IsNullOrEmpty(result.Query) || !string.IsNullOrEmpty(result.Fragment) || !string.IsNullOrEmpty(result.UserInfo))
		{
			return null;
		}
		Match match = OriginalTail.Match(result.AbsolutePath);
		if (!match.Success)
		{
			return null;
		}
		string text = patchSha256.Trim().ToLowerInvariant();
		if (!IsSha256(text) || !RulesShape.IsMatch(rules))
		{
			return null;
		}
		return $"{result.Scheme}://{result.Authority}{match.Groups["root"].Value}redux-clean/{rules}/{text}/{file}";
	}

	public static async Task<string?> RulesOf(MgCore? core)
	{
		if (core == null)
		{
			return null;
		}
		MgCoreResult mgCoreResult = await core.VersionInfo().ConfigureAwait(continueOnCapturedContext: false);
		JsonElement value;
		return (mgCoreResult.Ok && mgCoreResult.Result.ValueKind == JsonValueKind.Object && mgCoreResult.Result.TryGetProperty("rules", out value) && value.ValueKind == JsonValueKind.String) ? value.GetString() : null;
	}

	public static async Task<ReduxCleanVerify> VerifyWith(MgCore core, string setDir, string sourceManifest, string patchSha256)
	{
		MgCoreResult mgCoreResult = await core.ReduxCleanVerify(setDir, sourceManifest, patchSha256).ConfigureAwait(continueOnCapturedContext: false);
		if (mgCoreResult.Ok)
		{
			return new ReduxCleanVerify(Ok: true);
		}
		MgCoreError error = mgCoreResult.Error;
		string what = (((object)error != null && error.Params.TryGetValue("what", out string value)) ? value : null);
		return new ReduxCleanVerify(Ok: false, string.IsNullOrEmpty(mgCoreResult.Error?.Key) ? "clean.verify_failed" : mgCoreResult.Error.Key, what);
	}

	public static string? CacheZipPath(string? cacheDir, string reduxId, string? patchSha256, string? rules)
	{
		return CacheLeaf(cacheDir, reduxId, patchSha256, rules, ".zip");
	}

	public static string? CacheManifestPath(string? cacheDir, string reduxId, string? patchSha256, string? rules)
	{
		return CacheLeaf(cacheDir, reduxId, patchSha256, rules, ".manifest.json");
	}

	private static string? CacheLeaf(string? cacheDir, string reduxId, string? patchSha256, string? rules, string ext)
	{
		if (string.IsNullOrWhiteSpace(cacheDir) || string.IsNullOrWhiteSpace(reduxId))
		{
			return null;
		}
		string text = patchSha256?.Trim().ToLowerInvariant();
		if (!IsSha256(text) || rules == null || !RulesShape.IsMatch(rules))
		{
			return null;
		}
		try
		{
			return SafePath.ResolveLeafInside(cacheDir, $"{reduxId}_{text.Substring(0, 16)}_clean-{rules}{ext}", "redux_patches");
		}
		catch
		{
			return null;
		}
	}

	public static async Task<ReduxCleanSetResult> TryGetAsync(string reduxId, string? originalPatchUrl, string? patchSha256, string setDir, string? cacheDir, ReduxCleanSetIo io, CancellationToken ct = default(CancellationToken))
	{
		string text = ReduxCleanSwitch.DisabledReason();
		if (text != null)
		{
			return ReduxCleanSetResult.Original(text);
		}
		string rules = null;
		try
		{
			io.Stage?.Invoke("download");
			io.Sub?.Invoke("clean.rules");
			try
			{
				rules = (await io.Rules().ConfigureAwait(continueOnCapturedContext: false))?.Trim();
			}
			catch (Exception ex)
			{
				return ReduxCleanSetResult.Original("clean.no_rules", ex.GetType().Name);
			}
			if (string.IsNullOrEmpty(rules))
			{
				return ReduxCleanSetResult.Original("clean.no_rules");
			}
			string sha = patchSha256?.Trim().ToLowerInvariant();
			string text2 = SetUrl(originalPatchUrl, rules, sha, "clean.json");
			if (text2 == null)
			{
				return ReduxCleanSetResult.Original("clean.url_shape", null, rules);
			}
			string zipCache = CacheZipPath(cacheDir, reduxId, sha, rules);
			string manCache = CacheManifestPath(cacheDir, reduxId, sha, rules);
			ResetDir(setDir);
			string passportPath = Path.Combine(setDir, "clean.json");
			string manifestPath = Path.Combine(setDir, "manifest.json");
			string zipPath = Path.Combine(setDir, "patch.zip");
			io.Sub?.Invoke("clean.passport");
			string text3 = await FetchBounded(io.FetchSmall, text2, passportPath, PassportTimeout, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (text3 != null)
			{
				if (text3 == "none")
				{
					DropCache(zipCache, manCache);
				}
				return Fail((text3 == "none") ? "clean.none" : ("clean.passport_" + text3), null);
			}
			ReduxCleanPassport passport;
			try
			{
				passport = ReduxCleanPassport.Parse(await File.ReadAllBytesAsync(passportPath, ct).ConfigureAwait(continueOnCapturedContext: false));
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch
			{
				passport = null;
			}
			if ((object)passport == null)
			{
				return Fail("clean.passport_bad", null);
			}
			if (!string.Equals(passport.Rules, rules, StringComparison.Ordinal))
			{
				DropCache(zipCache, manCache);
				return Fail("clean.set_rules", "passport");
			}
			if (!string.Equals(passport.SourcePatchSha256, sha, StringComparison.OrdinalIgnoreCase))
			{
				return Fail("clean.set_mismatch", "source.patch_sha256");
			}
			io.Sub?.Invoke("clean.source_manifest");
			string sourceManifest;
			try
			{
				sourceManifest = await io.SourceManifest(ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception ex4)
			{
				return Fail("clean.source_manifest_failed", ex4.GetType().Name);
			}
			bool fromCache = false;
			if (zipCache != null && manCache != null && File.Exists(zipCache) && File.Exists(manCache) && SizeIs(zipCache, passport.CleanPatchSize) && SizeIs(manCache, passport.CleanManifestSize))
			{
				io.Sub?.Invoke("clean.cache");
				try
				{
					io.OnCacheHit?.Invoke();
					File.Copy(manCache, manifestPath, overwrite: true);
					File.Copy(zipCache, zipPath, overwrite: true);
					fromCache = true;
				}
				catch (Exception ex5)
				{
					io.Log?.Invoke("набор из кэша не скопирован (" + ex5.GetType().Name + ") - качаю");
				}
			}
			for (int pass = 0; pass < 2; pass++)
			{
				if (!fromCache)
				{
					io.Stage?.Invoke("download");
					io.Sub?.Invoke("clean.manifest");
					string text4 = await FetchBounded(io.FetchSmall, SetUrl(originalPatchUrl, rules, sha, "manifest.json"), manifestPath, ManifestTimeout, ct).ConfigureAwait(continueOnCapturedContext: false);
					if (text4 != null)
					{
						return Fail("clean.manifest_" + text4, null);
					}
					io.Sub?.Invoke("clean.patch");
					try
					{
						await io.FetchPatch(SetUrl(originalPatchUrl, rules, sha, "patch.zip"), zipPath, ct).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch (OperationCanceledException) when (ct.IsCancellationRequested)
					{
						throw;
					}
					catch (HttpRequestException ex7) when (ex7.StatusCode == HttpStatusCode.NotFound)
					{
						return Fail("clean.patch_none", null);
					}
					catch (Exception ex8)
					{
						return Fail("clean.patch_failed", ex8.GetType().Name);
					}
					ct.ThrowIfCancellationRequested();
				}
				io.Stage?.Invoke("verify");
				io.Sub?.Invoke("clean.verify");
				ReduxCleanVerify reduxCleanVerify;
				try
				{
					reduxCleanVerify = await io.Verify(setDir, sourceManifest, sha).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (Exception ex9)
				{
					reduxCleanVerify = new ReduxCleanVerify(Ok: false, "clean.verify_failed", ex9.GetType().Name);
				}
				if (reduxCleanVerify.Ok)
				{
					if (!fromCache && zipCache != null && manCache != null)
					{
						io.Sub?.Invoke("clean.store");
						if (ReduxPatchCache.Store(manifestPath, manCache, io.Log))
						{
							ReduxPatchCache.Store(zipPath, zipCache, io.Log);
						}
					}
					else if (fromCache)
					{
						try
						{
							DataQuota.Touch(zipCache);
						}
						catch
						{
						}
					}
					io.Log?.Invoke($"вычищенный набор {rules} проверен ядром: patch.zip {(fromCache ? "из кэша" : "скачан")}, {passport.CleanPatchSize} байт, заменено файлов {passport.Changed}");
					return new ReduxCleanSetResult
					{
						Used = true,
						Rules = rules,
						PatchSource = (fromCache ? "cache" : "download"),
						SetDir = setDir,
						Passport = passport
					};
				}
				if (fromCache)
				{
					io.Log?.Invoke($"вычищенный набор в кэше не сошёлся ({reduxCleanVerify.Key}: {reduxCleanVerify.What}) - запись удалена, качаю заново");
					DropCache(zipCache, manCache);
					TryDelete(zipPath);
					TryDelete(manifestPath);
					fromCache = false;
					continue;
				}
				return Fail(string.IsNullOrEmpty(reduxCleanVerify.Key) ? "clean.verify_failed" : reduxCleanVerify.Key, reduxCleanVerify.What);
			}
			return Fail("clean.verify_failed", null);
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			TryDeleteDir(setDir);
			throw;
		}
		catch (Exception ex11)
		{
			return Fail("clean.failed", ex11.GetType().Name);
		}
		ReduxCleanSetResult Fail(string reason, string? detail)
		{
			TryDeleteDir(setDir);
			io.Log?.Invoke("вычищенный набор не взят: " + reason + ((detail == null) ? "" : (" (" + detail + ")")) + " - ставлю оригинал");
			return ReduxCleanSetResult.Original(reason, detail, rules);
		}
	}

	private static async Task<string?> FetchBounded(Func<string, string, CancellationToken, Task> fetch, string url, string dest, TimeSpan limit, CancellationToken ct)
	{
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(limit);
		try
		{
			await fetch(url, dest, cts.Token).WaitAsync(cts.Token).ConfigureAwait(continueOnCapturedContext: false);
			return File.Exists(dest) ? null : "failed";
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch (OperationCanceledException)
		{
			return "timeout";
		}
		catch (TimeoutException)
		{
			return "timeout";
		}
		catch (HttpRequestException ex4) when (ex4.StatusCode == HttpStatusCode.NotFound)
		{
			return "none";
		}
		catch
		{
			return "failed";
		}
	}

	private static bool SizeIs(string path, long size)
	{
		try
		{
			return new FileInfo(path).Length == size;
		}
		catch
		{
			return false;
		}
	}

	private static void ResetDir(string dir)
	{
		TryDeleteDir(dir);
		Directory.CreateDirectory(dir);
	}

	private static void DropCache(string? zip, string? manifest)
	{
		if (zip != null)
		{
			TryDelete(zip);
		}
		if (manifest != null)
		{
			TryDelete(manifest);
		}
	}

	private static void TryDelete(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch
		{
		}
	}

	private static void TryDeleteDir(string dir)
	{
		try
		{
			if (Directory.Exists(dir))
			{
				Directory.Delete(dir, recursive: true);
			}
		}
		catch
		{
		}
	}
}
