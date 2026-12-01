using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class CoreReduxInstaller
{
	private sealed record SanitizeRefusal(string Keys, long Ms);

	private readonly record struct CoreCall(CoreReduxResult? Result, MgCoreError? Refusal, long Ms);

	private sealed record FileMark((uint Volume, ulong Index)? Identity, long Length, DateTime WriteUtc)
	{
		public static FileMark? Of(string path)
		{
			try
			{
				FileInfo fileInfo = new FileInfo(path);
				if (!fileInfo.Exists)
				{
					return null;
				}
				return new FileMark(RollbackPoint.FileIdentity(path), fileInfo.Length, fileInfo.LastWriteTimeUtc);
			}
			catch
			{
				return null;
			}
		}
	}

	private sealed class Relay(Action<string, float> sink) : IProgress<MgCoreProgress>
	{
		public void Report(MgCoreProgress value)
		{
			try
			{
				sink(value.Phase, value.Fraction);
			}
			catch
			{
			}
		}
	}

	internal static readonly IReadOnlySet<string> DataRefusals = new HashSet<string>(StringComparer.Ordinal) { "rpf.name_not_utf8", "seal.compat_unreadable_root" };

	internal static readonly IReadOnlySet<string> DataVerifyViolations = new HashSet<string>(StringComparer.Ordinal) { "rpf.data_overlap" };

	private static readonly Regex UserDir = new Regex("(?i)([a-z]:[\\\\/]+users[\\\\/]+)[^\\\\/\"'»]+", RegexOptions.Compiled);

	public static CoreReduxResult? Precheck(string updateRpf, string? cleanBase, string? keysDir)
	{
		string text = CoreReduxSwitch.DisabledReason();
		if (text != null)
		{
			return CoreReduxResult.Skip(text, (text == "switch.tripped") ? ("ядро выключено до конца сеанса после отказа " + CoreReduxSwitch.TrippedBy) : "ядро выключено выключателем");
		}
		if (!string.Equals(Path.GetFileName(updateRpf), "update.rpf", StringComparison.OrdinalIgnoreCase))
		{
			return CoreReduxResult.Skip("mg.not_update_rpf", "цель не update.rpf");
		}
		if (!File.Exists(updateRpf))
		{
			return CoreReduxResult.Skip("mg.no_target", "нет update.rpf");
		}
		if (string.IsNullOrWhiteSpace(cleanBase) || !File.Exists(cleanBase))
		{
			return CoreReduxResult.Skip("mg.no_clean_base", "нет чистого update.rpf в бэкапе");
		}
		if (string.IsNullOrWhiteSpace(keysDir) || !File.Exists(Path.Combine(keysDir, "gtav_ng_key.dat")))
		{
			return CoreReduxResult.Skip("mg.no_keys", "нет папки ключей");
		}
		MgCoreLoadResult mgCoreLoadResult = CoreReduxDll.Load();
		if (!mgCoreLoadResult.Loaded)
		{
			return CoreReduxResult.Skip(CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason), Scrub(mgCoreLoadResult.Message));
		}
		return null;
	}

	public static Task<CoreReduxResult> TryInstallAsync(CoreReduxRequest req, Action<string, float>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return TryInstallAsync(req, null, progress, ct);
	}

	internal static async Task<CoreReduxResult> TryInstallAsync(CoreReduxRequest req, MgCore? core, Action<string, float>? progress, CancellationToken ct)
	{
		if (core == null)
		{
			CoreReduxResult coreReduxResult = Precheck(req.UpdateRpf, req.CleanBase, req.KeysDir);
			if (coreReduxResult != null)
			{
				return coreReduxResult;
			}
			core = CoreReduxDll.Load().Core;
		}
		else
		{
			string text = CoreReduxSwitch.DisabledReason();
			if (text != null)
			{
				return CoreReduxResult.Skip(text, "ядро выключено выключателем");
			}
		}
		(string, string)? tuple = ManifestBlocker(req.PatchDir);
		if (tuple.HasValue)
		{
			(string, string) valueOrDefault = tuple.GetValueOrDefault();
			return new CoreReduxResult
			{
				Kind = CoreReduxKind.Fallback,
				ReasonKey = valueOrDefault.Item1,
				Message = valueOrDefault.Item2,
				CoreVersion = core.Version
			};
		}
		FileMark before = FileMark.Of(req.UpdateRpf);
		if ((object)before == null)
		{
			return new CoreReduxResult
			{
				Kind = CoreReduxKind.Fallback,
				ReasonKey = "mg.no_target",
				Message = "нет update.rpf",
				CoreVersion = core.Version
			};
		}
		CoreCall coreCall = await RunCoreAsync(req, core, before, null, null, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
		if ((object)coreCall.Refusal == null)
		{
			return coreCall.Result;
		}
		MgCoreError refusal = coreCall.Refusal;
		if (FileMark.Of(req.UpdateRpf) != before)
		{
			return Failed(req, core, before, refusal.Key, refusal.Message + " (после отказа санации файл изменён)", coreCall.Ms);
		}
		if (refusal.Key == "sanitize.legacy_only")
		{
			return new CoreReduxResult
			{
				Kind = CoreReduxKind.Fallback,
				Attempted = true,
				ReasonKey = refusal.Key,
				CoreVersion = core.Version,
				CoreMs = coreCall.Ms,
				Message = Scrub(refusal.Key + ": " + OneLine(refusal.Message))
			};
		}
		SanitizeRefusal refused = new SanitizeRefusal(RefusedKeys(refusal), coreCall.Ms);
		try
		{
			Console.WriteLine(Scrub($"[MgCore] redux: санация ядром отклонена ({refusal.Key}, записей {Param(refusal, "count")}: {Param(refusal, "entries")}) - чистит C#"));
		}
		catch
		{
		}
		CoreReduxDeltaPrep.Prepared prep;
		try
		{
			prep = CoreReduxDeltaPrep.Prepare(req.PatchDir, (string line) =>
			{
				try
				{
					Console.WriteLine(line);
				}
				catch
				{
				}
			});
		}
		catch (CoreReduxDeltaPrep.NotForCoreException ex)
		{
			return new CoreReduxResult
			{
				Kind = CoreReduxKind.Fallback,
				ReasonKey = ex.Key,
				Message = ex.Message,
				CoreVersion = core.Version
			};
		}
		catch (Exception ex2)
		{
			return new CoreReduxResult
			{
				Kind = CoreReduxKind.Fallback,
				ReasonKey = "mg.delta_prep_failed",
				CoreVersion = core.Version,
				Message = Scrub("подготовка дельты: " + ex2.GetType().Name + ": " + ex2.Message)
			};
		}
		try
		{
			return (await RunCoreAsync(req, core, before, prep, refused, progress, ct).ConfigureAwait(continueOnCapturedContext: false)).Result;
		}
		finally
		{
			try
			{
				prep.Dispose();
			}
			catch (Exception ex3)
			{
				Console.WriteLine($"[MgCore] манифест дельты не возвращён на место ({ex3.GetType().Name}: {ex3.Message})");
			}
		}
	}

	private static async Task<CoreCall> RunCoreAsync(CoreReduxRequest req, MgCore core, FileMark before, CoreReduxDeltaPrep.Prepared? prep, SanitizeRefusal? refused, Action<string, float>? progress, CancellationToken ct)
	{
		bool coreSanitizes = prep == null;
		string journal = CoreReduxState.JournalFor(req.UpdateRpf);
		Stopwatch sw = Stopwatch.StartNew();
		MgCoreResult mgCoreResult;
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(journal));
			object heal = ((req.GtaRoot == null) ? null : new Dictionary<string, object> { ["gta"] = req.GtaRoot });
			IProgress<MgCoreProgress> progress2 = ((progress == null) ? null : new Relay(progress));
			Dictionary<string, object> extra = (coreSanitizes ? new Dictionary<string, object> { ["sanitize"] = true } : null);
			string updateRpf = req.UpdateRpf;
			string keysDir = req.KeysDir;
			string cleanBase = req.CleanBase;
			string patchDir = req.PatchDir;
			IReadOnlyList<object> features = req.Features;
			mgCoreResult = await core.InstallRedux(updateRpf, journal, keysDir, cleanBase, patchDir, (features != null && features.Count > 0) ? features : null, "redux:" + req.ReduxId, reset: false, heal, null, extra, progress2, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			return new CoreCall(Failed(req, core, before, "core.exception", ex2.GetType().Name + ": " + ex2.Message, sw.ElapsedMilliseconds), null, sw.ElapsedMilliseconds);
		}
		long ms = sw.ElapsedMilliseconds;
		bool flag;
		MgCoreError error = default;
		bool flag2;
		if (!mgCoreResult.Ok)
		{
			flag = coreSanitizes;
			if (flag)
			{
				error = mgCoreResult.Error;
				if ((object)error != null)
				{
					string key = error.Key;
					if (key == "sanitize.unsupported" || key == "sanitize.legacy_only")
					{
						flag2 = true;
						goto IL_0273;
					}
				}
				flag2 = false;
				goto IL_0273;
			}
			goto IL_0277;
		}
		JsonElement res = mgCoreResult.Result;
		if (coreSanitizes && (!res.TryGetProperty("sanitize", out var value) || value.ValueKind != JsonValueKind.Object))
		{
			try
			{
				await core.InstallUndo(req.UpdateRpf, journal).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
			return new CoreCall(Failed(req, core, before, "core.no_sanitize", "ядро не знает sanitize: запись откатана", ms), null, ms);
		}
		List<string> warnings = new List<string>();
		if (res.TryGetProperty("warnings", out var value2) && value2.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item3 in value2.EnumerateArray())
			{
				if (item3.TryGetProperty("key", out var value3) && value3.ValueKind == JsonValueKind.String)
				{
					warnings.Add(value3.GetString());
				}
			}
		}
		bool compactRequired = res.TryGetProperty("compact_required", out var value4) && value4.ValueKind == JsonValueKind.Object;
		bool compactRecommended = res.TryGetProperty("compact_recommended", out var value5) && value5.ValueKind == JsonValueKind.True;
		bool overTested = warnings.Contains("rpf.over_tested_size");
		long compactMs = 0L;
		bool compacted = false;
		IReadOnlyList<KeyValuePair<string, long>> compactPhases = Array.Empty<KeyValuePair<string, long>>();
		if (compactRequired | compactRecommended)
		{
			Stopwatch csw = Stopwatch.StartNew();
			MgCoreResult c;
			try
			{
				IProgress<MgCoreProgress> progress3 = ((progress == null) ? null : new Relay(progress));
				c = await core.InstallCompact(req.UpdateRpf, req.KeysDir, journal, null, progress3).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex3)
			{
				c = MgCoreResult.Failure(100, "core.exception", ex3.Message);
			}
			compactMs = csw.ElapsedMilliseconds;
			if (c.Ok)
			{
				compacted = true;
				compactPhases = Timings(c.Result, compactMs).Phases;
				warnings.Add("compact.done");
				warnings.Remove("rpf.over_tested_size");
				if (c.Result.ValueKind == JsonValueKind.Object && c.Result.TryGetProperty("warnings", out var value6) && value6.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item4 in value6.EnumerateArray())
					{
						if (item4.TryGetProperty("key", out var value7) && value7.ValueKind == JsonValueKind.String && !warnings.Contains(value7.GetString()))
						{
							warnings.Add(value7.GetString());
						}
					}
				}
			}
			else
			{
				string why = (string.IsNullOrEmpty(c.Error?.Key) ? "core.unknown" : c.Error.Key);
				if (compactRequired | overTested)
				{
					try
					{
						await core.InstallUndo(req.UpdateRpf, journal).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch
					{
					}
					return new CoreCall(Failed(req, core, before, "compact.failed", why + ": " + c.Error?.Message + "; файл выше проверенного размера, запись откатана", ms + compactMs), null, ms + compactMs);
				}
				warnings.Add("compact.failed:" + why);
			}
		}
		(long TotalMs, IReadOnlyList<KeyValuePair<string, long>> Phases) tuple = Timings(res, ms);
		long item = tuple.TotalMs;
		IReadOnlyList<KeyValuePair<string, long>> item2 = tuple.Phases;
		List<KeyValuePair<string, long>> list = new List<KeyValuePair<string, long>>();
		string text;
		long num;
		long sanitizeRemoved;
		long sanitizeShrunk;
		long sanitizePacks;
		if (prep == null)
		{
			JsonElement property = res.GetProperty("sanitize");
			text = "core";
			num = Num(property, "ms");
			sanitizeRemoved = Num(property, "removed");
			sanitizeShrunk = Num(property, "shrunk");
			sanitizePacks = Num(property, "changed");
		}
		else
		{
			text = "csharp";
			num = prep.Ms;
			sanitizeRemoved = prep.Removed;
			sanitizeShrunk = prep.Shrunk;
			sanitizePacks = prep.Changed;
			if ((object)refused != null)
			{
				list.Add(new KeyValuePair<string, long>("sanitize.refused", refused.Ms));
			}
			list.Add(new KeyValuePair<string, long>("mg.sanitize", prep.Ms));
			if (prep.Changed > 0)
			{
				warnings.Add($"mg.sanitized:{prep.Changed}");
			}
		}
		list.AddRange(item2);
		if (compactMs > 0)
		{
			list.Add(new KeyValuePair<string, long>("mg.compact", compactMs));
			list.AddRange(compactPhases.Where((KeyValuePair<string, long> p) => p.Key.StartsWith("compact.", StringComparison.Ordinal)));
		}
		long sizeAfter = ((res.TryGetProperty("size_after", out var value8) && value8.TryGetInt64(out var value9)) ? value9 : 0);
		if (compacted)
		{
			try
			{
				sizeAfter = new FileInfo(req.UpdateRpf).Length;
			}
			catch
			{
			}
		}
		return new CoreCall(new CoreReduxResult
		{
			Kind = CoreReduxKind.Installed,
			Attempted = true,
			CoreVersion = BuildOf(res, core.Version),
			Mode = Str(res, "mode"),
			CoreMs = item + compactMs,
			Phases = list,
			SizeAfter = sizeAfter,
			CompactRecommended = (compactRecommended | compactRequired),
			Compacted = compacted,
			CompactMs = compactMs,
			Warnings = warnings,
			Sanitizer = text,
			SanitizeMs = num,
			SanitizeRemoved = sanitizeRemoved,
			SanitizeShrunk = sanitizeShrunk,
			SanitizePacks = sanitizePacks,
			SanitizeRefused = refused?.Keys,
			Message = $"install.redux {Str(res, "mode")} за {ms} мс, санация {text} {num} мс" + (compacted ? $", ужатие {compactMs} мс" : "")
		}, null, ms + compactMs);
		IL_0273:
		flag = flag2;
		goto IL_0277;
		IL_0277:
		if (flag)
		{
			return new CoreCall(null, error, ms);
		}
		MgCoreError error2 = mgCoreResult.Error;
		if ((object)error2 != null)
		{
			string text2 = DataRefusalKey(error2);
			if (text2 != null && FileMark.Of(req.UpdateRpf) == before)
			{
				return new CoreCall(DataRefused(core, error2, text2, ms), null, ms);
			}
		}
		return new CoreCall(Failed(req, core, before, string.IsNullOrEmpty(mgCoreResult.Error?.Key) ? "core.unknown" : mgCoreResult.Error.Key, mgCoreResult.Error?.Message ?? $"код {mgCoreResult.Code}", ms), null, ms);
	}

	private static long Num(JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return 0L;
		}
		if (!value.TryGetInt64(out var value2))
		{
			return (long)Math.Round(value.GetDouble());
		}
		return value2;
	}

	private static string Param(MgCoreError e, string name)
	{
		if (!e.Params.TryGetValue(name, out string value))
		{
			return "";
		}
		return value;
	}

	internal static string? DataRefusalKey(MgCoreError e)
	{
		if (!DataRefusals.Contains(e.Key))
		{
			if (!e.Key.EndsWith(".archive_damaged", StringComparison.Ordinal) || !DataRefusals.Contains(Param(e, "anomaly")))
			{
				if (!(e.Key == "seal.verify_failed") || !DataVerifyViolations.Contains(Param(e, "violation")))
				{
					return null;
				}
				return e.Key;
			}
			return Param(e, "anomaly");
		}
		return e.Key;
	}

	private static CoreReduxResult DataRefused(MgCore core, MgCoreError e, string key, long ms)
	{
		string text = Param(e, "path");
		try
		{
			Console.WriteLine(Scrub("[MgCore] redux: ядро отказало до записи (" + key + ((text.Length > 0) ? (": " + text) : "") + ") - ставит прежний путь, ядро не выключено"));
		}
		catch
		{
		}
		return new CoreReduxResult
		{
			Kind = CoreReduxKind.Fallback,
			Attempted = true,
			ReasonKey = key,
			CoreVersion = core.Version,
			CoreMs = ms,
			Message = Scrub(e.Key + ": " + OneLine(e.Message))
		};
	}

	internal static string RefusedKeys(MgCoreError e)
	{
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.Ordinal);
		foreach (Match item in Regex.Matches(Param(e, "entries"), "\\(([a-z0-9_.]+)\\)(?:;|$)"))
		{
			sortedSet.Add(item.Groups[1].Value);
		}
		if (sortedSet.Count <= 0)
		{
			return e.Key;
		}
		return string.Join(",", sortedSet);
	}

	private static CoreReduxResult Failed(CoreReduxRequest req, MgCore core, FileMark before, string key, string message, long ms)
	{
		CoreReduxSwitch.Trip(key);
		string text;
		try
		{
			CoreReduxState.Reset(req.UpdateRpf);
			text = Unchanged(req.UpdateRpf, before, req.KnownSha256Before);
		}
		catch (Exception ex)
		{
			text = $"проверка файла не удалась ({ex.GetType().Name}: {ex.Message})";
		}
		return new CoreReduxResult
		{
			Kind = ((text == null) ? CoreReduxKind.Fallback : CoreReduxKind.Blocked),
			Attempted = true,
			ReasonKey = key,
			CoreVersion = core.Version,
			CoreMs = ms,
			Message = Scrub((text == null) ? (key + ": " + OneLine(message)) : $"{key}: {OneLine(message)}; файл не в прежнем состоянии: {text}")
		};
	}

	private static string? Unchanged(string path, FileMark before, string? knownSha)
	{
		FileMark fileMark = FileMark.Of(path);
		if ((object)fileMark == null)
		{
			return "файла нет";
		}
		if (fileMark == before)
		{
			return null;
		}
		if (fileMark.Length != before.Length)
		{
			return $"длина {fileMark.Length} вместо {before.Length}";
		}
		if (string.IsNullOrWhiteSpace(knownSha))
		{
			return "файл менялся, а sha256 до установки неизвестен";
		}
		string a;
		using (FileStream source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576, FileOptions.SequentialScan))
		{
			a = Convert.ToHexString(SHA256.HashData(source));
		}
		if (!string.Equals(a, knownSha.Trim(), StringComparison.OrdinalIgnoreCase))
		{
			return "sha256 не совпал с тем, что было до установки";
		}
		return null;
	}

	internal static string? VerifyUnchangedForTests(string path, Action mutate, string? knownSha)
	{
		FileMark before = FileMark.Of(path) ?? throw new FileNotFoundException(path);
		mutate();
		return Unchanged(path, before, knownSha);
	}

	internal static (long TotalMs, IReadOnlyList<KeyValuePair<string, long>> Phases) TimingsForTests(JsonElement res, long measuredMs)
	{
		return Timings(res, measuredMs);
	}

	internal static (string Key, string Message)? ManifestBlocker(string patchDir)
	{
		try
		{
			string path = Path.Combine(patchDir, "manifest.json");
			if (!File.Exists(path))
			{
				return ("mg.no_manifest", "нет manifest.json");
			}
			JsonSerializerOptions jsonSerializerOptions = new JsonSerializerOptions
			{
				PropertyNameCaseInsensitive = true
			};
			jsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
			DiffManifest diffManifest = JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(path), jsonSerializerOptions);
			if (diffManifest?.Actions == null)
			{
				return null;
			}
			foreach (PatchAction action in diffManifest.Actions)
			{
				string text = RpfInjectEngine.ResolveRootRpf(action.TargetPath ?? "");
				if (!(text == "SKIP") && !text.Equals("update\\update.rpf", StringComparison.OrdinalIgnoreCase))
				{
					return ("mg.other_archives", "в манифесте есть правки архива " + text + ": ядро ставит только update.rpf");
				}
			}
			return null;
		}
		catch (Exception ex)
		{
			return ("mg.bad_manifest", "manifest.json не читается (" + ex.GetType().Name + ")");
		}
	}

	private static (long TotalMs, IReadOnlyList<KeyValuePair<string, long>> Phases) Timings(JsonElement res, long measuredMs)
	{
		List<KeyValuePair<string, long>> list = new List<KeyValuePair<string, long>>();
		long item = measuredMs;
		JsonElement value8;
		if (res.TryGetProperty("timings", out var value) && value.ValueKind == JsonValueKind.Object)
		{
			if (value.TryGetProperty("total_ms", out var value2) && value2.TryGetDouble(out var value3))
			{
				item = (long)Math.Round(value3);
			}
			if (value.TryGetProperty("phases", out var value4) && value4.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item2 in value4.EnumerateArray())
				{
					if (item2.TryGetProperty("key", out var value5) && value5.ValueKind == JsonValueKind.String && item2.TryGetProperty("ms", out var value6) && value6.TryGetDouble(out var value7))
					{
						list.Add(new KeyValuePair<string, long>(value5.GetString(), (long)Math.Round(value7)));
					}
				}
			}
		}
		else if (res.TryGetProperty("phases", out value8) && value8.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item3 in value8.EnumerateArray())
			{
				if (item3.TryGetProperty("phase", out var value9) && value9.ValueKind == JsonValueKind.String && item3.TryGetProperty("ms", out var value10) && value10.TryGetDouble(out var value11))
				{
					list.Add(new KeyValuePair<string, long>(value9.GetString(), (long)Math.Round(value11)));
				}
			}
		}
		return (TotalMs: item, Phases: list);
	}

	private static string BuildOf(JsonElement res, string version)
	{
		if (res.ValueKind == JsonValueKind.Object && res.TryGetProperty("core", out var value) && value.ValueKind == JsonValueKind.Object && value.TryGetProperty("commit", out var value2) && value2.ValueKind == JsonValueKind.String)
		{
			string text = value2.GetString();
			if (text != null && text.Length > 0)
			{
				return version + "+" + text;
			}
		}
		return version;
	}

	private static string? Str(JsonElement e, string name)
	{
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}

	private static string OneLine(string s)
	{
		return s.Replace("\r", " ").Replace("\n", " ").Trim();
	}

	public static string Scrub(string text)
	{
		if (!string.IsNullOrEmpty(text))
		{
			return UserDir.Replace(OneLine(text), "$1*");
		}
		return "";
	}
}
