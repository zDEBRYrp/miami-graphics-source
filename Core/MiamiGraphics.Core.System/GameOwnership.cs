using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.System;

public static class GameOwnership
{
	public sealed record Owner(string Branch, string? Version, DateTime At, string? GtaPath);

	private sealed class WriteLock : IDisposable
	{
		private FileStream? _fs;

		public WriteLock(FileStream? fs)
		{
			_fs = fs;
		}

		public void Dispose()
		{
			Interlocked.Exchange(ref _fs, null)?.Dispose();
		}
	}

	private static string OwnerPath => Path.Combine(AppIdentity.SharedRoot, "game_owner.json");

	private static string LockPath => Path.Combine(AppIdentity.SharedRoot, "game_write.lock");

	private static string? CurrentVersion
	{
		get
		{
			Version version = Assembly.GetEntryAssembly()?.GetName().Version;
			if ((object)version != null)
			{
				return $"{version.Major}.{version.Minor}.{version.Build}";
			}
			return null;
		}
	}

	public static Owner? Read()
	{
		try
		{
			if (!File.Exists(OwnerPath))
			{
				return null;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllBytes(OwnerPath));
			JsonElement rootElement = jsonDocument.RootElement;
			string text = ((rootElement.TryGetProperty("branch", out var value) && value.ValueKind == JsonValueKind.String) ? value.GetString() : null);
			if ((!(text == "public") && !(text == "testers")) || 1 == 0)
			{
				return null;
			}
			string version = ((rootElement.TryGetProperty("version", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
			DateTime at = ((rootElement.TryGetProperty("at", out var value3) && value3.ValueKind == JsonValueKind.String && DateTime.TryParse(value3.GetString(), null, DateTimeStyles.RoundtripKind, out var result)) ? result : DateTime.MinValue);
			string gtaPath = ((rootElement.TryGetProperty("gtaPath", out var value4) && value4.ValueKind == JsonValueKind.String) ? value4.GetString() : null);
			return new Owner(text, version, at, gtaPath);
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static void MarkMine(string? gtaPath = null)
	{
		try
		{
			Owner owner = Read();
			Directory.CreateDirectory(AppIdentity.SharedRoot);
			string text = OwnerPath + ".tmp" + Environment.ProcessId;
			File.WriteAllText(text, JsonSerializer.Serialize(new
			{
				branch = "public",
				version = CurrentVersion,
				at = DateTime.UtcNow.ToString("o"),
				gtaPath = (gtaPath ?? owner?.GtaPath)
			}));
			File.Move(text, OwnerPath, overwrite: true);
		}
		catch (Exception)
		{
		}
	}

	public static bool OtherBranchOwnsGame(out Owner? owner)
	{
		owner = Read();
		if ((object)owner != null)
		{
			return !string.Equals(owner.Branch, "public", StringComparison.Ordinal);
		}
		return false;
	}

	public static bool WriteLockBusy()
	{
		try
		{
			Directory.CreateDirectory(AppIdentity.SharedRoot);
			using (new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
			{
				return false;
			}
		}
		catch (IOException)
		{
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static async Task<IDisposable> AcquireWriteAsync(TimeSpan wait, CancellationToken ct = default(CancellationToken))
	{
		Stopwatch sw = Stopwatch.StartNew();
		while (true)
		{
			try
			{
				Directory.CreateDirectory(AppIdentity.SharedRoot);
				FileStream fileStream = new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
				try
				{
					fileStream.SetLength(0L);
					byte[] bytes = Encoding.UTF8.GetBytes($"{"public"} pid={Environment.ProcessId}");
					fileStream.Write(bytes, 0, bytes.Length);
					fileStream.Flush();
				}
				catch
				{
				}
				return new WriteLock(fileStream);
			}
			catch (IOException ex) when (IsSharingViolation(ex))
			{
				if (sw.Elapsed >= wait)
				{
					throw new TimeoutException(Loc.T("error.otherBranchWritingGame"));
				}
				await Task.Delay(500, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception)
			{
				return new WriteLock(null);
			}
		}
	}

	private static bool IsSharingViolation(IOException ex)
	{
		int num = ex.HResult & 0xFFFF;
		if ((uint)(num - 32) <= 1u)
		{
			return true;
		}
		return false;
	}

	public static string? OtherBackupRoot()
	{
		try
		{
			string path2;
			string path = Path.Combine(path2 = AppIdentity.OtherDataRoot, "cache_settings.json");
			if (File.Exists(path))
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllBytes(path));
				if (jsonDocument.RootElement.TryGetProperty("rootOverride", out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()) && AppDataRoot.IsAcceptableRoot(value.GetString(), out string _))
				{
					path2 = value.GetString();
				}
			}
			string text = Path.Combine(path2, "backup");
			return Directory.Exists(text) ? text : null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static string? FindOtherClean(string relPath, long? expectedSize, string? expectedSha256)
	{
		try
		{
			string text = OtherBackupRoot();
			if (text == null)
			{
				return null;
			}
			string path = Path.Combine(text, "manifest.json");
			if (!File.Exists(path))
			{
				return null;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllBytes(path));
			if (!jsonDocument.RootElement.TryGetProperty("Files", out var value) && !jsonDocument.RootElement.TryGetProperty("files", out value))
			{
				return null;
			}
			foreach (JsonProperty item in value.EnumerateObject())
			{
				JsonElement value2 = item.Value;
				if (value2.ValueKind != JsonValueKind.Object)
				{
					continue;
				}
				string text2 = Prop(value2, "Path");
				if (text2 == null || !string.Equals(text2.Replace('/', '\\'), relPath.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				string a = Prop(value2, "Sha256");
				if (expectedSha256 != null && !string.Equals(a, expectedSha256, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				string text3 = Path.Combine(text, text2);
				FileInfo fileInfo = new FileInfo(text3);
				if (!fileInfo.Exists || (fileInfo.Attributes & FileAttributes.ReparsePoint) != 0)
				{
					continue;
				}
				if (expectedSize.HasValue)
				{
					long valueOrDefault = expectedSize.GetValueOrDefault();
					if (fileInfo.Length != valueOrDefault)
					{
						continue;
					}
				}
				return text3;
			}
		}
		catch (Exception)
		{
		}
		return null;
	}

	private static string? Prop(JsonElement e, string name)
	{
		foreach (JsonProperty item in e.EnumerateObject())
		{
			if (string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase) && item.Value.ValueKind == JsonValueKind.String)
			{
				return item.Value.GetString();
			}
		}
		return null;
	}

	public static bool TryHardLink(string existing, string target)
	{
		try
		{
			if (File.Exists(target))
			{
				return false;
			}
			if (!string.Equals(Path.GetPathRoot(Path.GetFullPath(existing)), Path.GetPathRoot(Path.GetFullPath(target)), StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			Directory.CreateDirectory(Path.GetDirectoryName(target));
			if (CreateHardLinkW(target, existing, IntPtr.Zero))
			{
				return true;
			}
		}
		catch (Exception)
		{
		}
		return false;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, nint lpSecurityAttributes);
}
