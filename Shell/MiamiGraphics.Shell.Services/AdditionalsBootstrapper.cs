using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Shell.Services;

internal static class AdditionalsBootstrapper
{
	private const string Marker = "Keys\\gtav_ng_key.dat";

	private static readonly string[] Urls = new string[3] { "https://ru.miamigraphicsstorage.uk/tools/additionals.zip", "https://miamigraphicsstorage.uk/tools/additionals.zip", "https://cdn.miamigraphicsstorage.uk/tools/additionals.zip" };

	private static readonly (string Sha256, long Size)[] AcceptedArchives = new (string, long)[1] { ("E9A9CA7598AD0696360421BCE819408EA57CDFE6092DA3ED316577BA3DF8E969", 33169569L) };

	private static readonly long MaxArchiveBytes = ((AcceptedArchives.Length == 0) ? 0 : AcceptedArchives.Max(((string Sha256, long Size) a) => a.Size));

	public static async Task EnsureAsync(CancellationToken ct = default(CancellationToken))
	{
		if (AdditionalsResolver.FindAdditionalsRoot() != null)
		{
			return;
		}
		string localAdditionalsDir = GetLocalAdditionalsDir();
		if (IsValidAdditionals(localAdditionalsDir))
		{
			if (ProtectedExecDir.IsTrusted(localAdditionalsDir, "additionals"))
			{
				AdditionalsResolver.Invalidate();
				return;
			}
			DownloadLog.Write("verify", "additionals в " + localAdditionalsDir + " не прошли проверку защиты лаунчера (ставились не им, были без защиты или подменены) - ставлю заново");
		}
		try
		{
			await InstallFreshAsync(localAdditionalsDir, ct);
		}
		catch (Exception ex)
		{
			DownloadLog.Write("verify", "additionals bootstrap", ex);
		}
	}

	private static async Task InstallFreshAsync(string targetDir, CancellationToken ct)
	{
		using MemoryStream buffer = new MemoryStream((int)((MaxArchiveBytes > 0 && MaxArchiveBytes <= int.MaxValue) ? MaxArchiveBytes : 0));
		await DownloadArchiveAsync(buffer, ct);
		buffer.Position = 0L;
		using ZipArchive archive = new ZipArchive(buffer, ZipArchiveMode.Read, leaveOpen: true);
		string rootPrefix = ProtectedExecDir.FindRootPrefix(archive, "Keys\\gtav_ng_key.dat") ?? throw new InvalidDataException("Downloaded additionals.zip does not contain additionals/Keys/gtav_ng_key.dat.");
		using (ProtectedExecDir.Hold hold = ProtectedExecDir.CreateFresh(targetDir, "additionals"))
		{
			if (hold == null)
			{
				throw new IOException("could not create locked folder " + targetDir + " (old one busy or access denied) - see session log");
			}
			ProtectedExecDir.ExtractZip(archive, targetDir, rootPrefix, ct);
			if (!ProtectedExecDir.FinishFresh(hold, "additionals"))
			{
				throw new InvalidDataException("additionals bootstrap finished, but the folder did not pass the protection check.");
			}
		}
		AdditionalsResolver.Invalidate();
		if (!IsValidAdditionals(targetDir))
		{
			throw new InvalidDataException("additionals bootstrap finished, but marker file is still missing.");
		}
	}

	public static async Task<string?> ForceRefreshKeysAsync(CancellationToken ct = default(CancellationToken))
	{
		string targetDir = GetLocalAdditionalsDir();
		try
		{
			await InstallFreshAsync(targetDir, ct);
			string text = Path.Combine(targetDir, "Keys");
			if (File.Exists(Path.Combine(text, "gtav_ng_key.dat")))
			{
				return text;
			}
			return null;
		}
		catch (Exception ex)
		{
			DownloadLog.Write("verify", "additionals refresh", ex);
			return null;
		}
	}

	private static string GetLocalAdditionalsDir()
	{
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "additionals");
	}

	private static bool IsValidAdditionals(string? dir)
	{
		if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
		{
			return File.Exists(Path.Combine(dir, "Keys\\gtav_ng_key.dat"));
		}
		return false;
	}

	private static async Task DownloadArchiveAsync(MemoryStream sink, CancellationToken ct)
	{
		Exception lastError = null;
		bool integrityFailed = false;
		string[] urls = Urls;
		foreach (string url in urls)
		{
			try
			{
				sink.SetLength(0L);
				using HttpClient http = HttpClientFactory.CreateFragmenting(TimeSpan.FromMinutes(10.0));
				using HttpResponseMessage response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
				response.EnsureSuccessStatusCode();
				bool fits;
				await using (Stream input = await response.Content.ReadAsStreamAsync(ct))
				{
					fits = await CopyCappedAsync(input, sink, MaxArchiveBytes, ct);
				}
				string text = (fits ? VerifyArchive(sink) : $"ответ длиннее эталона ({MaxArchiveBytes} B) - докачивать не стал");
				if (text == null)
				{
					return;
				}
				integrityFailed = true;
				DownloadLog.Write("verify", "additionals.zip с " + url + " не совпал с эталоном - " + text);
				sink.SetLength(0L);
			}
			catch (Exception ex) when ((ex is HttpRequestException || ex is TaskCanceledException || ex is IOException) ? true : false)
			{
				lastError = ex;
				sink.SetLength(0L);
			}
		}
		throw new IOException(integrityFailed ? Loc.T("error.additionalsIntegrityFailed") : Loc.T("error.additionalsDownloadFailed"), lastError);
	}

	private static async Task<bool> CopyCappedAsync(Stream input, MemoryStream sink, long cap, CancellationToken ct)
	{
		byte[] buf = new byte[65536];
		int num;
		while ((num = await input.ReadAsync(buf, ct)) > 0)
		{
			if (sink.Length + num > cap)
			{
				return false;
			}
			sink.Write(buf, 0, num);
		}
		return true;
	}

	private static string? VerifyArchive(MemoryStream archive)
	{
		try
		{
			if (AcceptedArchives.Length == 0)
			{
				return "в сборку не вшит ни один эталон";
			}
			long length = archive.Length;
			string text = Convert.ToHexString(SHA256.HashData(archive.GetBuffer().AsSpan(0, (int)length)));
			(string, long)[] acceptedArchives = AcceptedArchives;
			for (int i = 0; i < acceptedArchives.Length; i++)
			{
				var (b, num) = acceptedArchives[i];
				if (length == num && string.Equals(text, b, StringComparison.OrdinalIgnoreCase))
				{
					return null;
				}
			}
			return $"размер {length} B, sha256 {text} - нет в списке эталонов";
		}
		catch (Exception ex)
		{
			return "проверка не выполнена: " + ex.Message;
		}
	}
}
