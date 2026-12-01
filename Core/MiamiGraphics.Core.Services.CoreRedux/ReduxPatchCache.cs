using System;
using System.IO;
using System.Threading.Tasks;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class ReduxPatchCache
{
	public static string? PathFor(string cacheDir, string reduxId, string? patchSha256)
	{
		if (string.IsNullOrWhiteSpace(cacheDir) || string.IsNullOrWhiteSpace(reduxId) || string.IsNullOrWhiteSpace(patchSha256))
		{
			return null;
		}
		string text = patchSha256.Trim();
		string leafName = reduxId + "_" + text.Substring(0, Math.Min(16, text.Length)) + ".zip";
		try
		{
			return SafePath.ResolveLeafInside(cacheDir, leafName, "redux_patches");
		}
		catch
		{
			return null;
		}
	}

	public static async Task<ReduxPatchFetch> FetchAsync(string? cachePath, string dest, string expectedSha256, Func<Task> download, Func<Task<string>> sha256Of, Action? onCacheHit = null, Action<string>? log = null)
	{
		bool purged = false;
		if (cachePath != null && File.Exists(cachePath))
		{
			bool flag = false;
			try
			{
				onCacheHit?.Invoke();
				File.Copy(cachePath, dest, overwrite: true);
				flag = true;
			}
			catch (Exception ex)
			{
				log?.Invoke("patch.zip из кэша не скопирован (" + ex.GetType().Name + ") - качаю");
			}
			if (flag)
			{
				if (Same(await sha256Of().ConfigureAwait(continueOnCapturedContext: false), expectedSha256))
				{
					try
					{
						DataQuota.Touch(cachePath);
					}
					catch
					{
					}
					log?.Invoke("patch.zip взят из кэша, sha256 совпал");
					return new ReduxPatchFetch(Ok: true, "cache", null, CachePurged: false);
				}
				log?.Invoke("patch.zip в кэше не прошёл сверку sha256 - запись удалена, качаю заново");
				TryDelete(cachePath);
				TryDelete(dest);
				purged = true;
			}
		}
		await download().ConfigureAwait(continueOnCapturedContext: false);
		string text = await sha256Of().ConfigureAwait(continueOnCapturedContext: false);
		if (!Same(text, expectedSha256))
		{
			return new ReduxPatchFetch(Ok: false, "download", text, purged);
		}
		if (cachePath != null)
		{
			Store(dest, cachePath, log);
		}
		return new ReduxPatchFetch(Ok: true, "download", null, purged);
	}

	public static bool Store(string verifiedZip, string cachePath, Action<string>? log = null)
	{
		string text = cachePath + ".part";
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
			File.Copy(verifiedZip, text, overwrite: true);
			File.Move(text, cachePath, overwrite: true);
			return true;
		}
		catch (Exception ex)
		{
			TryDelete(text);
			log?.Invoke("patch.zip в кэш не положен (" + ex.GetType().Name + ")");
			return false;
		}
	}

	private static bool Same(string? a, string? b)
	{
		if (!string.IsNullOrWhiteSpace(a))
		{
			return string.Equals(a.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
		}
		return false;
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
}
