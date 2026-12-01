using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;
using MiamiGraphics.Shell.Bridge;

namespace MiamiGraphics.Shell.Services;

public sealed class SupabaseBackupSource : IBackupSource
{
	private sealed class UpdateRow
	{
		public string? CleanUpdateUrl { get; set; }

		public string? UpdateRpfSha256 { get; set; }

		public long UpdateRpfSize { get; set; }
	}

	private sealed class DlcRow
	{
		public string? GunsRpfUrl { get; set; }
	}

	private sealed class AutoDeleteFileStream : FileStream
	{
		private readonly string _path;

		public AutoDeleteFileStream(string path)
			: base(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576, useAsync: true)
		{
			_path = path;
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);
			if (disposing)
			{
				TryDelete();
			}
		}

		public override async ValueTask DisposeAsync()
		{
			await base.DisposeAsync().ConfigureAwait(continueOnCapturedContext: false);
			TryDelete();
		}

		private void TryDelete()
		{
			try
			{
				if (File.Exists(_path))
				{
					File.Delete(_path);
				}
			}
			catch (Exception)
			{
			}
		}
	}

	private sealed class ResponseStream : Stream
	{
		private readonly Stream _inner;

		private readonly HttpResponseMessage _response;

		private readonly long? _length;

		public override bool CanRead => _inner.CanRead;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => _length ?? throw new NotSupportedException();

		public override long Position
		{
			get
			{
				return _inner.Position;
			}
			set
			{
				throw new NotSupportedException();
			}
		}

		public ResponseStream(Stream inner, HttpResponseMessage response, long? length)
		{
			_inner = inner;
			_response = response;
			_length = length;
		}

		public override void Flush()
		{
			_inner.Flush();
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			return _inner.Read(buffer, offset, count);
		}

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default(CancellationToken))
		{
			return _inner.ReadAsync(buffer, cancellationToken);
		}

		public override long Seek(long offset, SeekOrigin origin)
		{
			throw new NotSupportedException();
		}

		public override void SetLength(long value)
		{
			throw new NotSupportedException();
		}

		public override void Write(byte[] buffer, int offset, int count)
		{
			throw new NotSupportedException();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_inner.Dispose();
				_response.Dispose();
			}
			base.Dispose(disposing);
		}

		public override async ValueTask DisposeAsync()
		{
			await _inner.DisposeAsync();
			_response.Dispose();
			await base.DisposeAsync();
		}
	}

	private static readonly HttpClient Http = new HttpClient(new FragmentingHttpHandler())
	{
		Timeout = TimeSpan.FromMinutes(20.0)
	};

	private static readonly TimeSpan NoProgressTimeout = TimeSpan.FromSeconds(15.0);

	private readonly SupabaseClient _supabase;

	private readonly IBackupSource _fallback;

	private const int MaxCleanDownloads = 3;

	private static readonly TimeSpan StaleCleanDownloadAge = TimeSpan.FromMinutes(2.0);

	public SupabaseBackupSource(SupabaseClient supabase, IBackupSource fallback)
	{
		_supabase = supabase;
		_fallback = fallback;
	}

	public Task<Stream> GetCleanUpdateRpfAsync(string exeVersion, IProgress<int>? progress, CancellationToken ct)
	{
		return GetCleanUpdateRpfAsync(exeVersion, progress, null, ct);
	}

	public async Task<Stream> GetCleanUpdateRpfAsync(string exeVersion, IProgress<int>? progress, Action<long, long>? bytesProgress, CancellationToken ct)
	{
		string text = (await FetchLatestRowAsync(ct))?.CleanUpdateUrl;
		if (string.IsNullOrWhiteSpace(text) || IsPlaceholder(text))
		{
			return await _fallback.GetCleanUpdateRpfAsync(exeVersion, progress, bytesProgress, ct);
		}
		return await DownloadAsync(text, progress, bytesProgress, ct);
	}

	public async Task<(string? sha256, long size)> GetCleanUpdateRpfMetaAsync(string exeVersion, CancellationToken ct)
	{
		UpdateRow updateRow = await FetchLatestRowAsync(ct);
		return (sha256: updateRow?.UpdateRpfSha256, size: updateRow?.UpdateRpfSize ?? 0);
	}

	private async Task<UpdateRow?> FetchLatestRowAsync(CancellationToken ct)
	{
		try
		{
			return (await _supabase.SelectAsync<UpdateRow>("gta_versions", "select=clean_update_url,update_rpf_sha256,update_rpf_size&clean_update_url=not.is.null&order=updated_at.desc&limit=1", ct)).FirstOrDefault();
		}
		catch (Exception)
		{
			return null;
		}
	}

	public Task<Stream> GetCleanDlcRpfAsync(IProgress<int>? progress, CancellationToken ct)
	{
		return GetCleanDlcRpfAsync(progress, null, ct);
	}

	public async Task<Stream> GetCleanDlcRpfAsync(IProgress<int>? progress, Action<long, long>? bytesProgress, CancellationToken ct)
	{
		string url = null;
		try
		{
			url = (await _supabase.SelectAsync<DlcRow>("gta_versions", "select=guns_rpf_url&guns_rpf_url=not.is.null&limit=1", ct)).FirstOrDefault()?.GunsRpfUrl;
		}
		catch (Exception)
		{
		}
		if (string.IsNullOrWhiteSpace(url) || IsPlaceholder(url))
		{
			return await _fallback.GetCleanDlcRpfAsync(progress, bytesProgress, ct);
		}
		return await DownloadAsync(url, progress, bytesProgress, ct);
	}

	private async Task<Stream> DownloadAsync(string url, IProgress<int>? progress, Action<long, long>? onBytes, CancellationToken ct)
	{
		progress?.Report(0);
		try
		{
			await MirrorSelector.EnsureSelectedAsync(ct).WaitAsync(TimeSpan.FromSeconds(6.0), ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch
		{
		}
		List<string> candidates = AppBridge.BuildDownloadCandidates(url);
		int num = candidates.FindIndex((string c) => Uri.TryCreate(c, UriKind.Absolute, out Uri result) && string.Equals(result.Host, "ru.miamigraphicsstorage.uk", StringComparison.OrdinalIgnoreCase));
		if (num > 1)
		{
			string item = candidates[num];
			candidates.RemoveAt(num);
			candidates.Insert(1, item);
		}
		string text = Path.Combine(Path.GetTempPath(), "MiamiGraphics");
		EnforceCleanDownloadLimit(text);
		string tempPath = Path.Combine(text, $"clean_dl_{Guid.NewGuid():N}.rpf.tmp");
		Directory.CreateDirectory(Path.GetDirectoryName(tempPath));
		Exception last = null;
		for (int attempt = 1; attempt <= 3; attempt++)
		{
			for (int i = 0; i < candidates.Count; i++)
			{
				string candidate = candidates[i];
				try
				{
					if (i <= 0)
					{
						_ = attempt;
						_ = 1;
					}
					CancellationTokenSource stallCts = new CancellationTokenSource();
					try
					{
						stallCts.CancelAfter(NoProgressTimeout);
						using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ct, stallCts.Token);
						long lastBytes = -1L;
						long fwdMax = 0L;
						long fwdAtMs = 0L;
						await ParallelDownloader.DownloadAsync(candidate, tempPath, (long received, long total) =>
						{
							if (received > lastBytes)
							{
								lastBytes = received;
								stallCts.CancelAfter(NoProgressTimeout);
							}
							if (total > 0)
							{
								progress?.Report((int)(received * 100 / total));
							}
							if (onBytes != null)
							{
								long num2 = Interlocked.Read(in fwdMax);
								if (received > num2 && Interlocked.CompareExchange(ref fwdMax, received, num2) == num2)
								{
									long tickCount = Environment.TickCount64;
									if (received >= total || tickCount - Interlocked.Read(in fwdAtMs) >= 200)
									{
										Interlocked.Exchange(ref fwdAtMs, tickCount);
										onBytes(received, total);
									}
								}
							}
						}, AppBridge.MaxStreamsForUrl(candidate), 8388608L, resumable: true, linked.Token);
						return new AutoDeleteFileStream(tempPath);
					}
					finally
					{
						if (stallCts != null)
						{
							((IDisposable)stallCts).Dispose();
						}
					}
				}
				catch (OperationCanceledException) when (ct.IsCancellationRequested)
				{
					try
					{
						if (File.Exists(tempPath))
						{
							File.Delete(tempPath);
						}
					}
					catch
					{
					}
					throw;
				}
				catch (OperationCanceledException innerException)
				{
					last = new IOException(Loc.T("net.hostStalled", ("sec", NoProgressTimeout.TotalSeconds.ToString("F0")), ("host", candidate)), innerException);
				}
				catch (Exception ex3)
				{
					last = ex3;
				}
			}
			if (attempt >= 3 || !AppBridge.IsTransientNetworkError(last))
			{
				break;
			}
			try
			{
				await Task.Delay(TimeSpan.FromSeconds(attempt * 2), ct);
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
		}
		try
		{
			if (File.Exists(tempPath))
			{
				File.Delete(tempPath);
			}
		}
		catch
		{
		}
		throw last ?? new IOException(Loc.T("error.allMirrorsDownForBackup", ("url", url)));
	}

	private static void EnforceCleanDownloadLimit(string dir)
	{
		DeleteStaleCleanDownloads(dir);
		string[] array;
		try
		{
			array = (Directory.Exists(dir) ? Directory.GetFiles(dir, "clean_dl_*") : Array.Empty<string>());
		}
		catch (Exception)
		{
			return;
		}
		if (array.Length >= 3)
		{
			throw new IOException(Loc.T("error.cleanDownloadsLimitExceeded", ("count", array.Length), ("max", 3), ("dir", dir)));
		}
	}

	internal static int DeleteStaleCleanDownloads(string dir, DateTime? nowUtc = null)
	{
		int num = 0;
		try
		{
			if (!Directory.Exists(dir))
			{
				return 0;
			}
			DateTime dateTime = (nowUtc ?? DateTime.UtcNow) - StaleCleanDownloadAge;
			string[] files = Directory.GetFiles(dir, "clean_dl_*");
			foreach (string path in files)
			{
				try
				{
					if (!(File.GetLastWriteTimeUtc(path) > dateTime))
					{
						File.Delete(path);
						num++;
					}
				}
				catch (Exception)
				{
				}
			}
			if (num > 0)
			{
				SessionLog.Info("backup", $"удалены огрызки чистого апдейтника от прошлых сессий: {num} шт. ({dir})");
			}
		}
		catch (Exception)
		{
		}
		return num;
	}

	private static bool IsPlaceholder(string url)
	{
		if (!url.StartsWith("PLACEHOLDER", StringComparison.OrdinalIgnoreCase))
		{
			if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
			{
				return !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
		return true;
	}
}
