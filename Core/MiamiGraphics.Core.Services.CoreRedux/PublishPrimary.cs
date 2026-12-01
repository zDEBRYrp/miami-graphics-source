using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services.GunSounds;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class PublishPrimary
{
	public sealed record Args(string Clean, string Modded, string Out, string? Keys, string Name, string ParsedAt, string Culture);

	public const string Flag = "publish_file";

	public const string Op = "redux.parse";

	private static string? _baseOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	private static Func<MgCore, Args, CancellationToken, Task<MgCoreResult>> _run = RunReal;

	private static Func<string?> _keys = GunSoundKeys.FindKeysDir;

	internal static TimeSpan Timeout { get; private set; } = TimeSpan.FromMinutes(15.0);

	internal static string? ParsedAtForTests { get; set; }

	internal static string BaseDir => _baseOverride ?? WorkDirDefaults.ResultBaseDir;

	private static Task<MgCoreResult> RunReal(MgCore core, Args a, CancellationToken ct)
	{
		return core.RunAsync("redux.parse", new Dictionary<string, object>
		{
			["clean"] = a.Clean,
			["modded"] = a.Modded,
			["out"] = a.Out,
			["keys"] = a.Keys,
			["name"] = a.Name,
			["parsed_at"] = a.ParsedAt,
			["culture"] = a.Culture
		}, null, ct);
	}

	public static string ParseRedux(string cleanRpfPath, string moddedRpfPath, string reduxName, Func<string> csharp)
	{
		if (CorePrimary.On("publish_file"))
		{
			string text = TryCore(cleanRpfPath, moddedRpfPath, reduxName);
			if (text != null)
			{
				return text;
			}
		}
		return csharp();
	}

	private static string? TryCore(string clean, string modded, string reduxName)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		string result = "error";
		string key = "publish.exception";
		string coreMessage = null;
		string text = null;
		bool flag = false;
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				result = "unavailable";
				key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				coreMessage = mgCoreLoadResult.Message;
				return null;
			}
			DateTime now = DateTime.Now;
			text = Path.Combine(BaseDir, $"Redux_{reduxName}_{now:yyyyMMdd_HHmmss}");
			string parsedAt = ParsedAtForTests ?? JsonSerializer.Serialize(now).Trim('"');
			Directory.CreateDirectory(BaseDir);
			Args args = new Args(clean, modded, text, _keys(), reduxName, parsedAt, CultureInfo.CurrentCulture.Name);
			MgCoreResult result2;
			using (CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(Timeout))
			{
				Task<MgCoreResult> task = _run(core, args, cancellationTokenSource.Token);
				if (!task.Wait(Timeout + TimeSpan.FromSeconds(30.0)))
				{
					task.ContinueWith((Task<MgCoreResult> _) =>
					{
						try
						{
							Directory.Delete(args.Out, recursive: true);
						}
						catch
						{
						}
					}, TaskScheduler.Default);
					text = null;
					result = "error";
					key = "publish.timeout";
					coreMessage = $"{(int)Timeout.TotalMinutes} мин";
					return null;
				}
				result2 = task.GetAwaiter().GetResult();
				if (!result2.Ok && cancellationTokenSource.IsCancellationRequested)
				{
					result = "error";
					key = "publish.timeout";
					coreMessage = $"{(int)Timeout.TotalMinutes} мин";
					return null;
				}
			}
			if (!result2.Ok)
			{
				result = "refused";
				key = result2.Error?.Key ?? $"core.code_{result2.Code}";
				coreMessage = result2.Error?.Message;
				return null;
			}
			string text2 = BadOutput(text, result2.Result);
			if (text2 != null)
			{
				result = "error";
				key = "publish.bad_output";
				coreMessage = text2;
				return null;
			}
			result = "core";
			key = null;
			flag = true;
			return text;
		}
		catch (Exception ex)
		{
			result = "error";
			key = "publish.exception";
			coreMessage = ex.GetType().Name + ": " + ex.Message;
			return null;
		}
		finally
		{
			if (!flag && text != null)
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
			CorePrimary.Log("publish_file", "redux.parse", result, key, stopwatch.ElapsedMilliseconds, null, coreMessage);
		}
	}

	private static string? BadOutput(string dir, JsonElement res)
	{
		string path = Path.Combine(dir, "manifest.json");
		if (!File.Exists(path))
		{
			return "нет manifest.json";
		}
		if (!Directory.Exists(Path.Combine(dir, "patch_files")))
		{
			return "нет patch_files";
		}
		string[] array = new string[2] { "content_info.json", "component_map.json" };
		foreach (string text in array)
		{
			if (!File.Exists(Path.Combine(dir, text)))
			{
				return "нет " + text;
			}
		}
		DiffManifest diffManifest = JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(path));
		if (diffManifest?.Actions == null)
		{
			return "manifest.json без Actions";
		}
		if (res.ValueKind == JsonValueKind.Object && res.TryGetProperty("actions", out var value) && value.TryGetInt32(out var value2) && value2 != diffManifest.Actions.Count)
		{
			return $"действий {diffManifest.Actions.Count}, ядро сказало {value2}";
		}
		return null;
	}

	internal static void ResetForTests(string? baseDir = null, Func<MgCoreLoadResult>? load = null, Func<MgCore, Args, CancellationToken, Task<MgCoreResult>>? run = null, TimeSpan? timeout = null)
	{
		_baseOverride = baseDir;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		_run = run ?? new Func<MgCore, Args, CancellationToken, Task<MgCoreResult>>(RunReal);
		_keys = GunSoundKeys.FindKeysDir;
		Timeout = timeout ?? TimeSpan.FromMinutes(15.0);
		ParsedAtForTests = null;
	}
}
