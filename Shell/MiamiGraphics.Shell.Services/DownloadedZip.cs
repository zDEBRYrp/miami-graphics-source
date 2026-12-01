using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Shell.Bridge;

namespace MiamiGraphics.Shell.Services;

internal static class DownloadedZip
{
	public static async Task<ZipArchive> DownloadAndOpenAsync(string url, string tmpZip, string? expectSha256, CancellationToken ct)
	{
		int attempt = 0;
		while (true)
		{
			try
			{
				if (File.Exists(tmpZip))
				{
					File.Delete(tmpZip);
				}
			}
			catch
			{
			}
			await AppBridge.DownloadViaMirrorAsync(url, tmpZip, null, ct);
			if (!string.IsNullOrWhiteSpace(expectSha256))
			{
				string got;
				await using (FileStream fs = File.OpenRead(tmpZip))
				{
					got = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct)).ToLowerInvariant();
				}
				if (!string.Equals(got, expectSha256.Trim().ToLowerInvariant(), StringComparison.Ordinal))
				{
					try
					{
						File.Delete(tmpZip);
					}
					catch
					{
					}
					if (attempt != 0)
					{
						break;
					}
					goto IL_0293;
				}
				got = null;
			}
			try
			{
				return ZipFile.OpenRead(tmpZip);
			}
			catch (InvalidDataException)
			{
				try
				{
					File.Delete(tmpZip);
				}
				catch
				{
				}
				if (attempt != 0)
				{
					throw new InvalidOperationException(Loc.T("error.downloadedArchiveBroken"));
				}
			}
			goto IL_0293;
			IL_0293:
			attempt++;
		}
		throw new InvalidOperationException(Loc.T("error.downloadedArchiveChecksumMismatch"));
	}
}
