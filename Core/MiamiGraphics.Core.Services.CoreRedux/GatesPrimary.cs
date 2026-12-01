using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class GatesPrimary
{
	public const string Flag = "gates_patch";

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30.0);

	public static byte[]? Patch(string path, byte[] live, byte[]? payload)
	{
		if (!Run("patch", path, live, payload, out byte[] bytes))
		{
			return null;
		}
		return bytes;
	}

	public static byte[]? Unpatch(string path, byte[] live, byte[]? reference, Func<string, byte[], byte[]?, byte[]?> csharp)
	{
		if (!Run("unpatch", path, live, reference, out byte[] bytes))
		{
			return csharp(path, live, reference);
		}
		return bytes;
	}

	private static bool Run(string op, string path, byte[] live, byte[]? aux, out byte[]? bytes)
	{
		bytes = null;
		if (!CorePrimary.On("gates_patch"))
		{
			return false;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		string text = Path.Combine(Path.GetTempPath(), "mg_gates_primary", Guid.NewGuid().ToString("N").Substring(0, 12));
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				CorePrimary.Log("gates_patch", "tweaks.rule", "unavailable", CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason), 0L, null, mgCoreLoadResult.Message);
				return false;
			}
			Directory.CreateDirectory(text);
			string text2 = Path.Combine(text, "live.bin");
			File.WriteAllBytes(text2, live);
			string value = null;
			if (aux != null)
			{
				File.WriteAllBytes(value = Path.Combine(text, "second.bin"), aux);
			}
			string text3 = Path.Combine(text, "out.bin");
			using CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(Timeout);
			MgCoreResult result = core.RunAsync("tweaks.rule", new Dictionary<string, object>
			{
				["tweak"] = "gates",
				["op"] = op,
				["path"] = path,
				["live"] = text2,
				["aux"] = value,
				["out"] = text3
			}, null, cancellationTokenSource.Token).GetAwaiter().GetResult();
			if (!result.Ok)
			{
				CorePrimary.Log("gates_patch", "tweaks.rule", "refused", result.Error?.Key ?? $"core.code_{result.Code}", stopwatch.ElapsedMilliseconds, null, result.Error?.Message);
				return false;
			}
			string text4 = (result.Result.TryGetProperty("kind", out var value2) ? value2.GetString() : null);
			if (text4 == "null" && op == "unpatch")
			{
				bytes = null;
			}
			else
			{
				if (!(text4 == "bytes") || !File.Exists(text3))
				{
					CorePrimary.Log("gates_patch", "tweaks.rule", "refused", "gates.primary_bad_answer", stopwatch.ElapsedMilliseconds, null, "kind " + text4);
					return false;
				}
				bytes = File.ReadAllBytes(text3);
				if (!(result.Result.TryGetProperty("sha256", out var value3) ? (value3.GetString() ?? "") : "").Equals(Convert.ToHexString(SHA256.HashData(bytes)), StringComparison.OrdinalIgnoreCase))
				{
					bytes = null;
					CorePrimary.Log("gates_patch", "tweaks.rule", "refused", "gates.primary_bad_answer", stopwatch.ElapsedMilliseconds, null, "sha256");
					return false;
				}
			}
			CorePrimary.Log("gates_patch", "tweaks.rule", "core", null, stopwatch.ElapsedMilliseconds);
			return true;
		}
		catch (Exception ex)
		{
			bytes = null;
			CorePrimary.Log("gates_patch", "tweaks.rule", "error", (ex is OperationCanceledException) ? "gates.primary_timeout" : "gates.primary_exception", stopwatch.ElapsedMilliseconds, null, ex.GetType().Name + ": " + ex.Message);
			return false;
		}
		finally
		{
			try
			{
				if (Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	internal static void ResetForTests(Func<MgCoreLoadResult>? load = null)
	{
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromSeconds(30.0);
	}
}
