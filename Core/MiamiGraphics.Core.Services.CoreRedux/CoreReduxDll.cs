using System;
using System.IO;
using System.Text.Json;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class CoreReduxDll
{
	private static readonly object Gate = new object();

	private static MgCoreLoadResult? _cached;

	public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "mg_core.dll");

	public static string WorkerPath => Path.Combine(AppContext.BaseDirectory, "MiamiCore.exe");

	public static bool InProcess => Environment.GetEnvironmentVariable("MG_CORE_WORKER") == "0";

	public static string? ExpectedSha256 { get; } = ReadStampSha();

	public static string? StampCommit { get; } = ReadStampField("commit");

	public static string BuildOf(MgCore core)
	{
		string stampCommit = StampCommit;
		if (stampCommit == null || stampCommit.Length <= 0 || core.Version.Contains('+'))
		{
			return core.Version;
		}
		return core.Version + "+" + stampCommit;
	}

	private static string? ReadStampField(string key)
	{
		try
		{
			using Stream stream = typeof(CoreReduxDll).Assembly.GetManifestResourceStream("mg_core.stamp.json");
			if (stream == null)
			{
				return null;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(stream);
			JsonElement value;
			return (jsonDocument.RootElement.TryGetProperty(key, out value) && value.ValueKind == JsonValueKind.String) ? value.GetString() : null;
		}
		catch
		{
			return null;
		}
	}

	public static MgCoreLoadResult Load()
	{
		lock (Gate)
		{
			MgCoreLoadResult mgCoreLoadResult = _cached ?? (_cached = LoadFrom(DefaultPath, ExpectedSha256));
			return Unavailable(mgCoreLoadResult) ?? mgCoreLoadResult;
		}
	}

	internal static MgCoreLoadResult? Unavailable(MgCoreLoadResult r)
	{
		if (!(r.Core?.Backend is MgCoreWorkerClient { Unavailable: not false } mgCoreWorkerClient))
		{
			return null;
		}
		return new MgCoreLoadResult
		{
			Reason = MgCoreUnavailable.WorkerUnavailable,
			Message = mgCoreWorkerClient.UnavailableReason,
			ActualSha256 = r.ActualSha256
		};
	}

	internal static MgCoreLoadResult LoadFrom(string path, string? expectedSha256)
	{
		if (string.IsNullOrWhiteSpace(expectedSha256))
		{
			return new MgCoreLoadResult
			{
				Reason = MgCoreUnavailable.HashMismatch,
				Message = "в сборке нет отпечатка mg_core.stamp.json - DLL без сверки не грузится"
			};
		}
		try
		{
			if (InProcess)
			{
				return MgCore.TryLoad(path, expectedSha256);
			}
			if (Environment.GetEnvironmentVariable("MG_CORE") == "0")
			{
				return new MgCoreLoadResult
				{
					Reason = MgCoreUnavailable.Disabled,
					Message = "выключено (MG_CORE=0)"
				};
			}
			return MgCoreWorkerClient.TryStart(new MgCoreWorkerOptions
			{
				WorkerExe = WorkerPath,
				DllPath = path,
				ExpectedSha256 = expectedSha256
			});
		}
		catch (Exception ex)
		{
			return new MgCoreLoadResult
			{
				Reason = MgCoreUnavailable.LoadFailed,
				Message = ex.GetType().Name + ": " + ex.Message
			};
		}
	}

	public static string ReasonKey(MgCoreUnavailable reason)
	{
		return reason switch
		{
			MgCoreUnavailable.Disabled => "switch.env_core", 
			MgCoreUnavailable.FileMissing => "core.dll_missing", 
			MgCoreUnavailable.HashMismatch => "core.dll_hash_mismatch", 
			MgCoreUnavailable.Unreadable => "core.dll_unreadable", 
			MgCoreUnavailable.LoadFailed => "core.dll_load_failed", 
			MgCoreUnavailable.NoEntryPoint => "core.dll_no_entry", 
			MgCoreUnavailable.AbiMismatch => "core.dll_abi", 
			MgCoreUnavailable.TableTooSmall => "core.dll_table", 
			MgCoreUnavailable.VersionMismatch => "core.dll_version", 
			MgCoreUnavailable.WorkerUnavailable => "core.worker_unavailable", 
			_ => "core.dll_unknown", 
		};
	}

	private static string? ReadStampSha()
	{
		try
		{
			using Stream stream = typeof(CoreReduxDll).Assembly.GetManifestResourceStream("mg_core.stamp.json");
			if (stream == null)
			{
				return null;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(stream);
			JsonElement rootElement = jsonDocument.RootElement;
			string text;
			if (rootElement.TryGetProperty("dllSha256", out var value) && value.ValueKind == JsonValueKind.String)
			{
				text = value.GetString();
			}
			else
			{
				text = ((rootElement.TryGetProperty("sha256", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
			}
			return (text != null && text.Length == 64) ? text.ToLowerInvariant() : null;
		}
		catch
		{
			return null;
		}
	}
}
