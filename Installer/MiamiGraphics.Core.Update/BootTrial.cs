using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Update;

public static class BootTrial
{
	public sealed record BootOk([property: JsonPropertyName("version")] string Version, [property: JsonPropertyName("pid")] int Pid, [property: JsonPropertyName("utc")] DateTime Utc);

	public static readonly TimeSpan BootOkTimeout = TimeSpan.FromSeconds(120.0);

	public static readonly TimeSpan SlowPcCap = TimeSpan.FromSeconds(300.0);

	public static readonly TimeSpan DeadGrace = TimeSpan.FromSeconds(3.0);

	public static string UpdatesDir => Path.Combine(AppIdentity.DataRoot, "updates");

	public static string BootOkPath => Path.Combine(UpdatesDir, "boot_ok.json");

	public static string BadVersionsPath => Path.Combine(AppIdentity.DataRoot, "config", "bad_update_versions.json");

	public static string WatchMutexName => "Local\\MiamiGraphicsUpdateWatch";

	public static BootDecision Decide(TimeSpan elapsed, bool bootOk, TimeSpan deadFor, bool responding, int? exitCode = null)
	{
		if (bootOk)
		{
			return new BootDecision(BootVerdict.Confirmed, "boot-ok");
		}
		if (deadFor >= DeadGrace)
		{
			string reason;
			if (exitCode.HasValue)
			{
				int valueOrDefault = exitCode.GetValueOrDefault();
				reason = $"процесс новой версии завершился до boot-ok (код {valueOrDefault})";
			}
			else
			{
				reason = "процесс новой версии завершился до boot-ok";
			}
			return new BootDecision(BootVerdict.Rollback, reason);
		}
		if (elapsed < BootOkTimeout)
		{
			return new BootDecision(BootVerdict.Wait, "ждём boot-ok");
		}
		if (deadFor > TimeSpan.Zero)
		{
			return new BootDecision(BootVerdict.Wait, "процесс пропал, проверяем");
		}
		if (responding && elapsed < SlowPcCap)
		{
			return new BootDecision(BootVerdict.Wait, "окно живо, медленный ПК - ждём до потолка");
		}
		return new BootDecision(BootVerdict.Rollback, responding ? $"нет boot-ok за {(int)SlowPcCap.TotalSeconds} с" : $"нет boot-ok за {(int)BootOkTimeout.TotalSeconds} с, окно не отвечает");
	}

	public static Version NormalizeVersion(string? value)
	{
		if (!Version.TryParse((value ?? string.Empty).Split('+')[0].Split('-')[0].Trim(), out Version result))
		{
			return new Version(0, 0, 0, 0);
		}
		return Pad(result);
	}

	private static Version Pad(Version v)
	{
		return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
	}

	public static bool SameVersion(string? a, string? b)
	{
		return NormalizeVersion(a) == NormalizeVersion(b);
	}

	public static void WriteBootOk(string version, string? path = null)
	{
		try
		{
			if (path == null)
			{
				path = BootOkPath;
			}
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			string text = path + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(new BootOk(version, Environment.ProcessId, DateTime.UtcNow)));
			File.Move(text, path, overwrite: true);
		}
		catch
		{
		}
	}

	public static BootOk? ReadBootOk(string? path = null)
	{
		try
		{
			if (path == null)
			{
				path = BootOkPath;
			}
			if (!File.Exists(path))
			{
				return null;
			}
			return JsonSerializer.Deserialize<BootOk>(File.ReadAllText(path));
		}
		catch
		{
			return null;
		}
	}

	public static bool IsBootOkFor(BootOk? mark, string toVersion, DateTime trialStartUtc)
	{
		if ((object)mark != null && SameVersion(mark.Version, toVersion))
		{
			return mark.Utc >= trialStartUtc - TimeSpan.FromSeconds(5.0);
		}
		return false;
	}

	public static void ClearBootOk(string? path = null)
	{
		try
		{
			string path2 = path ?? BootOkPath;
			if (File.Exists(path2))
			{
				File.Delete(path2);
			}
		}
		catch
		{
		}
	}
}
