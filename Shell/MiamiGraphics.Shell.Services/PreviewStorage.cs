using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Shell.Services;

internal static class PreviewStorage
{
	public enum Verdict
	{
		Use,
		NextSource,
		NextSourceAndPenalty
	}

	private static readonly string[] PreviewExtensions = new string[10] { ".webp", ".png", ".jpg", ".jpeg", ".gif", ".avif", ".svg", ".mp4", ".webm", ".glb" };

	private static readonly HashSet<string> R2Hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "miamigraphicsstorage.uk", "cdn.miamigraphicsstorage.uk", "rf.miamigraphicsstorage.uk", "pub-f3641b214c164277964c1e92c826b19b.r2.dev" };

	private static readonly HashSet<string> StorageApiHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "eu.miamigraphicsstorage.uk", "ru.miamigraphicsstorage.uk", "api.miamigraphicsstorage.uk" };

	private const string CustomGunsPath = "/storage/v1/object/public/custom-guns/";

	private const string AvatarsPath = "/storage/v1/object/public/avatars/";

	private static readonly Uri? DevOverride = ReadDevOverride();

	public static string Host => DevOverride?.Host ?? MirrorSelector.PreviewStorageHost;

	public static bool Usable
	{
		get
		{
			if ((object)DevOverride == null)
			{
				return MirrorSelector.PreviewStorageUsable;
			}
			return true;
		}
	}

	private static Uri? ReadDevOverride()
	{
		if (!DevMode.Enabled)
		{
			return null;
		}
		if (!Uri.TryCreate(Environment.GetEnvironmentVariable("HG_PREVIEW_STORAGE"), UriKind.Absolute, out Uri result))
		{
			return null;
		}
		return result;
	}

	public static string? Rewrite(string url)
	{
		if (!Usable)
		{
			return null;
		}
		return Map(url);
	}

	public static string? Map(string url)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
		{
			return null;
		}
		if (result.Scheme != Uri.UriSchemeHttps && result.Scheme != Uri.UriSchemeHttp)
		{
			return null;
		}
		string path = result.AbsolutePath;
		if (!PreviewExtensions.Any((string e) => path.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
		{
			return null;
		}
		string text = null;
		if (R2Hosts.Contains(result.Host))
		{
			text = path.TrimStart('/');
		}
		else if (StorageApiHosts.Contains(result.Host))
		{
			if (path.StartsWith("/storage/v1/object/public/custom-guns/", StringComparison.OrdinalIgnoreCase))
			{
				string text2 = path;
				int length = "/storage/v1/object/public/custom-guns/".Length;
				text = "cg/" + text2.Substring(length, text2.Length - length);
			}
			else if (path.StartsWith("/storage/v1/object/public/avatars/", StringComparison.OrdinalIgnoreCase))
			{
				string text2 = path;
				int length = "/storage/v1/object/public/avatars/".Length;
				text = "cg/avatars/" + text2.Substring(length, text2.Length - length);
			}
		}
		if (string.IsNullOrEmpty(text) || text.EndsWith('/'))
		{
			return null;
		}
		Uri uri = DevOverride ?? new Uri("https://" + MirrorSelector.PreviewStorageHost);
		if (text.StartsWith("cg/", StringComparison.Ordinal))
		{
			return null;
		}
		return $"{uri.Scheme}://{uri.Authority}/{text}";
	}

	public static async Task WhenProbedAsync(TimeSpan cap)
	{
		if ((object)DevOverride != null || MirrorSelector.ProbeFinished)
		{
			return;
		}
		try
		{
			await MirrorSelector.EnsureSelectedAsync().WaitAsync(cap).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch
		{
		}
	}

	public static Verdict Judge(int status)
	{
		if (status >= 200)
		{
			if (status < 300 || status == 304)
			{
				return Verdict.Use;
			}
			if (status == 400 || (uint)(status - 403) <= 1u)
			{
				return Verdict.NextSource;
			}
		}
		return Verdict.NextSourceAndPenalty;
	}

	public static void ReportFailure(string reason)
	{
		if ((object)DevOverride == null)
		{
			MirrorSelector.ReportPreviewStorageFailure(reason);
		}
	}
}
